// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Globalization;

namespace RafDefteri.Web;

public sealed record Row(IReadOnlyList<object?> Cells, IReadOnlyList<UiLink> Links);
public sealed record UiLink(string Label, string Url);
public sealed record Table(string[] Columns, IEnumerable<Row> Rows, string? Heading = null, string EmptyMessage = "Empty")
{
    public static Row Line(params object?[] values) => new(values, []);
    public static Row With(UiLink link, params object?[] values) => new(values, [link]);
}
public sealed record PageNavigation(int Page, int TotalPages, Func<int, string> Url);
public sealed record Screen(string Title, IReadOnlyList<Table> Tables, IReadOnlyList<UiLink> Links,
    string? SearchAction = null, string? Query = null, PageNavigation? Pages = null, string? SearchSuggest = null);
public sealed record Field(string Name, string Label, object? Value = null, string Type = "text",
    bool Required = true, IReadOnlyList<Choice>? Choices = null, string? Suggest = null, string? Placeholder = null);
public sealed record Choice(string Value, string Label);
public sealed record Editor(string Title, string Action, string Back, IReadOnlyList<Field> Fields);
public sealed record BookPage(RafDefteri.Contracts.BookDetailDto Book, IReadOnlyList<RafDefteri.Contracts.CopyStatusDto> Copies);
public sealed record BooksPage(RafDefteri.Contracts.PagedResult<RafDefteri.Contracts.BookSummaryDto> Books, string? Query);
public sealed record MemberPage(RafDefteri.Contracts.MyProfileDto Profile);
public sealed record ResultPage(string Title, string Back, Table Data);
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
