// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.Json;

namespace RafDefteri.Web;

public sealed class UiText(IWebHostEnvironment environment)
{
    private readonly Dictionary<string, string[]> _catalog =
        JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(ResolveCatalogPath(environment.ContentRootPath))) ?? [];

    private static string ResolveCatalogPath(string contentRoot)
    {
        var primary = Path.Combine(contentRoot, "Localization", "ui.json");
        return File.Exists(primary) ? primary : Path.Combine(AppContext.BaseDirectory, "Localization", "ui.json");
    }

    public bool English => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    public string this[string key] => _catalog.TryGetValue(key, out var pair) ? pair[English ? 1 : 0] : key;
}

public sealed record ProblemPage(int Status, string Code, string? Detail, IReadOnlyDictionary<string, string[]>? Fields = null);


