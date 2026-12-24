// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.RegularExpressions;

namespace RafDefteri.Web;

public sealed record Row(IReadOnlyList<object?> Cells, IReadOnlyList<UiLink> Links);
public sealed record UiLink(string Label, string Url, bool Current = false);
public sealed record Table(string[] Columns, IEnumerable<Row> Rows, string? Heading = null, string EmptyMessage = "Empty")
{
    public static Row Line(params object?[] values) => new(values, []);
    public static Row With(UiLink link, params object?[] values) => new(values, [link]);
}
public sealed record PageNavigation(int Page, int TotalPages, Func<int, string> Url);
public sealed record Screen(string Title, IReadOnlyList<Table> Tables, IReadOnlyList<UiLink> Links,
    string? SearchAction = null, string? Query = null, PageNavigation? Pages = null, string? SearchSuggest = null, IReadOnlyDictionary<string, string?>? SearchFields = null)
{
    public IReadOnlyList<Table> Summaries { get; init; } = [];
}
public sealed record Field(string Name, string Label, object? Value = null, string Type = "text",
    bool Required = true, IReadOnlyList<Choice>? Choices = null, string? Suggest = null, string? Placeholder = null, string? InputMode = null);
public sealed record Choice(string Value, string Label);
public sealed record Editor(string Title, string Action, string Back, IReadOnlyList<Field> Fields, Table? Context = null, string? Note = null, string? SubmitLabel = null,
    string? Error = null);
public sealed record BookPage(RafDefteri.Contracts.BookDetailDto Book, IReadOnlyList<RafDefteri.Contracts.CopyStatusDto> Copies);
public sealed record BooksPage(RafDefteri.Contracts.PagedResult<RafDefteri.Contracts.BookSummaryDto> Books, string? Query, string? Subject);

public sealed record ResultPage(string Title, string Back, Table Data, IReadOnlyList<UiLink>? Links = null);
public sealed record AccountSettingsPage(
    RafDefteri.Contracts.AuthUserDto User,
    RafDefteri.Contracts.TwoFactorStatusDto TwoFactor,
    string? Notice = null);
public sealed record TwoFactorPage(
    RafDefteri.Contracts.TwoFactorStatusDto Status,
    RafDefteri.Contracts.TwoFactorSetupDto? Setup = null,
    string? QrSvg = null,
    IReadOnlyList<string>? RecoveryCodes = null,
    string? Error = null,
    string? Notice = null);

public static class Display
{
    public static string Text(object? value, UiText text) => value switch
    {
        null => "—",
        bool flag => text[flag ? "Yes" : "No"],
        string label => text[label],
        _ => Convert.ToString(value, CultureInfo.CurrentCulture) ?? "—"
    };

    public static string? Date(long? unix) => LibraryTime(unix)?.ToString("g");
    public static string? IsoDate(long? unix) => LibraryTime(unix)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateTimeOffset? LibraryTime(long? unix) => unix is { } timestamp
        ? TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.FromUnixTimeSeconds(timestamp), "Europe/Istanbul")
        : null;
    public static string Money(long value) => (value / 100m).ToString("N2") + " ₺";
}


public static class LiraAmount
{
    private static readonly Regex FormatPattern = new(@"\A[0-9]+(?:[.,][0-9]{1,2})?\z", RegexOptions.CultureInvariant);

    public static string? Format(long? kurus) =>
        (kurus / 100m)?.ToString("F2", CultureInfo.CurrentCulture);

    public static bool TryParse(string? input, out long kurus)
    {
        kurus = 0;
        var value = input?.Trim();
        if (value is null || !FormatPattern.IsMatch(value) ||
            !decimal.TryParse(value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var lira) ||
            lira > long.MaxValue / 100m)
            return false;

        kurus = (long)(lira * 100m);
        return true;
    }
}

public sealed record WarningList(IReadOnlyList<RafDefteri.Contracts.WarningDto> Items, int Total,
    string? Query, string? Type, string Sort, bool OnlyActive, bool Staff, long? MemberId = null, PageNavigation? Pages = null);
