// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Text.Encodings.Web;
using System.Text.Json;
using RafDefteri.TestGui.Models;

namespace RafDefteri.TestGui.Services;

public sealed class CollectionStorageService
{
    private static readonly JsonSerializerOptions Opts = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public string FilePath { get; }

    public string? BackupPath { get; private set; }
    public string? SaveError { get; private set; }
    public event Action? StatusChanged;
    private bool _backupRequired;

    private readonly Func<List<TestGroup>> _defaults;

    public CollectionStorageService(Func<List<TestGroup>> defaults, string? directory = null)
    {
        _defaults = defaults;
        var dir = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RafDefteri.TestGui");
        FilePath = Path.Combine(dir, "collections.json");
    }

    public List<TestGroup> LoadOrDefault()
    {
        try
        {
            var loaded = JsonSerializer.Deserialize<List<TestGroup>>(File.ReadAllText(FilePath), Opts);
            if (loaded is { Count: > 0 } && loaded.All(g => g?.Items is not null &&
                g.Items.All(i => i?.Headers is not null && i.Headers.All(h => h is not null))))
                return loaded;
            _backupRequired = true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // First launch.
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _backupRequired = true;
        }

        return ResetToDefaults();
    }

    public void Save(IEnumerable<TestGroup> groups)
    {
        var temp = $"{FilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            if (_backupRequired)
            {
                var backup = $"{FilePath}.{Guid.NewGuid():N}.bak";
                File.Copy(FilePath, backup);
                BackupPath = backup;
                _backupRequired = false;
            }

            File.WriteAllText(temp, JsonSerializer.Serialize(groups, Opts));
            File.Move(temp, FilePath, overwrite: true);
            SaveError = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            SaveError = ex.Message;
            try { File.Delete(temp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                SaveError += " " + cleanup.Message;
            }
        }
        StatusChanged?.Invoke();
    }

    public List<TestGroup> ResetToDefaults()
    {
        var defaults = _defaults();
        Save(defaults);
        return defaults;
    }
}
