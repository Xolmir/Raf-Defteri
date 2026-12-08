// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RafDefteri.Contracts;
using RafDefteri.ClientSdk;

namespace RafDefteri.Web.Controllers;

[Authorize(Policy = "Staff")]
[Route("staff")]
public sealed class StaffController(LibrarySessions sessions) : WorkController(sessions)
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var d = await Api.GetDashboardSummaryAsync(ct);
        return View("Dashboard", new DeskMetric[]
        {
            new("OpenLoans", d.ActiveLoans, "/staff/loans?status=open"),
            new("Overdue", d.OverdueLoans, "/staff/loans?status=overdue"),
            new("Lost", d.LostCopies, "/staff/loans?status=lost"),
            new("BannedMembers", d.BannedMembers, "/staff/members?status=yasakli"),
            new("Balance", Display.Money(d.UnpaidDebtTotalKurus), "/staff/debts"),
            new("ActiveWarnings", d.ActiveWarnings, "/staff/warnings"),
            new("Books", d.TotalBooks, "/staff/books"),
            new("ActiveBooks", d.ActiveBooks, "/staff/books?active=true"),
            new("Copies", d.TotalCopies, "/staff/books"),
            new("OnShelf", d.AvailableCopies, "/staff/books")
        });
    }

    [HttpGet("circulation")]
    public IActionResult Circulation(string? barcode, string? cardNumber) =>
        RedirectToAction(nameof(LendPage), new { barcode, cardNumber });

    [HttpGet("lend")]
    public async Task<IActionResult> LendPage(string? barcode, string? cardNumber, CancellationToken ct)
    {
        CopyLookupDto? copy = string.IsNullOrWhiteSpace(barcode) ? null : await TryLookupCopyAsync(barcode, ct);
        MemberDetailDto? member = string.IsNullOrWhiteSpace(cardNumber) ? null : await TryLookupMemberAsync(cardNumber, ct);
        return View("Lend", new CirculationPage(barcode, cardNumber, copy, member, NewKey()));
    }

    [HttpGet("return")]
    public async Task<IActionResult> ReturnPage(string? barcode, CancellationToken ct)
    {
        barcode = barcode?.Trim();
        var copy = string.IsNullOrEmpty(barcode) ? null : await TryLookupCopyAsync(barcode, ct);
        var error = string.IsNullOrEmpty(barcode) || copy?.AcikOdunc is not null ? null : "ReturnLoanNotFound";
        return View("Return", new ReturnPageModel(barcode, copy, new ReturnForm { IdempotencyKey = NewKey() }, error));
    }

    [HttpPost("circulation/loan")]
    public async Task<IActionResult> Lend(CreateLoanRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid || !Guid.TryParse(request.RequestId, out _)) return Invalid();
        LoanCreatedDto result;
        try { result = (await Api.CreateLoanAsync(request, ct)).Data; }
        catch (RafDefteriApiException ex) when (ex.StatusCode is 400 or 404 or 409)
        {
            Response.StatusCode = ex.StatusCode;
            return View("Lend", new CirculationPage(request.Barcode, request.CardNumber, null, null,
                request.RequestId, ex.Problem?.Detail ?? ex.Message));
        }

        var loan = await Api.GetLoanAsync(result.OduncId, ct);
        return Receipt("LoanRecorded", "/staff/lend",
            ["Book", "Barcode", "Borrower", "CardNumber", "LoanGivenBy", "Borrowed", "Due", "DailyFee"],
            Line(loan.KitapBaslik, loan.Barkod, loan.UyeAdSoyad, loan.KartNo, loan.VerenAdSoyad,
                Display.Date(loan.VerilisZamani), loan.SonTeslim, Display.Money(loan.GunlukCezaKurus)),
            new("MemberDetails", $"/staff/members/{loan.UyeId}"), new("LoanDetails", $"/staff/loans/{loan.OduncId}"));
    }

    [HttpPost("circulation/return")]
    public async Task<IActionResult> Return(ReturnForm request, CancellationToken ct)
    {
        if (request.LoanId <= 0)
            return RedirectToAction(nameof(ReturnPage), new { barcode = request.Barcode });

        var type = request.WarningType?.Trim();
        var description = request.WarningText?.Trim();
        var hasType = !string.IsNullOrEmpty(type);
        var hasDescription = !string.IsNullOrEmpty(description);
        var validWarning = !hasType && !hasDescription || WarningTypes.IsValid(type ?? "") && description is { Length: <= 500 and > 0 };
        if (!ModelState.IsValid || !Guid.TryParse(request.IdempotencyKey, out _) || !PhysicalStates.IsValidForReturn(request.FizikselDurum) || !validWarning)
        {
            var copy = await TryLookupCopyAsync(request.Barcode ?? "", ct);
            if (copy?.AcikOdunc?.OduncId != request.LoanId)
                return StaleReturn(request);
            Response.StatusCode = 400;
            return View("Return", new ReturnPageModel(request.Barcode, copy, request,
                validWarning ? "Invalid" : "ReturnWarningRequired"));
        }

        var warning = hasType ? new ReturnWarningInput(type!, description!) : null;
        LoanReturnResultDto result;
        try
        {
            result = (await Api.ReturnLoanAsync(request.LoanId,
                new(request.FizikselDurum, warning, request.Ban), request.IdempotencyKey, ct)).Data;
        }
        catch (RafDefteriApiException ex) when (ex.StatusCode == 404 || ex.ErrorCode == ErrorCodes.LoanAlreadyReturned)
        {
            return StaleReturn(request);
        }

        var loan = await Api.GetLoanAsync(result.OduncId, ct);
        return Receipt("ReturnRecorded", "/staff/return",
            ["Book", "Barcode", "Borrower", "CardNumber", "ReturnReceivedBy", "Returned", "Condition",
             "LateDays", "ConfirmedFee", "WarningId", "MemberStatus", "BanOutcome"],
            Line(loan.KitapBaslik, loan.Barkod, loan.UyeAdSoyad, loan.KartNo, loan.IadeAlanAdSoyad, Display.Date(result.IadeZamani),
                result.YeniFizikselDurum, result.GecikmeGun, Display.Money(result.CezaKurus), result.OlusturulanIhtarId,
                result.UyeDurumu, BanOutcome(result.UyeDurumu, result.YeniYasakUygulandi ?? (result.OtomatikYasaklandi ? true : null))),
            new("MemberDetails", $"/staff/members/{loan.UyeId}"), new("LoanDetails", $"/staff/loans/{loan.OduncId}"));
    }

    private IActionResult StaleReturn(ReturnForm request)
    {
        Response.StatusCode = 409;
        return View("Return", new ReturnPageModel(request.Barcode, null, request, "StaleReturn"));
    }

    private static string BanOutcome(string memberStatus, bool? applied) => applied switch
    {
        true => "BanApplied",
        false when memberStatus == MemberStatuses.Yasakli => "BanAlreadyActive",
        _ when memberStatus == MemberStatuses.Yasakli => "BanActive",
        _ => "NoBanApplied"
    };

    private async Task<CopyLookupDto?> TryLookupCopyAsync(string barcode, CancellationToken ct)
    {
        try { return await Api.LookupCopyByBarcodeAsync(barcode, ct); }
        catch (RafDefteriApiException ex) when (ex.StatusCode == 404) { return null; }
    }

    private async Task<MemberDetailDto?> TryLookupMemberAsync(string cardNumber, CancellationToken ct)
    {
        try { return await Api.GetMemberByCardAsync(cardNumber, ct); }
        catch (RafDefteriApiException ex) when (ex.StatusCode == 404) { return null; }
    }

    [HttpGet("loans")]
    public async Task<IActionResult> Loans(string? status, string? q, int page = 1, CancellationToken ct = default)
    {
        var data = await Api.GetLoansAsync(status, page: page, ct: ct, q: q);
        UiLink Filter(string label, string? value) =>
            new(label, Url.Action(nameof(Loans), new { status = value, q })!, status == value);
        return Screen(new("Loans", [new(["Book", "Member", "CardNumber", "Barcode", "Status", "Due", "Returned", "Amount"],
            data.Items.Select(l => new Row(
                [l.KitapBaslik, l.UyeAdSoyad, l.KartNo, l.Barkod, LoanStatus(l), l.SonTeslim, Display.Date(l.IadeZamani), Display.Money(l.TahminiVeyaKesinCezaKurus)],
                [new("LoanDetails", $"/staff/loans/{l.OduncId}")])))],
            [Filter("All", null), Filter("Open", "open"), Filter("Overdue", "overdue"), Filter("Lost", "lost"),
             Filter("Completed", "returned"), new("FindLost", "/staff/loans/lost")],
            "/staff/loans", q, new(data.Page, data.TotalPages, p => Url.Action(nameof(Loans), new { status, q, page = p })!),
            SearchFields: status is null ? null : new Dictionary<string, string?> { ["status"] = status }));
    }

    private static string LoanStatus(LoanListItemDto loan) => loan.IadeZamani.HasValue ? "Completed"
        : loan.FizikselDurum == PhysicalStates.Kayip ? PhysicalStates.Kayip
        : loan.GecikmeGun > 0 ? "Overdue" : "Open";

    [HttpGet("loans/{id:long}")]
    public async Task<IActionResult> Loan(long id, CancellationToken ct)
    {
        var loan = await Api.GetLoanAsync(id, ct);
        var links = new List<UiLink> { new("MemberDetails", $"/staff/members/{loan.UyeId}"), new("Book", $"/staff/books/{loan.KitapId}") };
        if (loan.IadeZamani is null)
        {
            links.Add(new("Return", $"/staff/return?barcode={Uri.EscapeDataString(loan.Barkod)}"));
            if (loan.GecikmeGun > 0 && loan.FizikselDurum != PhysicalStates.Kayip)
                links.Add(new("FindLost", $"/staff/loans/lost?loanId={id}"));
        }
        links.Add(new("NewWarning", $"/staff/warnings/new?loanId={id}"));
        if (loan.BorcId is long debtId)
            links.Add(new("Debts", $"/staff/debts/pay/{debtId}"));
        return Receipt("LoanDetails", "/staff/loans",
            ["Book", "Barcode", "Borrower", "CardNumber", "Status", "LoanGivenBy", "Borrowed",
             "Due", "ReturnReceivedBy", "Returned", loan.IadeZamani.HasValue ? "ReturnCondition" : "Condition",
             "LateDays", loan.IadeZamani.HasValue ? "ConfirmedFee" : "EstimatedFee"],
            Line(loan.KitapBaslik, loan.Barkod, loan.UyeAdSoyad, loan.KartNo, LoanStatus(loan), loan.VerenAdSoyad, Display.Date(loan.VerilisZamani),
                loan.SonTeslim, loan.IadeAlanAdSoyad, Display.Date(loan.IadeZamani),
                loan.IadeZamani.HasValue ? loan.IadeFizikselDurum : loan.FizikselDurum,
                loan.GecikmeGun, Display.Money(loan.TahminiVeyaKesinCezaKurus)), links.ToArray());
    }

    [HttpGet("loans/lost")]
    public async Task<IActionResult> MarkLost(long? loanId, CancellationToken ct)
    {
        var candidates = await Api.GetLostCandidatesAsync(ct);
        return View("Lost", new LostPage(loanId.HasValue ? candidates.Where(loan => loan.OduncId == loanId).ToArray() : candidates));
    }

    [HttpPost("loans/lost")]
    public async Task<IActionResult> MarkLost(long[] loanIds, CancellationToken ct)
    {
        if (!ModelState.IsValid || loanIds.Length == 0 || loanIds.Any(id => id <= 0))
        {
            Response.StatusCode = 400;
            return View("Lost", new LostPage(await Api.GetLostCandidatesAsync(ct), Error: "SelectLostLoans"));
        }
        var data = await Api.MarkLostAsync(new(loanIds), ct);
        return View("Lost", new LostPage(data.Loans, data.AutoBannedMemberIds, loanIds.Distinct().Count() - data.MarkedCount));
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
            new(["Member", "CardNumber", "Book", "Barcode", "Receipt", "Amount", "PaymentReceivedBy", "Date"], data.Items.SelectMany(d =>
                d.Odemeler.Select(p => Line(d.UyeAdSoyad, d.KartNo, d.KitapBaslik, d.Barkod, p.BelgeNo,
                    Display.Money(p.TutarKurus), p.PersonelAdSoyad, Display.Date(p.KayitZamani)))),
                Heading: "PaymentHistory", EmptyMessage: "NoPayments")
        ], [new("Outstanding", Url.Action(nameof(Debts), new { q })!, onlyUnpaid),
            new("All", Url.Action(nameof(Debts), new { q, onlyUnpaid = false })!, !onlyUnpaid)], "/staff/debts", q,
           new(data.Page, data.TotalPages, p => Url.Action(nameof(Debts), new { q, onlyUnpaid, page = p })!),
           SearchSuggest: "/staff/suggest/members?onlyActive=false",
           SearchFields: onlyUnpaid ? null : new Dictionary<string, string?> { ["onlyUnpaid"] = "false" }));
    }

    [HttpGet("debts/pay/{id:long}")]
    public async Task<IActionResult> Pay(long id, CancellationToken ct) =>
        PaymentEditor(await Api.GetDebtAsync(id, ct));

    private IActionResult PaymentEditor(DebtDetailDto debt, string? belgeNo = null, string? tutarTl = null, string? error = null)
    {
        Table context = new(["Member", "CardNumber", "Book", "Barcode", "Balance"],
            [Line(debt.UyeAdSoyad, debt.KartNo, debt.KitapBaslik, debt.Barkod, Display.Money(debt.KalanKurus))]);
        if (debt.KalanKurus <= 0)
            return Receipt("NoRemainingDebt", "/staff/debts", context.Columns, context.Rows.Single(),
                new UiLink("LoanDetails", $"/staff/loans/{debt.OduncId}"));
        return EditWithContext("RecordPayment", $"/staff/debts/pay/{debt.BorcId}", "/staff/debts", context,
            [Text("BelgeNo", belgeNo), Lira("TutarTl", tutarTl)], submitLabel: "RecordPayment", error: error);
    }

    [HttpPost("debts/pay/{id:long}")]
    public async Task<IActionResult> Pay(long id, string? belgeNo, string? tutarTl, CancellationToken ct)
    {
        if (!LiraAmount.TryParse(tutarTl, out var kurus) || kurus <= 0)
        {
            Response.StatusCode = 400;
            return PaymentEditor(await Api.GetDebtAsync(id, ct), belgeNo, tutarTl, "InvalidPaymentLira");
        }
        if (string.IsNullOrWhiteSpace(belgeNo))
        {
            Response.StatusCode = 400;
            return PaymentEditor(await Api.GetDebtAsync(id, ct), belgeNo, tutarTl, "PaymentReceiptRequired");
        }

        DebtPaymentResultDto result;
        try { result = (await Api.CreateDebtPaymentAsync(id, new(belgeNo, kurus), ct)).Data; }
        catch (RafDefteriApiException ex) when (ex.StatusCode is 400 or 409)
        {
            Response.StatusCode = ex.StatusCode;
            var error = ex.ErrorCode == ErrorCodes.PaymentExceedsDebt ? "PaymentExceedsBalance" : ex.Problem?.Detail ?? ex.Message;
            return PaymentEditor(await Api.GetDebtAsync(id, ct), belgeNo, tutarTl, error);
        }
        var debt = await Api.GetDebtAsync(id, ct);
        var payment = debt.Odemeler.Single(p => p.BorcOdemeId == result.BorcOdemeId);
        return Receipt("PaymentRecorded", "/staff/debts", ["Member", "CardNumber", "Book", "Barcode", "Receipt", "Amount", "Balance", "PaymentReceivedBy", "Date"],
            Line(debt.UyeAdSoyad, debt.KartNo, debt.KitapBaslik, debt.Barkod, result.BelgeNo, Display.Money(result.TutarKurus),
                Display.Money(result.KalanKurus), payment.PersonelAdSoyad, Display.Date(result.KayitZamani)),
            new("LoanDetails", $"/staff/loans/{debt.OduncId}"), new("MemberDetails", $"/staff/members/{debt.UyeId}"));
    }

    [HttpGet("warnings")]
    public async Task<IActionResult> Warnings(bool onlyActive = true, int page = 1, long? memberId = null, CancellationToken ct = default)
    {
        var data = await Api.GetWarningsAsync(memberId, onlyActive: onlyActive, page: page, ct: ct);
        return Screen(new("Warnings", [new(["Member", "CardNumber", "Type", "Description", "WarningWrittenBy", "Date", "Active"], data.Items.Select(w =>
        {
            var links = new List<UiLink> { new("Members", $"/staff/members/{w.UyeId}") };
            if (w.OduncId is long loanId) links.Add(new("LoanDetails", $"/staff/loans/{loanId}"));
            if (w.Aktif) links.Add(Link("Deactivate", "/staff/warnings/deactivate/", w.IhtarId));
            return new Row([w.UyeAdSoyad, w.KartNo, w.Tur, w.Aciklama, w.PersonelAdSoyad, Display.Date(w.Zaman), w.Aktif], links);
        }))],
            [new("NewWarning", Url.Action(nameof(Warning), new { memberId })!),
             new("Active", Url.Action(nameof(Warnings), new { memberId })!, onlyActive),
             new("All", Url.Action(nameof(Warnings), new { memberId, onlyActive = false })!, !onlyActive)],
            Pages: new(data.Page, data.TotalPages, p => Url.Action(nameof(Warnings), new { memberId, onlyActive, page = p })!)));
    }

    [HttpGet("warnings/new")]
    public async Task<IActionResult> Warning(long? memberId, long? loanId, CancellationToken ct)
    {
        var loan = loanId.HasValue ? await Api.GetLoanAsync(loanId.Value, ct) : null;
        var targetMember = loan?.UyeId ?? memberId;
        var member = targetMember is long id ? await Api.GetMemberAsync(id, ct) : null;
        var fields = new List<Field>
        {
            member is null
                ? new Field("UyeId", "Member", Type: "text", Required: true,
                    Suggest: "/staff/suggest/members?onlyActive=false&valueMode=id", Placeholder: "MemberSearchHint")
                : Hidden("UyeId", member.UyeId.ToString()),
            loan is null ? Number("OduncId", required: false) : Hidden("OduncId", loan.OduncId.ToString()),
            Select("Tur", WarningTypes.Diger, WarningTypes.Diger, WarningTypes.Hasar, WarningTypes.Gecikme, WarningTypes.Kayip),
            Text("Aciklama"), Toggle("UyeyiYasakla")
        };
        if (member is null)
            return Editor("NewWarning", "/staff/warnings/new", "/staff/warnings", fields.ToArray());
        var context = loan is null
            ? new Table(["Member", "CardNumber", "MemberStatus", "ActiveWarnings", "WarningLimit"],
                [Line(member.AdSoyad, member.KartNo, member.Durum, member.AktifIhtarSayisi, member.Kural?.MaxIhtar)])
            : new Table(["Member", "CardNumber", "MemberStatus", "ActiveWarnings", "WarningLimit", "Book", "Barcode"],
                [Line(member.AdSoyad, member.KartNo, member.Durum, member.AktifIhtarSayisi, member.Kural?.MaxIhtar, loan.KitapBaslik, loan.Barkod)]);
        return EditWithContext("NewWarning", "/staff/warnings/new",
            loan is null ? $"/staff/members/{member.UyeId}" : $"/staff/loans/{loan.OduncId}", context, fields);
    }

    [HttpPost("warnings/new")]
    public async Task<IActionResult> Warning(CreateWarningRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        var result = await Api.CreateWarningAsync(request, ct);
        var warning = result.Ihtar;
        return Receipt("WarningRecorded", "/staff/warnings",
            ["Member", "CardNumber", "Type", "Description", "WarningWrittenBy", "MemberStatus", "ActiveWarnings", "BanOutcome"],
            Line(warning.UyeAdSoyad, warning.KartNo, warning.Tur, warning.Aciklama, warning.PersonelAdSoyad, result.UyeDurumu,
                result.AktifIhtarSayisi, BanOutcome(result.UyeDurumu, result.YeniYasakUygulandi ?? (result.OtomatikYasaklandi ? true : null))),
            new UiLink("MemberDetails", $"/staff/members/{warning.UyeId}"));
    }

    [HttpGet("warnings/deactivate/{id:long}")]
    public async Task<IActionResult> Deactivate(long id, CancellationToken ct)
    {
        var warning = await Api.GetWarningAsync(id, ct);
        return EditWithContext("Deactivate", $"/staff/warnings/deactivate/{id}", "/staff/warnings",
            new(["Member", "CardNumber", "Type", "Description", "WarningWrittenBy"],
                [Line(warning.UyeAdSoyad, warning.KartNo, warning.Tur, warning.Aciklama, warning.PersonelAdSoyad)]),
            [Text("Aciklama", required: false)], "DeactivateWarningNote", "Deactivate");
    }

    [HttpPost("warnings/deactivate/{id:long}")]
    public async Task<IActionResult> Deactivate(long id, DeactivateWarningRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        var warning = await Api.DeactivateWarningAsync(id, request, ct);
        var member = await Api.GetMemberAsync(warning.UyeId, ct);
        return Receipt("WarningDeactivated", "/staff/warnings",
            ["Member", "CardNumber", "Type", "Description", "MemberStatus"],
            Line(warning.UyeAdSoyad, warning.KartNo, warning.Tur, warning.Aciklama, member.Durum),
            new UiLink("MemberDetails", $"/staff/members/{warning.UyeId}"));
    }

    private static string NewKey() => Guid.NewGuid().ToString();
}

public sealed record CirculationPage(string? Barcode, string? CardNumber, CopyLookupDto? Copy,
    MemberDetailDto? Member, string LoanKey, string? Error = null);

public sealed record ReturnPageModel(string? Barcode, CopyLookupDto? Copy, ReturnForm Form, string? Error = null);
public sealed class ReturnForm
{
    public long LoanId { get; set; }
    public string? Barcode { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public string FizikselDurum { get; set; } = PhysicalStates.Kullanilabilir;
    public string? WarningType { get; set; }
    public string? WarningText { get; set; }
    public bool Ban { get; set; }
}
public sealed record LostPage(IReadOnlyList<LostLoanDto> Loans, IReadOnlyList<long>? BannedMembers = null,
    int Skipped = 0, string? Error = null);
public sealed record DeskMetric(string Label, object Value, string Url);
