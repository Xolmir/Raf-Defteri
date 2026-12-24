// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Mvc;

namespace RafDefteri.Web.Controllers;

public sealed class CatalogController(LibraryApi library) : Controller
{
    [HttpGet("/")]
    public async Task<IActionResult> Home(CancellationToken ct)
    {
        using var client = library.Open();
        return View(new BooksPage(await client.GetBooksAsync(aktif: true, pageSize: 50, ct: ct), null, null));
    }

    [HttpGet("/saved")]
    public IActionResult Saved() => View();

    [HttpGet("/books")]
    public async Task<IActionResult> Books(string? q, string? subject, int page = 1, CancellationToken ct = default)
    {
        using var client = library.Open();
        return View(new BooksPage(await client.GetBooksAsync(q, konu: subject, aktif: true, page: page, pageSize: 15, ct: ct), q, subject));
    }

    [HttpGet("/books/{id:long}")]
    public async Task<IActionResult> Book(long id, CancellationToken ct)
    {
        using var client = library.Open();
        var book = await client.GetBookAsync(id, ct);
        if (!book.Aktif)
            return NotFound();
        var copies = await client.GetBookCopiesAsync(id, ct);
        var candidates = await client.GetBooksAsync(aktif: true, pageSize: 60, ct: ct);
        var related = BookNotes.Related(book, candidates.Items);
        if (candidates.TotalPages > 1 && related.Count < 5)
        {
            var matching = await client.GetBooksAsync(konu: book.Konu, authorId: book.Konu == null
                ? book.Yazarlar.FirstOrDefault()?.YazarId : null, aktif: true, pageSize: 12, ct: ct);
            related = BookNotes.Related(book, candidates.Items.Concat(matching.Items).DistinctBy(b => b.KitapId));
        }
        return View(new VolumePage(book, copies, related));
    }

    [HttpGet("/authors")]
    public async Task<IActionResult> Authors(string? q, int page = 1, CancellationToken ct = default)
    {
        using var client = library.Open();
        var result = await client.GetAuthorsAsync(q, aktif: true, page: page, ct: ct);
        return View("~/Views/Shared/Screen.cshtml", new Screen("Authors",
            [new(["FullName", "Books"], result.Items.Select(a => Table.With(new("Details", "/authors/" + a.YazarId), a.AdSoyad, a.KitapSayisi)))],
            [], "/authors", q, new(result.Page, result.TotalPages, p => Url.Action(nameof(Authors), new { q, page = p })!),
            SearchSuggest: "/suggest/authors"));
    }

    [HttpGet("/authors/{id:long}")]
    public async Task<IActionResult> Author(long id, CancellationToken ct)
    {
        using var client = library.Open();
        var author = await client.GetAuthorAsync(id, ct);
        if (!author.Aktif)
            return NotFound();
        return View("~/Views/Shared/Screen.cshtml", new Screen(author.AdSoyad,
            [new(["Title", "BaskiYili", "YayinYili", "Subject"], author.Kitaplar.Where(b => b.Aktif).Select(b => Table.With(new("Details", "/books/" + b.KitapId), b.Baslik, b.BaskiYili, b.YayinYili, b.Konu)), Heading: "Books")],
            [new("Authors", "/authors")]));
    }
}
