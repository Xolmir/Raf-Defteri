// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Text.Json;

namespace RafDefteri.Server.Infrastructure;

public sealed class DataDirGuard : IDisposable
{
    private FileStream? _lockStream;

    private sealed record InstanceMeta(string Environment, string InstanceName, DateTimeOffset CreatedAtUtc);

    public static DataDirGuard Acquire(ResolvedStoragePaths paths, ServerSettings server, BootstrapSettings bootstrap, TestingSettings testing)
    {
        var isProd = string.Equals(server.Environment, "Production", StringComparison.OrdinalIgnoreCase);
        if (isProd && (testing.AllowClockOverride || bootstrap.SeedDemoData))
        {
            throw new InvalidOperationException(
                "Production ortamında Testing:AllowClockOverride veya Bootstrap:SeedDemoData açık olamaz.");
        }

        paths.EnsureDirectoriesExist();

        FileStream lockStream;
        try
        {
            lockStream = new FileStream(
                paths.LockFilePath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException(
                $"Veri dizini ({paths.DataDir}) zaten başka bir RafDefteri.Server örneği tarafından kilitli.", ex);
        }

        try
        {
            if (File.Exists(paths.InstanceMetaPath))
            {
                var existing = JsonSerializer.Deserialize<InstanceMeta>(File.ReadAllText(paths.InstanceMetaPath));
                if (existing is not null &&
                    string.Equals(existing.Environment, "Production", StringComparison.OrdinalIgnoreCase) &&
                    !isProd)
                {
                    throw new InvalidOperationException(
                        $"Veri dizini ({paths.DataDir}) 'Production' damgalı. '{server.Environment}' ortamındaki sunucu bu dizini açamaz.");
                }
            }
            else
            {
                var meta = new InstanceMeta(server.Environment, server.InstanceName, DateTimeOffset.UtcNow);
                File.WriteAllText(paths.InstanceMetaPath, JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true }));
            }

            return new DataDirGuard { _lockStream = lockStream };
        }
        catch
        {
            lockStream.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _lockStream?.Dispose();
        _lockStream = null;
    }
}
