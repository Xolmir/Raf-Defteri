// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

namespace RafDefteri.Server.Infrastructure;

public sealed class ServerSettings
{
    public string Scheme { get; set; } = "http";
    public string Host { get; set; } = "127.0.0.1";
    public int Port { get; set; } = 5000;
    public string? Urls { get; set; }
    public string Environment { get; set; } = "Development";
    public string InstanceName { get; set; } = "dev-local";
    public bool PrintStartupInfoJson { get; set; }

    public string ResolveUrls()
    {
        if (!string.IsNullOrWhiteSpace(Urls))
            return Urls.Trim();

        var scheme = string.IsNullOrWhiteSpace(Scheme) ? "http" : Scheme.Trim();
        var host = string.IsNullOrWhiteSpace(Host) ? "127.0.0.1" : Host.Trim();
        if (host.Contains(':') && !host.StartsWith('['))
            host = $"[{host}]";

        return $"{scheme}://{host}:{Port}";
    }
}

public sealed class StorageSettings
{
    public string DataDir { get; set; } = "./data";
    public string DatabaseFileName { get; set; } = "kutuphane.db";
}

public sealed class CirculationSettings
{
    public string TimeZoneId { get; set; } = "Europe/Istanbul";
    public bool AutoMarkLostEnabled { get; set; } = true;
    public int LostScanIntervalMinutes { get; set; } = 60;
}

public sealed class BootstrapSettings
{
    public bool ApplySchemaOnStartup { get; set; } = true;
    public bool SeedDefaultAdmin { get; set; } = true;
    public bool SeedDemoData { get; set; }
    public string DefaultAdminUserName { get; set; } = "admin";
    public string DefaultAdminEmail { get; set; } = "admin@rafdefteri.local";
    public string? DefaultAdminPassword { get; set; }
}

public sealed class TestingSettings
{
    public bool AllowClockOverride { get; set; }
}

public sealed class ResolvedStoragePaths
{
    public string DataDir { get; }
    public string DatabasePath { get; }
    public string KeysDir { get; }
    public string LogsDir { get; }
    public string BackupsDir { get; }
    public string LockFilePath { get; }
    public string InstanceMetaPath { get; }
    public string ConnectionString { get; }

    public ResolvedStoragePaths(StorageSettings storage, string baseDirectory)
    {
        var rawDir = string.IsNullOrWhiteSpace(storage.DataDir) ? "./data" : storage.DataDir;
        DataDir = Path.GetFullPath(Path.IsPathRooted(rawDir) ? rawDir : Path.Combine(baseDirectory, rawDir));
        var dbName = string.IsNullOrWhiteSpace(storage.DatabaseFileName) ? "kutuphane.db" : storage.DatabaseFileName;
        DatabasePath = Path.Combine(DataDir, dbName);
        KeysDir = Path.Combine(DataDir, "keys");
        LogsDir = Path.Combine(DataDir, "logs");
        BackupsDir = Path.Combine(DataDir, "backups");
        LockFilePath = Path.Combine(DataDir, "server.lock");
        InstanceMetaPath = Path.Combine(DataDir, ".instance-meta.json");
        ConnectionString = $"Data Source={DatabasePath};Foreign Keys=True;Pooling=True";
    }

    public void EnsureDirectoriesExist()
    {
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(KeysDir);
        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(BackupsDir);
    }
}
