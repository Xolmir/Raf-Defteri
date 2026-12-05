// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RafDefteri.Contracts;

namespace RafDefteri.Web.Controllers;

[Authorize(Policy = "Staff")]
[Route("staff")]
public sealed class StaffController(LibrarySessions sessions) : WorkController(sessions)
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var d = await Api.GetDashboardSummaryAsync(ct);
        return Screen(new("Dashboard", [
            new(["Books", "ActiveBooks", "Copies", "OnShelf", "Lost"], [Line(d.TotalBooks, d.ActiveBooks, d.TotalCopies, d.AvailableCopies, d.LostCopies)]),
            new(["OpenLoans", "Overdue", "ActiveMembers", "BannedMembers", "Balance", "ActiveWarnings"],
                [Line(d.ActiveLoans, d.OverdueLoans, d.ActiveMembers, d.BannedMembers, Display.Money(d.UnpaidDebtTotalKurus), d.ActiveWarnings)])
        ], [new("Lend", "/staff/lend"), new("Return", "/staff/return")]));
    }

    [HttpGet("circulation")]
    public IActionResult Circulation(string? barcode, string? cardNumber) =>
        RedirectToAction(nameof(LendPage), new { barcode, cardNumber });

    [HttpGet("lend")]
    public async Task<IActionResult> LendPage(string? barcode, string? cardNumber, CancellationToken ct)
    {
        CopyLookupDto? copy = string.IsNullOrWhiteSpace(barcode) ? null : await TryLookupCopyAsync(barcode, ct);
        MemberDetailDto? member = string.IsNullOrWhiteSpace(cardNumber) ? null : await TryLookupMemberAsync(cardNumber, ct);
        return View("Lend", new CirculationPage(barcode, cardNumber, copy, member, NewKey(), NewKey()));
    }

    [HttpGet("return")]
    public async Task<IActionResult> ReturnPage(string? barcode, CancellationToken ct)
    {
        CopyLookupDto? copy = string.IsNullOrWhiteSpace(barcode) ? null : await TryLookupCopyAsync(barcode, ct);
        return View("Return", new CirculationPage(barcode, null, copy, null, NewKey(), NewKey()));
    }

    [HttpPost("circulation/loan")]
    public async Task<IActionResult> Lend(CreateLoanRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid || !Guid.TryParse(request.RequestId, out _)) return Invalid();
        var result = (await Api.CreateLoanAsync(request, ct)).Data;
        return Result("LoanRecorded", "/staff/lend", ["Book", "CardNumber", "Barcode", "Due"],
            result.KitapBaslik, result.KartNo, result.Barkod, result.SonTeslim);
    }

    [HttpPost("circulation/return")]
    public async Task<IActionResult> Return(string barcode, string idempotencyKey, string? fizikselDurum,
        string? warningType, string? warningText, bool ban, CancellationToken ct)
    {
        if (!ModelState.IsValid || !Guid.TryParse(idempotencyKey, out _) || (warningType is null) != (warningText is null)) return Invalid();
        var warning = warningType is not null ? new ReturnWarningInput(warningType, warningText!) : null;
        var result = (await Api.ReturnByBarcodeAsync(new(barcode, fizikselDurum, warning, ban), idempotencyKey, ct)).Data;
        return Result("ReturnRecorded", "/staff/return", ["Barcode", "Condition", "LateDays", "Amount", "WarningId", "MemberStatus"],
            result.Barkod, result.YeniFizikselDurum, result.GecikmeGun, Display.Money(result.CezaKurus), result.OlusturulanIhtarId, result.UyeDurumu);
    }

    private async Task<CopyLookupDto?> TryLookupCopyAsync(string barcode, CancellationToken ct)
    {
        try { return await Api.LookupCopyByBarcodeAsync(barcode, ct); }
        catch (RafDefteri.ClientSdk.RafDefteriApiException ex) when (ex.StatusCode == 404) { return null; }
    }

    private async Task<MemberDetailDto?> TryLookupMemberAsync(string cardNumber, CancellationToken ct)
    {
        try { return await Api.GetMemberByCardAsync(cardNumber, ct); }
        catch (RafDefteri.ClientSdk.RafDefteriApiException ex) when (ex.StatusCode == 404) { return null; }
    }

    [HttpGet("loans")]
    public async Task<IActionResult> Loans(string? status, string? q, int page = 1, CancellationToken ct = default)
    {
        var data = await Api.GetLoansAsync(status, cardNumber: q, page: page, ct: ct);
        return Screen(new("Loans", [new(["Book", "Member", "CardNumber", "Barcode", "Borrowed", "Due", "Returned", "LateDays", "Amount"],
            data.Items.Select(l => Line(l.KitapBaslik, l.UyeAdSoyad, l.KartNo, l.Barkod, l.VerilisTarihi, l.SonTeslim,
                Display.IsoDate(l.IadeZamani), l.GecikmeGun, Display.Money(l.TahminiVeyaKesinCezaKurus))))],
            [new("All", "/staff/loans"), new("Open", "/staff/loans?status=open"), new("Overdue", "/staff/loans?status=overdue"),
                new("Completed", "/staff/loans?status=returned"), new("FindLost", "/staff/loans/lost")],
            "/staff/loans", q, new(data.Page, data.TotalPages, p => Url.Action(nameof(Loans), new { status, q, page = p })!),
            SearchSuggest: "/staff/suggest/members?onlyActive=false"));
    }

    [HttpGet("loans/lost")]
    public IActionResult MarkLost() => Editor("FindLost", "/staff/loans/lost", "/staff/loans");

    [HttpPost("loans/lost")]
    public async Task<IActionResult> MarkLost(CancellationToken ct)
    {
        var data = await Api.MarkOverdueLostAsync(ct);
        return Result("FindLost", "/staff/loans", ["Count", "Barcode"], data.MarkedCount, string.Join(", ", data.MarkedBarcodes));
    }

    [HttpGet("debts")]
    public async Task<IActionResult> Debts(string? q, bool onlyUnpaid = true, int page = 1, CancellationToken ct = default)
    {
        var data = await Api.GetDebtsAsync(cardNumber: q, onlyUnpaid: onlyUnpaid, page: page, ct: ct);
        return Screen(new("Debts", [
            new(["Member", "CardNumber", "Book", "Amount", "Paid", "Balance"], data.Items.Select(d =>
                d.KalanKurus > 0 ? With(Link("RecordPayment", "/staff/debts/pay/", d.BorcId),
                    d.UyeAdSoyad, d.KartNo, d.KitapBaslik, Display.Money(d.TutarKurus), Display.Money(d.OdenenKurus), Display.Money(d.KalanKurus))
                    : Line(d.UyeAdSoyad, d.KartNo, d.KitapBaslik, Display.Money(d.TutarKurus), Display.Money(d.OdenenKurus), Display.Money(d.KalanKurus))),
                Heading: "DebtRecords", EmptyMessage: "NoDebts"),
            new(["Member", "Receipt", "Amount", "Date"], data.Items.SelectMany(d =>
                d.Odemeler.Select(p => Line(d.UyeAdSoyad, p.BelgeNo, Display.Money(p.TutarKurus), Display.Date(p.KayitZamani)))),
                Heading: "PaymentHistory", EmptyMessage: "NoPayments")
        ], [new("Outstanding", "/staff/debts"), new("All", "/staff/debts?onlyUnpaid=false")], "/staff/debts", q,
           new(data.Page, data.TotalPages, p => Url.Action(nameof(Debts), new { q, onlyUnpaid, page = p })!),
           SearchSuggest: "/staff/suggest/members?onlyActive=false"));
    }

    [HttpGet("debts/pay/{id:long}")]
    public IActionResult Pay(long id) => Editor("RecordPayment", $"/staff/debts/pay/{id}", "/staff/debts", Text("BelgeNo"), Number("TutarKurus"));

    [HttpPost("debts/pay/{id:long}")]
    public async Task<IActionResult> Pay(long id, CreateDebtPaymentRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        var result = (await Api.CreateDebtPaymentAsync(id, request, ct)).Data;
        return Result("PaymentRecorded", "/staff/debts", ["Receipt", "Amount", "Balance"], result.BelgeNo, Display.Money(result.TutarKurus), Display.Money(result.KalanKurus));
    }

    [HttpGet("warnings")]
    public async Task<IActionResult> Warnings(bool onlyActive = true, int page = 1, CancellationToken ct = default)
    {
        var data = await Api.GetWarningsAsync(onlyActive: onlyActive, page: page, ct: ct);
        return Screen(new("Warnings", [new(["Member", "CardNumber", "Type", "Description", "Date", "Active"], data.Items.Select(w =>
            w.Aktif ? With(Link("Deactivate", "/staff/warnings/deactivate/", w.IhtarId), w.UyeAdSoyad, w.KartNo, w.Tur, w.Aciklama, Display.Date(w.Zaman), w.Aktif)
                : Line(w.UyeAdSoyad, w.KartNo, w.Tur, w.Aciklama, Display.Date(w.Zaman), w.Aktif)))],
            [new("NewWarning", "/staff/warnings/new"), new("Active", "/staff/warnings"), new("All", "/staff/warnings?onlyActive=false")],
            Pages: new(data.Page, data.TotalPages, p => Url.Action(nameof(Warnings), new { onlyActive, page = p })!)));
    }

    [HttpGet("warnings/new")]
    public IActionResult Warning(long? memberId) => Editor("NewWarning", "/staff/warnings/new", "/staff/warnings",
        new Field("UyeId", "UyeId", memberId, Type: "text", Required: true,
            Suggest: "/staff/suggest/members?onlyActive=false&valueMode=id", Placeholder: "MemberSearchHint"),
        Number("OduncId", required: false), Select("Tur", WarningTypes.Diger,
            WarningTypes.Diger, WarningTypes.Hasar, WarningTypes.Gecikme, WarningTypes.Kayip), Text("Aciklama"), Toggle("UyeyiYasakla"));

    [HttpPost("warnings/new")]
    public async Task<IActionResult> Warning(CreateWarningRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.CreateWarningAsync(request, ct);
        return Saved("/staff/warnings");
    }

    [HttpGet("warnings/deactivate/{id:long}")]
    public IActionResult Deactivate(long id) =>
        Editor("Deactivate", $"/staff/warnings/deactivate/{id}", "/staff/warnings", Text("Aciklama", required: false));

    [HttpPost("warnings/deactivate/{id:long}")]
    public async Task<IActionResult> Deactivate(long id, DeactivateWarningRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.DeactivateWarningAsync(id, request, ct);
        return Saved("/staff/warnings");
    }

    private static string NewKey() => Guid.NewGuid().ToString();
}

public sealed record CirculationPage(string? Barcode, string? CardNumber, CopyLookupDto? Copy,
    MemberDetailDto? Member, string LoanKey, string ReturnKey);
