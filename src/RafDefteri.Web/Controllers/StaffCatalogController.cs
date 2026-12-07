// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RafDefteri.Contracts;

namespace RafDefteri.Web.Controllers;

[Authorize(Policy = "Staff")]
[Route("staff")]
public sealed class StaffCatalogController(LibrarySessions sessions) : WorkController(sessions)
{
    [HttpGet("books")]
    public async Task<IActionResult> Books(string? q, int page = 1, bool? active = null, CancellationToken ct = default)
    {
        var data = await Api.GetBooksAsync(q, aktif: active, page: page, ct: ct);
        return Screen(new("Books", [new(["Title", "ISBN", "Active", "Copies", "OnShelf"],
            data.Items.Select(b => With(Link("Manage", "/staff/books/", b.KitapId), b.Baslik, b.Isbn, b.Aktif, b.ToplamNusha, b.RaftakiNusha)))],
            [new("NewBook", "/staff/books/new"),
             new("All", Url.Action(nameof(Books), new { q })!, active is null),
             new("Active", Url.Action(nameof(Books), new { q, active = true })!, active == true),
             new("Inactive", Url.Action(nameof(Books), new { q, active = false })!, active == false)],
             "/staff/books", q, new(data.Page, data.TotalPages, p => Url.Action(nameof(Books), new { q, active, page = p })!),
             SearchSuggest: active.HasValue ? null : "/staff/suggest/books",
             SearchFields: active.HasValue ? new Dictionary<string, string?> { ["active"] = active.Value ? "true" : "false" } : null));
    }

    [HttpGet("books/{id:long}")]
    public async Task<IActionResult> Book(long id, CancellationToken ct)
    {
        var book = await Api.GetBookAsync(id, ct);
        var copies = await Api.GetBookCopiesAsync(id, ct);
        return Screen(new(book.Baslik, [
            new(["ISBN", "Edition", "BaskiYili", "YayinYili", "Subject", "Authors", "Active"], [Line(book.Isbn, book.Baski, book.BaskiYili, book.YayinYili, book.Konu, string.Join(", ", book.Yazarlar.Select(a => a.AdSoyad)), book.Aktif)]),
            new(["Barcode", "Shelf", "Status", "Condition", "Due"], copies.Select(c =>
            {
                var links = new List<UiLink>();
                if (book.Aktif && c.Durum == CopyStatuses.Rafta)
                    links.Add(new("Lend", $"/staff/lend?barcode={Uri.EscapeDataString(c.Barkod)}"));
                else if (c.SonTeslim is not null)
                    links.Add(new("Return", $"/staff/return?barcode={Uri.EscapeDataString(c.Barkod)}"));
                links.Add(new("Edit", $"/staff/books/{id}/copies/{c.NushaId}"));
                return new Row([c.Barkod, c.RafNo, c.Durum, c.FizikselDurum, c.SonTeslim], links);
            }))
        ], [
            new("EditBook", $"/staff/books/{id}/edit"),
            new("NewCopy", $"/staff/books/{id}/copies/new"),
            new(book.Aktif ? "RemoveFromShelf" : "RestoreToShelf", $"/staff/books/{id}/shelf-status")
        ]));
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
        Text("Barkod"), Text("RafNo"), Condition(PhysicalStates.Kullanilabilir));

    [HttpPost("books/{id:long}/copies/new")]
    public async Task<IActionResult> NewCopy(long id, CreateCopyRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.CreateCopyAsync(id, request, ct);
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
        var data = await Api.GetAuthorsAsync(q, page: page, ct: ct);
        return Screen(new("Authors", [new(["FullName", "Active", "Books"],
            data.Items.Select(a => With(Link("Edit", "/staff/authors/", a.YazarId), a.AdSoyad, a.Aktif, a.KitapSayisi)))],
            [new("NewAuthor", "/staff/authors/new")], "/staff/authors", q, new(data.Page, data.TotalPages, p => Url.Action(nameof(Authors), new { q, page = p })!),
            SearchSuggest: "/staff/suggest/authors"));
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
    public async Task<IActionResult> Author(long id, CancellationToken ct)
    {
        var author = await Api.GetAuthorAsync(id, ct);
        return EditWithContext("EditAuthor", $"/staff/authors/{id}", "/staff/authors",
            new(["FullName", "Books"], [Line(author.AdSoyad, author.Kitaplar.Count)]),
            [Text("AdSoyad", author.AdSoyad), Toggle("Aktif", author.Aktif)]);
    }

    [HttpPost("authors/{id:long}")]
    public async Task<IActionResult> Author(long id, UpdateAuthorRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.UpdateAuthorAsync(id, request, ct);
        return Saved("/staff/authors");
    }

    private static Field Condition(string value) => Select("FizikselDurum", value,
        PhysicalStates.Kullanilabilir, PhysicalStates.Hasarli, PhysicalStates.Kayip, PhysicalStates.Pasif);
}
