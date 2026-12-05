// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Caching.Memory;
using RafDefteri.ClientSdk;
using RafDefteri.Contracts;

namespace RafDefteri.Web;

public sealed record WebStatePaths(string RootDir, string KeysDir, string SessionsDir);

public sealed class LibrarySessions
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(8);
    private const string SessionClaim = "rafdefteri.session";

    private sealed record PersistedSession(string AccessToken, string RefreshToken, DateTimeOffset ExpiresUtc);

    private readonly IMemoryCache _cache;
    private readonly IHttpClientFactory _httpFactory;
    private readonly IDataProtector _protector;
    private readonly string _sessionsDir;
    private readonly object _fileLock = new();

    public LibrarySessions(IMemoryCache cache, IHttpClientFactory httpFactory, IDataProtectionProvider protection, WebStatePaths paths)
    {
        _cache = cache;
        _httpFactory = httpFactory;
        _protector = protection.CreateProtector("RafDefteri.Web.SessionStore.v1");
        _sessionsDir = paths.SessionsDir;
        Directory.CreateDirectory(_sessionsDir);
        CleanupExpiredSessions();
    }

    public ClaimsPrincipal Create(AuthUserDto user, RafDefteriClient client)
    {
        var id = Guid.NewGuid().ToString("N");
        var expiresUtc = DateTimeOffset.UtcNow.Add(Lifetime);
        var (access, refresh) = client.GetTokens();
        if (!string.IsNullOrEmpty(access) && !string.IsNullOrEmpty(refresh))
            SaveToDisk(id, new PersistedSession(access, refresh, expiresUtc));

        AttachPersistence(id, client, expiresUtc);
        _cache.Set(id, client, expiresUtc);

        var claims = new List<Claim>
        {
            new(SessionClaim, id),
            new(ClaimTypes.NameIdentifier, user.AccountId),
            new(ClaimTypes.Name, user.FullName ?? user.UserName)
        };
        claims.AddRange(user.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public RafDefteriClient? Find(ClaimsPrincipal? principal)
    {
        var id = principal?.FindFirstValue(SessionClaim);
        if (!IsValidSessionId(id))
            return null;

        if (_cache.TryGetValue<RafDefteriClient>(id!, out var cached))
            return cached;

        // Cache miss (e.g., after Web server restart): restore from encrypted server-side store
        var stored = LoadFromDisk(id!);
        if (stored is null || stored.ExpiresUtc <= DateTimeOffset.UtcNow)
        {
            DeleteFromDisk(id!);
            return null;
        }

        var client = new RafDefteriClient(_httpFactory.CreateClient("library"), ownsHttpClient: true);
        client.SetTokens(stored.AccessToken, stored.RefreshToken);
        AttachPersistence(id!, client, stored.ExpiresUtc);
        _cache.Set(id!, client, stored.ExpiresUtc);
        return client;
    }

    public RafDefteriClient Require(ClaimsPrincipal principal) =>
        Find(principal) ?? throw new RafDefteriApiException(401, ErrorCodes.Unauthorized, "Oturum sona erdi.");

    public void Remove(ClaimsPrincipal principal)
    {
        var id = principal.FindFirstValue(SessionClaim);
        if (!IsValidSessionId(id))
            return;

        if (_cache.TryGetValue<RafDefteriClient>(id!, out var client))
        {
            _cache.Remove(id!);
            client?.Dispose();
        }
        DeleteFromDisk(id!);
    }

    private void AttachPersistence(string id, RafDefteriClient client, DateTimeOffset expiresUtc)
    {
        client.TokensUpdated += (access, refresh) =>
        {
            if (!string.IsNullOrEmpty(access) && !string.IsNullOrEmpty(refresh))
            {
                if (File.Exists(SessionPath(id)))
                    SaveToDisk(id, new PersistedSession(access, refresh, expiresUtc));
            }
        };
    }

    private void SaveToDisk(string id, PersistedSession data)
    {
        var json = JsonSerializer.Serialize(data);
        var protectedPayload = _protector.Protect(json);
        var path = SessionPath(id);
        var tmp = path + ".tmp";
        lock (_fileLock)
        {
            Directory.CreateDirectory(_sessionsDir);
            File.WriteAllText(tmp, protectedPayload);
            File.Move(tmp, path, overwrite: true);
        }
    }

    private PersistedSession? LoadFromDisk(string id)
    {
        var path = SessionPath(id);
        lock (_fileLock)
        {
            if (!File.Exists(path))
                return null;
            try
            {
                var protectedPayload = File.ReadAllText(path);
                var json = _protector.Unprotect(protectedPayload);
                return JsonSerializer.Deserialize<PersistedSession>(json);
            }
            catch
            {
                return null;
            }
        }
    }

    private void DeleteFromDisk(string id)
    {
        var path = SessionPath(id);
        lock (_fileLock)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Best effort delete
            }
        }
    }

    private void CleanupExpiredSessions()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(_sessionsDir, "*.dat"))
            {
                var id = Path.GetFileNameWithoutExtension(file);
                var data = LoadFromDisk(id);
                if (data is null || data.ExpiresUtc <= DateTimeOffset.UtcNow)
                    DeleteFromDisk(id);
            }
        }
        catch
        {
            // Ignore startup cleanup errors
        }
    }

    private string SessionPath(string id) => Path.Combine(_sessionsDir, $"{id}.dat");

    private static bool IsValidSessionId(string? id) =>
        !string.IsNullOrEmpty(id) && id.Length == 32 && id.All(char.IsAsciiHexDigit);
}

public sealed class LibraryApi(IHttpClientFactory factory)
{
    public RafDefteriClient Open() => new(factory.CreateClient("library"), ownsHttpClient: true);
}

public sealed class LibraryErrorFilter(LibrarySessions sessions, ILogger<LibraryErrorFilter> logger) : IAsyncExceptionFilter
{
    public async Task OnExceptionAsync(ExceptionContext context)
    {
        var http = context.HttpContext;
        var (status, error, detail) = context.Exception switch
        {
            RafDefteriApiException exception => (exception.StatusCode, exception.ErrorCode, (string?)exception.Message),
            ServerUnreachableException => (503, "Unavailable", null),
            _ => (0, "", null)
        };
        if (status == 0)
            return;
        if (status == 401 && http.User.Identity?.IsAuthenticated == true)
        {
            sessions.Remove(http.User);
            await http.SignOutAsync();
            context.Result = new RedirectToActionResult("Login", "Account", new { expired = true });
        }
        else
        {
            logger.LogInformation("Library request failed: {Status} {Code}", status, error);
            http.Response.StatusCode = status;
            var metadata = http.RequestServices.GetRequiredService<IModelMetadataProvider>();
            context.Result = new ViewResult { ViewName = "~/Views/Shared/Problem.cshtml", ViewData = new ViewDataDictionary<ProblemPage>(metadata, context.ModelState) { Model = new ProblemPage(status, error, detail, (context.Exception as RafDefteriApiException)?.Problem?.Errors) } };
        }
        context.ExceptionHandled = true;
    }
}


