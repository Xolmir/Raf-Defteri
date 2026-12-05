// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RafDefteri.Contracts;
using RafDefteri.Server.Data;
using RafDefteri.Server.Endpoints;
using RafDefteri.Server.Infrastructure;
using RafDefteri.Server.Security;
using RafDefteri.Server.Services;

var (configFilePath, parentPid, filteredArgs) = ExtractCustomArgs(args);

var builder = WebApplication.CreateBuilder(filteredArgs);

string relativePathBase;
if (!string.IsNullOrWhiteSpace(configFilePath))
{
    var fullConfigPath = Path.GetFullPath(configFilePath);
    if (!File.Exists(fullConfigPath))
        throw new FileNotFoundException($"Yapılandırma dosyası bulunamadı: {fullConfigPath}");

    builder.Configuration.AddJsonFile(fullConfigPath, optional: false, reloadOnChange: false);
    builder.Configuration.AddEnvironmentVariables("RAFDEFTERI_");
    builder.Configuration.AddCommandLine(filteredArgs);
    relativePathBase = Path.GetDirectoryName(fullConfigPath) ?? Directory.GetCurrentDirectory();
}
else
{
    builder.Configuration.AddEnvironmentVariables("RAFDEFTERI_");
    builder.Configuration.AddCommandLine(filteredArgs);
    relativePathBase = Directory.GetCurrentDirectory();
}

// Configure Kestrel URLs from Host/Port (or explicit Urls override)
var initialServerSettings = builder.Configuration.GetSection("Server").Get<ServerSettings>() ?? new ServerSettings();
var initialUrls = initialServerSettings.ResolveUrls();
if (!string.IsNullOrWhiteSpace(initialUrls))
{
    builder.WebHost.UseUrls(initialUrls);
}

// Resolve all settings lazily from IConfiguration so WebApplicationFactory.ConfigureAppConfiguration overrides work cleanly.
builder.Services.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection("Server").Get<ServerSettings>() ?? new ServerSettings());
builder.Services.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection("Storage").Get<StorageSettings>() ?? new StorageSettings());
builder.Services.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection("Circulation").Get<CirculationSettings>() ?? new CirculationSettings());
builder.Services.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection("Bootstrap").Get<BootstrapSettings>() ?? new BootstrapSettings());
builder.Services.AddSingleton(sp => sp.GetRequiredService<IConfiguration>().GetSection("Testing").Get<TestingSettings>() ?? new TestingSettings());

builder.Services.AddSingleton(sp =>
{
    var storage = sp.GetRequiredService<StorageSettings>();
    return new ResolvedStoragePaths(storage, relativePathBase);
});

builder.Services.AddSingleton(sp => DataDirGuard.Acquire(
    sp.GetRequiredService<ResolvedStoragePaths>(),
    sp.GetRequiredService<ServerSettings>(),
    sp.GetRequiredService<BootstrapSettings>(),
    sp.GetRequiredService<TestingSettings>()));

builder.Services.AddSingleton<ILibraryClock>(sp =>
{
    var circ = sp.GetRequiredService<CirculationSettings>();
    var testing = sp.GetRequiredService<TestingSettings>();
    return new LibraryClock(circ.TimeZoneId, testing.AllowClockOverride);
});

builder.Services.AddSingleton<SqliteDb>();

builder.Services.AddDataProtection();
builder.Services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(sp =>
    new ConfigureOptions<KeyManagementOptions>(opt =>
    {
        var paths = sp.GetRequiredService<ResolvedStoragePaths>();
        paths.EnsureDirectoriesExist();
        opt.XmlRepository = new FileSystemXmlRepository(new DirectoryInfo(paths.KeysDir), sp.GetRequiredService<ILoggerFactory>());
    }));
builder.Services.AddSingleton<IConfigureOptions<DataProtectionOptions>>(sp =>
    new ConfigureOptions<DataProtectionOptions>(opt =>
    {
        var server = sp.GetRequiredService<ServerSettings>();
        opt.ApplicationDiscriminator = $"RafDefteri-{server.InstanceName}";
    }));

builder.Services.AddDbContext<AppIdentityDbContext>((sp, opt) =>
{
    var paths = sp.GetRequiredService<ResolvedStoragePaths>();
    opt.UseSqlite(paths.ConnectionString);
});

builder.Services.AddIdentityCore<IdentityUser>(opt =>
    {
        opt.Password.RequiredLength = 6;
        opt.Password.RequireDigit = true;
        opt.Password.RequireUppercase = false;
        opt.Password.RequireLowercase = true;
        opt.Password.RequireNonAlphanumeric = false;
        opt.User.RequireUniqueEmail = false;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppIdentityDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddAuthentication(IdentityConstants.BearerScheme)
    .AddBearerToken(IdentityConstants.BearerScheme, opt =>
    {
        opt.BearerTokenExpiration = TimeSpan.FromMinutes(15);
        opt.RefreshTokenExpiration = TimeSpan.FromDays(7);
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(ApiEndpoints.PolicyAuthenticated, p => p.RequireAuthenticatedUser())
    .AddPolicy(ApiEndpoints.PolicyUye, p => p.RequireRole(Roles.Uye))
    .AddPolicy(ApiEndpoints.PolicyGorevli, p => p.RequireRole(Roles.Gorevli, Roles.Yonetici))
    .AddPolicy(ApiEndpoints.PolicyYonetici, p => p.RequireRole(Roles.Yonetici));

builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<CatalogService>();
builder.Services.AddScoped<MemberAndRuleService>();
builder.Services.AddScoped<CirculationService>();
builder.Services.AddScoped<DebtWarningAdminService>();
builder.Services.AddHostedService<LostBookMonitorService>();

builder.Services.ConfigureHttpJsonOptions(opt =>
{
    opt.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
});

builder.Services.AddOpenApi();

var app = builder.Build();

// Acquire DataDir lock & verify instance metadata immediately before handling requests or DB bootstrap.
var dataDirGuard = app.Services.GetRequiredService<DataDirGuard>();
var serverSettings = app.Services.GetRequiredService<ServerSettings>();
var paths = app.Services.GetRequiredService<ResolvedStoragePaths>();

// Global ProblemDetails error handling + standardized 401/403 responses
app.Use(async (ctx, next) =>
{
    try
    {
        await next();

        if (!ctx.Response.HasStarted && ctx.Response.StatusCode == StatusCodes.Status401Unauthorized)
        {
            await ProblemDetailsHelper.WriteProblemAsync(ctx,
                ProblemDetailsHelper.Create(401, ErrorCodes.Unauthorized, "Yetkisiz erişim", "Geçerli bir Bearer token gereklidir."));
        }
        else if (!ctx.Response.HasStarted && ctx.Response.StatusCode == StatusCodes.Status403Forbidden)
        {
            await ProblemDetailsHelper.WriteProblemAsync(ctx,
                ProblemDetailsHelper.Create(403, ErrorCodes.Forbidden, "Erişim reddedildi", "Bu işlem için yetkiniz bulunmuyor."));
        }
    }
    catch (ApiException ex)
    {
        if (!ctx.Response.HasStarted)
        {
            await ProblemDetailsHelper.WriteProblemAsync(ctx,
                ProblemDetailsHelper.Create(ex.StatusCode, ex.ErrorCode, ex.Title, ex.Message, ex.Errors));
        }
    }
    catch (BadHttpRequestException ex)
    {
        if (!ctx.Response.HasStarted)
        {
            await ProblemDetailsHelper.WriteProblemAsync(ctx,
                ProblemDetailsHelper.Create(400, ErrorCodes.ValidationError, "Geçersiz istek gövdesi", ex.Message));
        }
    }
    catch (Exception ex)
    {
        var logger = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("GlobalExceptionHandler");
        logger.LogError(ex, "Beklenmeyen sunucu hatası.");
        if (!ctx.Response.HasStarted)
        {
            await ProblemDetailsHelper.WriteProblemAsync(ctx,
                ProblemDetailsHelper.Create(500, "INTERNAL_ERROR", "Beklenmeyen sunucu hatası", "İşlem sırasında beklenmeyen bir hata oluştu."));
        }
    }
});

app.UseAuthentication();
app.UseMiddleware<LiveSecurityValidationMiddleware>();
app.UseAuthorization();

app.MapOpenApi("/openapi/v1.json");
app.MapRafDefteriApi();

await DatabaseBootstrapper.InitializeAsync(app.Services);

// Graceful shutdown: WAL checkpoint & lock release
app.Lifetime.ApplicationStopped.Register(() =>
{
    app.Services.GetRequiredService<SqliteDb>().TryCheckpointOnShutdown();
    dataDirGuard.Dispose();
});

if (serverSettings.PrintStartupInfoJson)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        var server = app.Services.GetRequiredService<IServer>();
        var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses;
        var baseUrl = addresses?.FirstOrDefault() ?? serverSettings.ResolveUrls();
        var info = JsonSerializer.Serialize(new
        {
            status = "ready",
            instance = serverSettings.InstanceName,
            environment = serverSettings.Environment,
            baseUrl,
            databasePath = paths.DatabasePath
        });
        Console.WriteLine(info);
        Console.Out.Flush();
    });
}

// If launched as an isolated child server (--parent-pid <pid>), shut down automatically if the parent exits or crashes.
if (parentPid.HasValue && parentPid.Value > 0)
{
    var watchedPid = parentPid.Value;
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        _ = Task.Run(async () =>
        {
            while (!app.Lifetime.ApplicationStopping.IsCancellationRequested)
            {
                try
                {
                    using var parent = Process.GetProcessById(watchedPid);
                    if (parent.HasExited)
                    {
                        app.Lifetime.StopApplication();
                        return;
                    }
                }
                catch
                {
                    app.Lifetime.StopApplication();
                    return;
                }

                await Task.Delay(1000);
            }
        });
    });
}

app.Run();

static (string? ConfigPath, int? ParentPid, string[] RemainingArgs) ExtractCustomArgs(string[] rawArgs)
{
    string? configPath = null;
    int? parentPid = null;
    var remaining = new List<string>(rawArgs.Length);

    for (var i = 0; i < rawArgs.Length; i++)
    {
        var arg = rawArgs[i];
        if (string.Equals(arg, "--config", StringComparison.OrdinalIgnoreCase) && i + 1 < rawArgs.Length)
        {
            configPath = rawArgs[++i];
        }
        else if (arg.StartsWith("--config=", StringComparison.OrdinalIgnoreCase))
        {
            configPath = arg["--config=".Length..];
        }
        else if (string.Equals(arg, "--parent-pid", StringComparison.OrdinalIgnoreCase) && i + 1 < rawArgs.Length &&
                 int.TryParse(rawArgs[i + 1], out var parsedPid))
        {
            parentPid = parsedPid;
            i++;
        }
        else if (arg.StartsWith("--parent-pid=", StringComparison.OrdinalIgnoreCase) &&
                 int.TryParse(arg["--parent-pid=".Length..], out var eqPid))
        {
            parentPid = eqPid;
        }
        else if (string.Equals(arg, "--print-startup-info", StringComparison.OrdinalIgnoreCase))
        {
            remaining.Add("--Server:PrintStartupInfoJson=true");
        }
        else
        {
            remaining.Add(arg);
        }
    }

    return (configPath, parentPid, remaining.ToArray());
}

public partial class Program;
