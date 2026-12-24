// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using RafDefteri.Contracts;

namespace RafDefteri.Web;

public sealed record BookReport(BookSummaryDto Book, IReadOnlyList<LoanListItemDto> Loans);
public sealed record BookDirectory(IReadOnlyList<BookReport> Books, int Total, string? Query, bool? Active, PageNavigation Pages);
public sealed record BookRecord(BookReport Report, IReadOnlyList<CopyStatusDto> Copies, string? Summary);
public sealed record AuthorGroup(AuthorDto Author, IReadOnlyList<BookReport> Books);
public sealed record AuthorDirectory(IReadOnlyList<AuthorGroup> Groups, int Total, string? Query, PageNavigation Pages);
public sealed record AuthorRecord(AuthorGroup Group, PageNavigation Pages);
public sealed record MemberDirectory(IReadOnlyList<MemberSummaryDto> Members, int Total, string? Query, string? Status, PageNavigation Pages);
public sealed record MemberRecord(MemberDetailDto Member, IReadOnlyList<LoanListItemDto> Loans, IReadOnlyList<WarningDto> Warnings);

public sealed record NewMemberForm(string? KartNo, string AdSoyad, long UyeTuruId, string? Durum);
public sealed record NewCopyForm(string? Barkod, string RafNo, string? FizikselDurum);

internal static class RecordCodes
{
    public static string Resolve(string? supplied, string prefix) =>
        string.IsNullOrWhiteSpace(supplied) ? $"{prefix}-{Guid.NewGuid():N}"[..14].ToUpperInvariant() : supplied.Trim();
}
