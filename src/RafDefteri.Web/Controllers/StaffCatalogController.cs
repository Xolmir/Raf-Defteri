// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RafDefteri.Contracts;

namespace RafDefteri.Web.Controllers;

[Authorize(Policy = "Staff")]
[Route("staff")]
public sealed class StaffCatalogController(LibrarySessions sessions, UiText text) : WorkController(sessions)
{
    [HttpGet("books")]
    public async Task<IActionResult> Books(string? q, int page = 1, bool? active = null, CancellationToken ct = default)
    {
        var data = await Api.GetBooksAsync(q, aktif: active, page: page, pageSize: 12, ct: ct);
        var reports = await Reports(data.Items, ct);
        return View(new BookDirectory(reports, data.TotalCount, q, active,
            new(data.Page, data.TotalPages, p => Url.Action(nameof(Books), new { q, active, page = p })!)));
    }

    [HttpGet("books/{id:long}")]
    public async Task<IActionResult> Book(long id, CancellationToken ct)
    {
        var b = await Api.GetBookAsync(id, ct);
        var copies = await Api.GetBookCopiesAsync(id, ct);
        var book = new BookSummaryDto(b.KitapId, b.Baslik, b.Isbn, b.Baski, b.YayinYili, b.BaskiYili, b.Konu, b.Aktif,
            b.Yazarlar, b.ToplamNusha, b.RaftakiNusha);
        return View(new BookRecord((await Reports([book], ct)).Single(), copies, b.Ozet));
    }

    // Only the staff endpoints request borrower data. Match by ID even for identical titles.
    private async Task<BookReport[]> Reports(IReadOnlyList<BookSummaryDto> books, CancellationToken ct)
    {
        var loans = new List<LoanListItemDto>();
        var candidates = books.Where(b => b.ToplamNusha > b.RaftakiNusha).ToArray();
        if (candidates.Length != 0)
        {
            var first = await Api.GetLoansAsync("open", pageSize: 100, ct: ct);
            if (first.TotalPages <= 1)
                loans.AddRange(first.Items);
            else
            {
                // For a large collection query just the titles on this page.
                foreach (var title in candidates.Select(b => b.Baslik).Distinct())
                {
                    for (var page = 1; ; page++)
                    {
                        var result = await Api.GetLoansAsync("open", q: title, page: page, pageSize: 100, ct: ct);
                        loans.AddRange(result.Items.Where(l => l.KitapBaslik == title));
                        if (page >= result.TotalPages) break;
                    }
                }
            }
        }
        var grouped = loans.DistinctBy(l => l.OduncId).OrderBy(l => l.SonTeslim).ToLookup(l => l.KitapId);
        return books.Select(b => new BookReport(b, grouped[b.KitapId].ToArray())).ToArray();
    }

    [HttpGet("books/{id:long}/shelf-status")]
    public async Task<IActionResult> ShelfStatus(long id, CancellationToken ct)
    {
        var book = await Api.GetBookAsync(id, ct);
        var title = book.Aktif ? "RemoveFromShelf" : "RestoreToShelf";
        return EditWithContext(title, $"/staff/books/{id}/shelf-status", $"/staff/books/{id}",
            new(["Book", "ISBN", "Copies", "OnShelf"], [Line(book.Baslik, book.Isbn, book.ToplamNusha, book.RaftakiNusha)]),
            [Hidden("active", book.Aktif ? "false" : "true")], book.Aktif ? "RemoveFromShelfNote" : null, title);
    }

    [HttpPost("books/{id:long}/shelf-status")]
    public async Task<IActionResult> ShelfStatusConfirm(long id, bool? active, CancellationToken ct)
    {
        if (!active.HasValue || !ModelState.IsValid) return RedirectToAction(nameof(ShelfStatus), new { id });
        await Api.SetBookAvailabilityAsync(id, new(active.Value), ct);
        return Saved($"/staff/books/{id}");
    }

    [HttpGet("books/new")]
    [HttpGet("books/{id:long}/edit")]
    public async Task<IActionResult> BookEditor(long? id, CancellationToken ct)
    {
        var book = id is long existing ? await Api.GetBookAsync(existing, ct) : null;
        var authors = new List<AuthorDto>();
        for (var page = 1; ; page++)
        {
            var result = await Api.GetAuthorsAsync(page: page, pageSize: 100, ct: ct);
            authors.AddRange(result.Items);
            if (page >= result.TotalPages)
                break;
        }

        ViewData["AuthorChoices"] = authors;
        ViewData["SelectedAuthors"] = book?.Yazarlar.Select(a => a.YazarId).ToHashSet() ?? [];
        return View(new Editor(id is null ? "NewBook" : "EditBook", id is null ? "/staff/books/new" : $"/staff/books/{id}/edit",
            id is null ? "/staff/books" : $"/staff/books/{id}", [
                Text("Baslik", book?.Baslik), Text("Isbn", book?.Isbn, false), Text("Baski", book?.Baski, false),
                Number("YayinYili", book?.YayinYili, false), Number("BaskiYili", book?.BaskiYili, false), Text("Konu", book?.Konu, false), Toggle("Aktif", book?.Aktif ?? true)
            ]));
    }

    [HttpPost("books/new")]
    public async Task<IActionResult> NewBook(CreateBookRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        var book = await Api.CreateBookAsync(request, ct);
        return Saved($"/staff/books/{book.KitapId}");
    }

    [HttpPost("books/{id:long}/edit")]
    public async Task<IActionResult> EditBook(long id, UpdateBookRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.UpdateBookAsync(id, request, ct);
        return Saved($"/staff/books/{id}");
    }

    [HttpGet("books/{id:long}/copies/new")]
    public IActionResult NewCopy(long id) => Editor("NewCopy", $"/staff/books/{id}/copies/new", $"/staff/books/{id}",
        Text("RafNo"), Condition(PhysicalStates.Kullanilabilir),
        new Field("Barkod", "Barkod", Required: false,
            Placeholder: text.English ? "Leave blank to generate a barcode" : "Boş bırakırsanız barkod otomatik oluşur"));

    [HttpPost("books/{id:long}/copies/new")]
    public async Task<IActionResult> NewCopy(long id, NewCopyForm request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.CreateCopyAsync(id, new(RecordCodes.Resolve(request.Barkod, "B"), request.RafNo, request.FizikselDurum), ct);
        return Saved($"/staff/books/{id}");
    }

    [HttpGet("books/{id:long}/copies/{copyId:long}")]
    public async Task<IActionResult> Copy(long id, long copyId, CancellationToken ct)
    {
        var copy = (await Api.GetBookCopiesAsync(id, ct)).FirstOrDefault(c => c.NushaId == copyId);
        if (copy is null) return NotFound();
        var book = await Api.GetBookAsync(id, ct);
        return EditWithContext("EditCopy", $"/staff/books/{id}/copies/{copyId}", $"/staff/books/{id}",
            new(["Book", "Barcode", "Status", "Due"], [Line(book.Baslik, copy.Barkod, copy.Durum, copy.SonTeslim)]),
            [Text("RafNo", copy.RafNo), Condition(copy.FizikselDurum)]);
    }

    [HttpPost("books/{id:long}/copies/{copyId:long}")]
    public async Task<IActionResult> Copy(long id, long copyId, UpdateCopyRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        if (!(await Api.GetBookCopiesAsync(id, ct)).Any(c => c.NushaId == copyId)) return NotFound();
        await Api.UpdateCopyAsync(copyId, request, ct);
        return Saved($"/staff/books/{id}");
    }

    [HttpGet("authors")]
    public async Task<IActionResult> Authors(string? q, int page = 1, CancellationToken ct = default)
    {
        var data = await Api.GetAuthorsAsync(q, page: page, pageSize: 8, ct: ct);
        var previews = new List<(AuthorDto Author, IReadOnlyList<BookSummaryDto> Books)>();
        foreach (var author in data.Items)
        {
            var books = await Api.GetBooksAsync(authorId: author.YazarId, pageSize: 3, ct: ct);
            previews.Add((author, books.Items));
        }
        var unique = previews.SelectMany(g => g.Books).DistinctBy(b => b.KitapId).ToArray();
        var reports = (await Reports(unique, ct)).ToDictionary(r => r.Book.KitapId);
        var groups = previews.Select(g => new AuthorGroup(g.Author, g.Books.Select(b => reports[b.KitapId]).ToArray())).ToArray();
        return View(new AuthorDirectory(groups, data.TotalCount, q,
            new(data.Page, data.TotalPages, p => Url.Action(nameof(Authors), new { q, page = p })!)));
    }

    [HttpGet("authors/new")]
    public IActionResult NewAuthor() => Editor("NewAuthor", "/staff/authors/new", "/staff/authors", Text("AdSoyad"));

    [HttpPost("authors/new")]
    public async Task<IActionResult> NewAuthor(CreateAuthorRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.CreateAuthorAsync(request, ct);
        return Saved("/staff/authors");
    }

    [HttpGet("authors/{id:long}")]
    public async Task<IActionResult> Author(long id, int page = 1, CancellationToken ct = default)
    {
        var author = await Api.GetAuthorAsync(id, ct);
        var books = await Api.GetBooksAsync(authorId: id, page: page, pageSize: 12, ct: ct);
        var group = new AuthorGroup(new AuthorDto(id, author.AdSoyad, author.Aktif, books.TotalCount), await Reports(books.Items, ct));
        return View(new AuthorRecord(group, new(books.Page, books.TotalPages,
            p => Url.Action(nameof(Author), new { id, page = p })!)));
    }

    [HttpPost("authors/{id:long}")]
    public async Task<IActionResult> Author(long id, UpdateAuthorRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.UpdateAuthorAsync(id, request, ct);
        return Saved($"/staff/authors/{id}");
    }

    private static Field Condition(string value) => Select("FizikselDurum", value,
        PhysicalStates.Kullanilabilir, PhysicalStates.Hasarli, PhysicalStates.Kayip, PhysicalStates.Pasif);
}
