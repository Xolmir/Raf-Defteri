// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Text.Json;

namespace RafDefteri.TestGui.Services;

public sealed class LocalizationManager
{
    private sealed record LocaleDocument(string? Code, Dictionary<string, string>? Strings);

    private Dictionary<string, string> _strings = new(StringComparer.OrdinalIgnoreCase);

    public string CurrentLanguage { get; private set; } = "tr";

    public LocalizationManager()
    {
        Load("tr");
    }

    public bool Load(string langCode)
    {
        var path = ResolveLocalePath(langCode);
        if (!File.Exists(path))
            return false;

        try
        {
            var json = File.ReadAllText(path);
            var doc = JsonSerializer.Deserialize<LocaleDocument>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            if (doc?.Strings is null)
                return false;

            _strings = new Dictionary<string, string>(doc.Strings, StringComparer.OrdinalIgnoreCase);
            CurrentLanguage = langCode.ToLowerInvariant();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public string T(string key) => _strings.TryGetValue(key, out var val) ? val : key;

    public string F(string key, params object[] args) => string.Format(T(key), args);

    public void Toggle() => Load(CurrentLanguage == "tr" ? "en" : "tr");

    private static string ResolveLocalePath(string langCode)
    {
        var file = $"{langCode.ToLowerInvariant()}.json";
        var dev = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "locales", file));
        if (File.Exists(dev)) return dev;
        return Path.Combine(AppContext.BaseDirectory, "locales", file);
    }
}
