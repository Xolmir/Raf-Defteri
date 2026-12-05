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

    public CollectionStorageService()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RafDefteri.TestGui");
        Directory.CreateDirectory(dir);
        FilePath = Path.Combine(dir, "collections.json");
    }

    public List<TestGroup> LoadOrDefault()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var loaded = JsonSerializer.Deserialize<List<TestGroup>>(json, Opts);
                if (loaded is { Count: > 0 })
                    return loaded;
            }
        }
        catch
        {
            // Fall back to defaults.
        }

        var defaults = BuiltInCollections.CreateDefaultGroups();
        Save(defaults);
        return defaults;
    }

    public void Save(IEnumerable<TestGroup> groups)
    {
        try
        {
            var json = JsonSerializer.Serialize(groups, Opts);
            File.WriteAllText(FilePath, json);
        }
        catch
        {
            // Ignore write errors.
        }
    }

    public List<TestGroup> ResetToDefaults()
    {
        var defaults = BuiltInCollections.CreateDefaultGroups();
        Save(defaults);
        return defaults;
    }
}
