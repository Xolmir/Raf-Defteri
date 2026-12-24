// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RafDefteri.ClientSdk;
using RafDefteri.Contracts;

namespace RafDefteri.Web.Controllers;

public sealed record SuggestItem(string Value, string Label, string? Meta = null, string? Href = null, string? Cover = null);

[EnableRateLimiting("suggest")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SuggestController(LibraryApi library, LibrarySessions sessions, UiText text) : Controller
{
    private const int MaxQueryLength = 60;
    private const int MaxResults = 8;
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    [HttpGet("/suggest/books")]
    public async Task<IActionResult> PublicBooks(string? q, CancellationToken ct)
    {
        var term = CleanQuery(q);
        using var client = library.Open();
        var data = await client.GetBooksAsync(q: term, aktif: true, page: 1, pageSize: MaxResults, ct: ct);
        var items = data.Items.Select(b => new SuggestItem(
            b.Baslik,
            b.Baslik,
            $"{string.Join(", ", b.Yazarlar.Select(a => a.AdSoyad))} · {b.RaftakiNusha}/{b.ToplamNusha} {text["OnShelf"]}",
            $"/books/{b.KitapId}", CoverArt.Url(b.Baslik, b.Yazarlar.FirstOrDefault()?.AdSoyad ?? ""))).ToList();
        return Ok(items);
    }

    [HttpGet("/suggest/authors")]
    public async Task<IActionResult> PublicAuthors(string? q, CancellationToken ct)
    {
        var term = CleanQuery(q);
        using var client = library.Open();
        var data = await client.GetAuthorsAsync(q: term, aktif: true, page: 1, pageSize: MaxResults, ct: ct);
        var items = data.Items.Select(a => new SuggestItem(
            a.AdSoyad,
            a.AdSoyad,
            $"{a.KitapSayisi} {text["Books"]}",
            $"/authors/{a.YazarId}")).ToList();
        return Ok(items);
    }

    [Authorize(Policy = "Staff")]
    [HttpGet("/staff/suggest/books")]
    public async Task<IActionResult> StaffBooks(string? q, CancellationToken ct)
    {
        var term = CleanQuery(q);
        var api = sessions.Require(User);
        var data = await api.GetBooksAsync(q: term, page: 1, pageSize: MaxResults, ct: ct);
        var items = data.Items.Select(b => new SuggestItem(
            b.Baslik,
            b.Baslik,
            $"{string.Join(", ", b.Yazarlar.Select(a => a.AdSoyad))} · {b.RaftakiNusha}/{b.ToplamNusha} {text["OnShelf"]}",
            $"/staff/books/{b.KitapId}", CoverArt.Url(b.Baslik, b.Yazarlar.FirstOrDefault()?.AdSoyad ?? ""))).ToList();
        return Ok(items);
    }

    [Authorize(Policy = "Staff")]
    [HttpGet("/staff/suggest/authors")]
    public async Task<IActionResult> StaffAuthors(string? q, CancellationToken ct)
    {
        var authors = await sessions.Require(User).GetAuthorsAsync(q: CleanQuery(q), pageSize: MaxResults, ct: ct);
        return Ok(authors.Items.Select(a => new SuggestItem(a.AdSoyad, a.AdSoyad,
            $"{a.KitapSayisi} {text["Books"]} · {text[a.Aktif ? "Active" : "Inactive"]}", $"/staff/authors/{a.YazarId}")));
    }

    [Authorize(Policy = "Staff")]
    [HttpGet("/staff/suggest/members")]
    public async Task<IActionResult> StaffMembers(string? q, bool onlyActive = true, string valueMode = "card", CancellationToken ct = default)
    {
        var term = CleanQuery(q);
        var api = sessions.Require(User);
        var durum = onlyActive ? MemberStatuses.Aktif : null;
        var data = await api.GetMembersAsync(q: term, durum: durum, page: 1, pageSize: MaxResults, ct: ct);

        var useId = string.Equals(valueMode, "id", StringComparison.OrdinalIgnoreCase);
        var items = data.Items.Select(m => new SuggestItem(
            useId ? m.UyeId.ToString(CultureInfo.InvariantCulture) : m.KartNo,
            m.AdSoyad,
            (data.Items.Count(other => other.AdSoyad == m.AdSoyad) > 1 ? $"{m.KartNo} · " : "") + $"{m.UyeTuruAd} · {text[m.Durum]} · {m.AktifOduncSayisi} {text["OpenLoans"]}")).ToList();
        return Ok(items);
    }

    [Authorize(Policy = "Staff")]
    [HttpGet("/staff/suggest/available-copies")]
    public async Task<IActionResult> AvailableCopies(string? q, CancellationToken ct)
    {
        var term = CleanQuery(q);
        var api = sessions.Require(User);
        var results = new List<SuggestItem>(MaxResults);
        var seenBarcodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Direct barcode lookup if query looks like a barcode
        if (!string.IsNullOrEmpty(term))
        {
            try
            {
                var direct = await api.LookupCopyByBarcodeAsync(term, ct);
                if (direct.KitapAktif && direct.Nusha.Durum == CopyStatuses.Rafta)
                {
                    seenBarcodes.Add(direct.Nusha.Barkod);
                    results.Add(new SuggestItem(
                        direct.Nusha.Barkod,
                        direct.KitapBaslik,
                        $"{text["Shelf"]} {direct.Nusha.RafNo} · {text[direct.Nusha.Durum]}"));
                }
            }
            catch (RafDefteriApiException ex) when (ex.StatusCode == 404)
            {
                // Not an exact barcode; fall through to title/prefix search
            }
        }

        // 2. Search active books by title/ISBN/author (or top catalog books on empty query) and gather available copies
        var books = await api.GetBooksAsync(q: string.IsNullOrEmpty(term) ? null : term, aktif: true, page: 1, pageSize: 8, ct: ct);
        if (books.Items.Count == 0 && !string.IsNullOrEmpty(term))
        {
            // Might be a barcode prefix like "B-00" -> scan first page of active books
            books = await api.GetBooksAsync(q: null, aktif: true, page: 1, pageSize: 20, ct: ct);
        }

        foreach (var book in books.Items)
        {
            if (results.Count >= MaxResults) break;
            if (book.RaftakiNusha <= 0) continue;

            var copies = await api.GetBookCopiesAsync(book.KitapId, ct);
            foreach (var copy in copies)
            {
                if (results.Count >= MaxResults) break;
                if (copy.Durum != CopyStatuses.Rafta || !seenBarcodes.Add(copy.Barkod)) continue;

                if (!string.IsNullOrEmpty(term) &&
                    !ContainsTr(copy.Barkod, term) &&
                    !ContainsTr(book.Baslik, term) &&
                    !ContainsTr(book.Isbn, term) &&
                    !book.Yazarlar.Any(a => ContainsTr(a.AdSoyad, term)))
                {
                    continue;
                }

                results.Add(new SuggestItem(
                    copy.Barkod,
                    book.Baslik,
                    $"{string.Join(", ", book.Yazarlar.Select(a => a.AdSoyad))} · {text["Shelf"]} {copy.RafNo} · {book.RaftakiNusha} {text["OnShelf"]}", Cover: CoverArt.Url(book.Baslik, book.Yazarlar.FirstOrDefault()?.AdSoyad ?? "")));
                break; // Offer one available copy per title. Exact scans still select the specific copy.
            }
        }

        return Ok(results);
    }

    [Authorize(Policy = "Staff")]
    [HttpGet("/staff/suggest/open-loans")]
    public async Task<IActionResult> OpenLoans(string? q, string? subject, CancellationToken ct)
    {
        var term = CleanQuery(q);
        var api = sessions.Require(User);
        var loans = await api.GetLoansAsync(status: "open", pageSize: MaxResults, ct: ct, q: term, konu: subject);
        var filtered = loans.Items.Select(l => new SuggestItem(
            l.Barkod,
            $"{l.KitapBaslik} · {l.UyeAdSoyad}",
            $"{text["Due"]}: {l.SonTeslim}",
            Url.Action("ReturnPage", "Staff", new { loanId = l.OduncId, barcode = l.Barkod, subject, q = term })));
        return Ok(filtered);
    }

    private static string? CleanQuery(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        return trimmed.Length > MaxQueryLength ? trimmed[..MaxQueryLength] : trimmed;
    }

    private static bool ContainsTr(string? source, string needle) =>
        !string.IsNullOrEmpty(source) && Tr.CompareInfo.IndexOf(source, needle, CompareOptions.IgnoreCase) >= 0;
}
