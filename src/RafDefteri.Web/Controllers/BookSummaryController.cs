// SPDX-License-Identifier: MIT
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RafDefteri.Web.Summaries;

namespace RafDefteri.Web.Controllers;

[Authorize(Policy = "Staff")]
[Route("staff/books/{id:long}/summary")]
public sealed class BookSummaryController(LibrarySessions sessions, BookResearch research, BookDrafts drafts)
    : WorkController(sessions)
{
    [HttpGet]
    public async Task<IActionResult> Index(long id, CancellationToken ct)
    {
        ViewData["SearXNG"] = research.HasSearch;
        return View(await Api.GetBookAsync(id, ct));
    }

    [HttpPost("draft")]
    [EnableRateLimiting("suggest")]
    public async Task<IActionResult> Draft(long id, string? model, CancellationToken ct)
    {
        var book = await Api.GetBookAsync(id, ct);
        var sources = await research.Find(book, ct);
        var draft = await drafts.Generate(book, sources, ct, model == "gpt-oss-120b");
        return Json(new { sources, draft });
    }

    [HttpPost]
    public async Task<IActionResult> Save(long id, string? summary, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(summary) || summary.Length > 2500) return Invalid();
        await Api.SetBookSummaryAsync(id, new(summary.Trim()), ct);
        return Saved($"/staff/books/{id}");
    }

    [HttpPost("remove")]
    public async Task<IActionResult> Remove(long id, bool confirm, CancellationToken ct)
    {
        if (!confirm) return Invalid();
        await Api.SetBookSummaryAsync(id, new(null), ct);
        return Saved($"/staff/books/{id}");
    }
}
