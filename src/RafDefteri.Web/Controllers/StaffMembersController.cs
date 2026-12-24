// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RafDefteri.Contracts;

namespace RafDefteri.Web.Controllers;

[Authorize(Policy = "Staff")]
[Route("staff/members")]
public sealed class StaffMembersController(LibrarySessions sessions) : WorkController(sessions)
{
    [HttpGet("")]
    public async Task<IActionResult> Members(string? q, int page = 1, string? status = null, CancellationToken ct = default)
    {
        var data = await Api.GetMembersAsync(q, durum: status, page: page, ct: ct);
        UiLink Filter(string label, string? value) =>
            new(label, Url.Action(nameof(Members), new { q, status = value })!, status == value);
        return Screen(new("Members", [new(["FullName", "CardNumber", "MemberType", "Status", "OpenLoans", "Balance"],
            data.Items.Select(m => With(Link("Manage", "/staff/members/", m.UyeId), m.AdSoyad, m.KartNo, m.UyeTuruAd,
                m.Durum, m.AktifOduncSayisi, Display.Money(m.KalanBorcKurus))))],
            [new("NewMember", "/staff/members/new"), Filter("All", null), Filter("ActiveMembers", MemberStatuses.Aktif), Filter("BannedMembers", MemberStatuses.Yasakli)],
            "/staff/members", q, new(data.Page, data.TotalPages, p => Url.Action(nameof(Members), new { q, status, page = p })!),
            SearchFields: status is null ? null : new Dictionary<string, string?> { ["status"] = status }));
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Member(long id, CancellationToken ct)
    {
        var data = await Api.GetMemberAsync(id, ct);
        var card = Uri.EscapeDataString(data.KartNo);
        var actions = new List<UiLink>
        {
            new("Edit", $"/staff/members/{id}/edit"), new("NewWarning", $"/staff/warnings/new?memberId={id}"),
            new("Loans", $"/staff/loans?q={card}"), new("Debts", $"/staff/debts?q={card}&onlyUnpaid=false"),
            new("Warnings", $"/staff/warnings?memberId={id}&onlyActive=false")
        };
        actions.Add(data.HesapId is null ? new("LinkAccount", $"/staff/members/{id}/link") : new("ResetPassword", $"/staff/members/{id}/password"));
        var summaries = new List<Table>
        {
            new(["CardNumber", "MemberType", "Status", "UserName", "Email", "OpenLoans", "Balance", "EstimatedFee", "ActiveWarnings", "WarningLimit"],
                [Line(data.KartNo, data.UyeTuruAd, data.Durum, data.UserName, data.Email, data.AktifOduncSayisi,
                    Display.Money(data.KesinKalanBorcKurus), Display.Money(data.AcikGecikmeTahminiKurus), data.AktifIhtarSayisi, data.Kural?.MaxIhtar)])
        };
        if (data.YasakBilgisi is { } ban)
        {
            summaries.Add(new(["BanReason", "BanDate", "BanAppliedBy"],
                [Line(ban.Neden, Display.Date(ban.Zaman), ban.PersonelAdSoyad ?? "SystemActor")]));
            if (ban.OduncId is long loanId)
                actions.Add(new("BanLoan", $"/staff/loans/{loanId}"));
        }
        return Screen(new Screen(data.AdSoyad, [], actions) { Summaries = summaries });
    }

    [HttpGet("new")]
    public async Task<IActionResult> NewMember(CancellationToken ct) =>
        Editor("NewMember", "/staff/members/new", "/staff/members", Text("KartNo"), Text("AdSoyad"), await Types(null, ct),
            Status(MemberStatuses.Aktif));

    [HttpPost("new")]
    public async Task<IActionResult> NewMember(CreateMemberRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        var member = await Api.CreateMemberAsync(request, ct);
        return Saved($"/staff/members/{member.UyeId}");
    }

    [HttpGet("{id:long}/edit")]
    public async Task<IActionResult> EditMember(long id, CancellationToken ct)
    {
        var member = await Api.GetMemberAsync(id, ct);
        return Editor("EditMember", $"/staff/members/{id}/edit", $"/staff/members/{id}",
            Text("AdSoyad", member.AdSoyad), await Types(member.UyeTuruId, ct), Status(member.Durum));
    }

    [HttpPost("{id:long}/edit")]
    public async Task<IActionResult> EditMember(long id, UpdateMemberRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.UpdateMemberAsync(id, request, ct);
        return Saved($"/staff/members/{id}");
    }

    [HttpGet("{id:long}/link")]
    public IActionResult LinkAccount(long id) => Editor("LinkAccount", $"/staff/members/{id}/link", $"/staff/members/{id}",
        Text("UserName"), new Field("Email", "Email", Type: "email"), Password("Password"));

    [HttpPost("{id:long}/link")]
    public async Task<IActionResult> LinkAccount(long id, LinkMemberAccountRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.LinkMemberAccountAsync(id, request, ct);
        return Saved($"/staff/members/{id}");
    }

    [HttpGet("{id:long}/password")]
    public async Task<IActionResult> PasswordReset(long id, CancellationToken ct)
    {
        var member = await Api.GetMemberAsync(id, ct);
        return EditWithContext("ResetPassword", $"/staff/members/{id}/password", $"/staff/members/{id}",
            new(["Member", "CardNumber", "UserName"], [Line(member.AdSoyad, member.KartNo, member.UserName)]), [Password("NewPassword")]);
    }

    [HttpPost("{id:long}/password")]
    public async Task<IActionResult> PasswordReset(long id, ResetPasswordRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.ResetMemberPasswordAsync(id, request.NewPassword, ct);
        return Saved($"/staff/members/{id}");
    }

    private static Field Status(string value) => Select("Durum", value, MemberStatuses.Aktif, MemberStatuses.Pasif, MemberStatuses.Yasakli);

    private async Task<Field> Types(long? selected, CancellationToken ct) =>
        new("UyeTuruId", "MemberType", selected, Choices: (await Api.GetMemberTypesAsync(ct))
            .Select(type => new Choice(type.UyeTuruId.ToString(System.Globalization.CultureInfo.InvariantCulture), type.Ad)).ToArray());
}
