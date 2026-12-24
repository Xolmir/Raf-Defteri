// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using RafDefteri.Contracts;

namespace RafDefteri.Web;

public sealed record LoanReport(string? Query, long? MemberId, string? Status, bool ByBook,
    GroupPage<LoanListItemDto> Groups, int Count, int OpenCount, int OverdueCount, int LostCount,
    Func<LoanListItemDto, string> StatusLabel);

public sealed record DebtReport(string? Query, long? MemberId, bool OnlyUnpaid, string? From, string? To,
    GroupPage<DebtDetailDto> Groups, int Count, long Charged, long Paid, long Balance);

public sealed record GroupPage<T>(IReadOnlyList<IGrouping<long, T>> Items, int Count, PageNavigation Pages)
{
    // The API pages individual records. A member's oldest and newest entries can be many pages apart.
    public static async Task<List<T>> ReadRowsAsync(Func<int, Task<PagedResult<T>>> read)
    {
        var first = await read(1);
        var rows = first.Items.ToList();
        for (var page = 2; page <= first.TotalPages; page++)
            rows.AddRange((await read(page)).Items);
        return rows;
    }

    public static GroupPage<T> Create(IEnumerable<T> rows, Func<T, long> key, int page, Func<int, string> url)
    {
        const int size = 8;
        var groups = rows.GroupBy(key).ToArray();
        var pages = Math.Max(1, (groups.Length + size - 1) / size);
        page = Math.Clamp(page, 1, pages);
        return new(groups.Skip((page - 1) * size).Take(size).ToArray(), groups.Length, new(page, pages, url));
    }
}
