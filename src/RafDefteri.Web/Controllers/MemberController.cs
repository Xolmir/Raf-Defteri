// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RafDefteri.Contracts;

namespace RafDefteri.Web.Controllers;

[Authorize(Policy = "Member")]
[Route("member")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class MemberController(LibrarySessions sessions, UiText text) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var api = sessions.Require(User);
        var profile = await api.GetMyProfileAsync(ct);
        var loans = profile.AktifOduncSayisi == 0 ? [] : (await api.GetMyLoansAsync("open", pageSize: 5, ct: ct)).Items;
        return View(new MemberOverview(profile, loans));
    }

    [HttpGet("loans")]
    public async Task<IActionResult> Loans(string? status, int page = 1, CancellationToken ct = default)
    {
        var result = await sessions.Require(User).GetMyLoansAsync(status, page, ct: ct);
        return Screen(new("MyLoans", [new(["Book", "Barcode", "Borrowed", "Due", "Returned", "LateDays"],
            result.Items.Select(l => Table.Line(l.KitapBaslik, l.Barkod, l.VerilisTarihi, l.SonTeslim, Display.IsoDate(l.IadeZamani), l.GecikmeGun)), Heading: "MyLoans")],
            [new("All", "/member/loans", string.IsNullOrEmpty(status)), new("Open", "/member/loans?status=open", status == "open"), new("Completed", "/member/loans?status=returned", status == "returned")],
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
    public async Task<IActionResult> Warnings(string? q, string? tur, CancellationToken ct, bool onlyActive = false, string sort = "active")
    {
        var data = await sessions.Require(User).GetMyWarningsAsync(onlyActive, ct);
        var matches = data.Where(w => (string.IsNullOrEmpty(tur) || w.Tur == tur)
            && (string.IsNullOrWhiteSpace(q) || w.Aciklama.Contains(q.Trim(), StringComparison.CurrentCultureIgnoreCase)));
        var ordered = sort switch
        {
            "oldest" => matches.OrderBy(w => w.Zaman).ThenBy(w => w.IhtarId),
            "active" => matches.OrderByDescending(w => w.Aktif).ThenByDescending(w => w.Zaman).ThenByDescending(w => w.IhtarId),
            _ => matches.OrderByDescending(w => w.Zaman).ThenByDescending(w => w.IhtarId)
        };
        var items = ordered.ToList();
        return View(new WarningList(items, items.Count, q, tur, sort, onlyActive, false));
    }

    [HttpGet("notifications")]
    public async Task<IActionResult> Notifications(CancellationToken ct)
    {
        var api = sessions.Require(User);
        var notifications = await api.GetMyNotificationsAsync(ct);
        var latestBan = notifications.FirstOrDefault(n => n.Tur == "yasak");
        var suspended = latestBan != null && (await api.GetMyProfileAsync(ct)).Durum == MemberStatuses.Yasakli;
        bool Current(MemberNotificationDto n) => suspended && n == latestBan;
        return Json(notifications.Select(notification => new
        {
            Id = $"{notification.Tur}-{notification.Id}-{notification.Zaman}",
            Title = notification.Tur != "yasak" ? text["NoticeWarningReceived"]
                : Current(notification) ? text["NoticeBorrowingSuspended"]
                : text.English ? "Past borrowing suspension" : "Geçmiş ödünç yasağı",
            Detail = notification.Tur == "yasak" ? text[notification.Aciklama] : notification.Aciklama,
            Date = Display.Date(notification.Zaman),
            IsSuspension = Current(notification)
        }));
    }

    private IActionResult Screen(Screen screen) => View("~/Views/Shared/Screen.cshtml", screen);
}



public sealed record MemberOverview(MyProfileDto Profile, IReadOnlyList<MemberLoanDto> Loans);
