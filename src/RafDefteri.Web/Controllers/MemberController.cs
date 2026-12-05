// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RafDefteri.Web.Controllers;

[Authorize(Policy = "Member")]
[Route("member")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MemberController(LibrarySessions sessions) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(new MemberPage(await sessions.Require(User).GetMyProfileAsync(ct)));

    [HttpGet("loans")]
    public async Task<IActionResult> Loans(string? status, int page = 1, CancellationToken ct = default)
    {
        var result = await sessions.Require(User).GetMyLoansAsync(status, page, ct: ct);
        return Screen(new("MyLoans", [new(["Book", "Barcode", "Borrowed", "Due", "Returned", "LateDays"],
            result.Items.Select(l => Table.Line(l.KitapBaslik, l.Barkod, l.VerilisTarihi, l.SonTeslim, Display.IsoDate(l.IadeZamani), l.GecikmeGun)))],
            [new("All", "/member/loans"), new("Open", "/member/loans?status=open"), new("Completed", "/member/loans?status=returned")],
            Pages: new(result.Page, result.TotalPages, p => Url.Action(nameof(Loans), new { status, page = p })!)));
    }

    [HttpGet("debts")]
    public async Task<IActionResult> Debts(CancellationToken ct)
    {
        var data = await sessions.Require(User).GetMyDebtsAsync(ct: ct);
        return Screen(new("MyDebts", [
            new(["Balance", "EstimatedFee"], [Table.Line(Display.Money(data.ToplamKesinKalanKurus), Display.Money(data.AcikGecikmeTahminiKurus))]),
            new(["Book", "Amount", "Paid", "Balance"], data.Borclar.Select(d =>
                Table.Line(d.KitapBaslik, Display.Money(d.TutarKurus), Display.Money(d.OdenenKurus), Display.Money(d.KalanKurus))),
                Heading: "DebtRecords", EmptyMessage: "NoDebts"),
            new(["Book", "Receipt", "Amount", "Date"], data.Borclar.SelectMany(d => d.Odemeler.Select(p =>
                Table.Line(d.KitapBaslik, p.BelgeNo, Display.Money(p.TutarKurus), Display.Date(p.KayitZamani)))),
                Heading: "PaymentHistory", EmptyMessage: "NoPayments")
        ], []));
    }

    [HttpGet("warnings")]
    public async Task<IActionResult> Warnings(CancellationToken ct)
    {
        var data = await sessions.Require(User).GetMyWarningsAsync(onlyActive: false, ct);
        return Screen(new("MyWarnings", [new(["Type", "Description", "Date", "Active"],
            data.Select(w => Table.Line(w.Tur, w.Aciklama, Display.Date(w.Zaman), w.Aktif)))], []));
    }

    private IActionResult Screen(Screen screen) => View("~/Views/Shared/Screen.cshtml", screen);
}


