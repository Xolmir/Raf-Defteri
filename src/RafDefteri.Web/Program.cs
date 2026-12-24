// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RafDefteri.Contracts;
using RafDefteri.Web;
using RafDefteri.Web.Summaries;

var cwd = Directory.GetCurrentDirectory();
var baseDir = AppContext.BaseDirectory;
var useBaseAsRoot = !File.Exists(Path.Combine(cwd, "Localization", "ui.json")) &&
                    File.Exists(Path.Combine(baseDir, "Localization", "ui.json")) &&
                    Directory.Exists(Path.Combine(baseDir, "wwwroot"));
var builder = useBaseAsRoot
    ? WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = baseDir, WebRootPath = Path.Combine(baseDir, "wwwroot") })
    : WebApplication.CreateBuilder(args);
var api = builder.Configuration.GetSection("Api").Get<ApiOptions>() ?? new();
if (api.Scheme is not ("http" or "https") || Uri.CheckHostName(api.Host) == UriHostNameType.Unknown || api.Port is < 1 or > 65535)
    throw new InvalidOperationException("Api:Scheme, Api:Host, Api:Port");

builder.Services.AddHttpClient("library", client =>
{
    client.BaseAddress = new UriBuilder(api.Scheme, api.Host, api.Port).Uri;
    client.Timeout = TimeSpan.FromSeconds(15);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false });
static void ConfigureResearchClient(HttpClient client)
{
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RafDefteri/1.0 (+https://github.com/Xolmir/Raf-Defteri)");
    client.MaxResponseContentBufferSize = 1024 * 1024;
}
static HttpClientHandler PublicHandler() => new() { UseCookies = false, AllowAutoRedirect = false };
builder.Services.AddHttpClient<BookResearch>(client =>
{
    ConfigureResearchClient(client);
    client.Timeout = TimeSpan.FromSeconds(8);
}).ConfigurePrimaryHttpMessageHandler(PublicHandler);
builder.Services.AddHttpClient<BookDrafts>(client =>
{
    ConfigureResearchClient(client);
    client.Timeout = TimeSpan.FromSeconds(25);
}).ConfigurePrimaryHttpMessageHandler(PublicHandler);

var rawStateDir = builder.Configuration["Web:StateDir"];
var stateRoot = Path.GetFullPath(string.IsNullOrWhiteSpace(rawStateDir)
    ? Path.Combine(builder.Environment.ContentRootPath, ".web-state")
    : rawStateDir);
var statePaths = new WebStatePaths(
    stateRoot,
    Path.Combine(stateRoot, "keys"),
    Path.Combine(stateRoot, "sessions"));
Directory.CreateDirectory(statePaths.KeysDir);
Directory.CreateDirectory(statePaths.SessionsDir);

builder.Services.AddSingleton(statePaths);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(statePaths.KeysDir))
    .SetApplicationName("RafDefteri.Web");

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("suggest", context =>
    {
        var key = context.User.FindFirstValue(ClaimTypes.NameIdentifier)
                  ?? context.Connection.RemoteIpAddress?.ToString()
                  ?? "anonymous";
        return RateLimitPartition.GetSlidingWindowLimiter(key, _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromSeconds(10),
            SegmentsPerWindow = 5,
            QueueLimit = 0
        });
    });
    options.AddPolicy("login", context =>
    {
        var key = context.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 15,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
});

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<LibrarySessions>();
builder.Services.AddScoped<LibraryApi>();
builder.Services.AddSingleton<UiText>();
builder.Services.AddScoped<LibraryErrorFilter>();
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    options.Filters.AddService<LibraryErrorFilter>();
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "RafDefteri.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.LoginPath = "/login";
    options.AccessDeniedPath = "/forbidden";
    options.ExpireTimeSpan = LibrarySessions.Lifetime;
    options.SlidingExpiration = false;
    options.Events.OnValidatePrincipal = async context =>
    {
        var sessions = context.HttpContext.RequestServices.GetRequiredService<LibrarySessions>();
        if (sessions.Find(context.Principal) is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync();
        }
    };
});
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Member", policy => policy.RequireRole(Roles.Uye))
    .AddPolicy("Staff", policy => policy.RequireRole(Roles.Gorevli, Roles.Yonetici))
    .AddPolicy("Admin", policy => policy.RequireRole(Roles.Yonetici));

var app = builder.Build();
app.UseExceptionHandler("/error/500");
app.UseStatusCodePagesWithReExecute("/error/{0}");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture("tr-TR"),
    SupportedCultures = [new CultureInfo("tr-TR"), new CultureInfo("en-US")],
    SupportedUICultures = [new CultureInfo("tr-TR"), new CultureInfo("en-US")],
    RequestCultureProviders = [new CookieRequestCultureProvider()]
});
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "same-origin";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    await next();
});
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.Run();

internal sealed record ApiOptions(string Scheme = "http", string Host = "127.0.0.1", int Port = 5000);

