using System.Globalization;
using System.Text.Json;

namespace RafDefteri.Web;

public sealed class UiText(IWebHostEnvironment environment)
{
    private readonly Dictionary<string, string[]> _catalog =
        JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(
            Path.Combine(environment.ContentRootPath, "Localization", "ui.json"))) ?? [];

    public bool English => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    public string this[string key] => _catalog.TryGetValue(key, out var pair) ? pair[English ? 1 : 0] : key;
}

public sealed record ProblemPage(int Status, string Code, string? Detail, IReadOnlyDictionary<string, string[]>? Fields = null);


