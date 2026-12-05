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
    public async Task<IActionResult> Members(string? q, int page = 1, CancellationToken ct = default)
    {
        var data = await Api.GetMembersAsync(q, page: page, ct: ct);
        return Screen(new("Members", [new(["FullName", "CardNumber", "MemberType", "Status", "OpenLoans", "Balance"],
            data.Items.Select(m => With(Link("Manage", "/staff/members/", m.UyeId), m.AdSoyad, m.KartNo, m.UyeTuruAd,
                m.Durum, m.AktifOduncSayisi, Display.Money(m.KalanBorcKurus))))],
            [new("NewMember", "/staff/members/new")], "/staff/members", q, new(data.Page, data.TotalPages, p => Url.Action(nameof(Members), new { q, page = p })!),
            SearchSuggest: "/staff/suggest/members?onlyActive=false"));
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Member(long id, CancellationToken ct)
    {
        var data = await Api.GetMemberAsync(id, ct);
        var actions = new List<UiLink> { new("Edit", $"/staff/members/{id}/edit"), new("NewWarning", $"/staff/warnings/new?memberId={id}") };
        actions.Add(data.HesapId is null ? new("LinkAccount", $"/staff/members/{id}/link") : new("ResetPassword", $"/staff/members/{id}/password"));
        return Screen(new(data.AdSoyad, [new(["CardNumber", "MemberType", "Status", "UserName", "OpenLoans", "Balance", "ActiveWarnings"],
            [Line(data.KartNo, data.UyeTuruAd, data.Durum, data.UserName, data.AktifOduncSayisi, Display.Money(data.KesinKalanBorcKurus), data.AktifIhtarSayisi)])], actions));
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
    public IActionResult PasswordReset(long id) =>
        Editor("ResetPassword", $"/staff/members/{id}/password", $"/staff/members/{id}", Password("NewPassword"));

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
