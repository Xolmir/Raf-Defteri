// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RafDefteri.ClientSdk;
using RafDefteri.Server.Infrastructure;

namespace RafDefteri.Tests;

public sealed class IsolatedServerFixture : IDisposable
{
    public string TempDataDir { get; }
    public WebApplicationFactory<Program> Factory { get; }
    public ILibraryClock Clock => Factory.Services.GetRequiredService<ILibraryClock>();

    public IsolatedServerFixture(bool seedDemo = true)
    {
        TempDataDir = Path.Combine(Path.GetTempPath(), "RafDefteriTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(TempDataDir);

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, cfg) =>
            {
                cfg.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Server:Host"] = "127.0.0.1",
                    ["Server:Port"] = "0",
                    ["Server:Environment"] = "Testing",
                    ["Server:InstanceName"] = "xunit-isolated",
                    ["Server:PrintStartupInfoJson"] = "false",
                    ["Storage:DataDir"] = TempDataDir,
                    ["Storage:DatabaseFileName"] = "kutuphane.db",
                    ["Circulation:TimeZoneId"] = "Europe/Istanbul",
                    ["Circulation:AutoMarkLostEnabled"] = "false",
                    ["Bootstrap:ApplySchemaOnStartup"] = "true",
                    ["Bootstrap:SeedDefaultAdmin"] = "true",
                    ["Bootstrap:SeedDemoData"] = seedDemo ? "true" : "false",
                    ["Bootstrap:DefaultAdminUserName"] = "admin",
                    ["Bootstrap:DefaultAdminEmail"] = "admin@rafdefteri.local",
                    ["Bootstrap:DefaultAdminPassword"] = "Admin123!",
                    ["Testing:AllowClockOverride"] = "true"
                });
            });
        });

        // Trigger host startup & DB bootstrap
        _ = Factory.CreateClient();
    }

    public HttpClient CreateRawHttpClient() => Factory.CreateClient();

    public RafDefteriClient CreateSdkClient() => new(Factory.CreateClient(), ownsHttpClient: true);

    public async Task<RafDefteriClient> CreateAuthenticatedClientAsync(string userName, string password)
    {
        var client = CreateSdkClient();
        await client.LoginAsync(userName, password);
        return client;
    }

    public void Dispose()
    {
        Factory.Dispose();
        try
        {
            if (Directory.Exists(TempDataDir))
                Directory.Delete(TempDataDir, recursive: true);
        }
        catch
        {
            // Temp cleanup best effort on Windows file handles.
        }
    }
}
