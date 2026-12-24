// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RafDefteri.Contracts;

namespace RafDefteri.Web.Controllers;

[Authorize(Policy = "Staff")]
[Route("staff/members")]
public sealed class StaffMembersController(LibrarySessions sessions, UiText text) : WorkController(sessions)
{
    [HttpGet("")]
    public async Task<IActionResult> Members(string? q, int page = 1, string? status = null, CancellationToken ct = default)
    {
        var data = await Api.GetMembersAsync(q, durum: status, page: page, ct: ct);
        return View(new MemberDirectory(data.Items, data.TotalCount, q, status,
            new(data.Page, data.TotalPages, p => Url.Action(nameof(Members), new { q, status, page = p })!)));
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Member(long id, CancellationToken ct)
    {
        var member = await Api.GetMemberAsync(id, ct);
        var loans = await Api.GetLoansAsync("open", memberId: id, pageSize: 5, ct: ct);
        var warnings = await Api.GetWarningsAsync(id, onlyActive: false, pageSize: 5, ct: ct);
        return View(new MemberRecord(member, loans.Items, warnings.Items));
    }

    [HttpGet("new")]
    public async Task<IActionResult> NewMember(CancellationToken ct) =>
        Editor("NewMember", "/staff/members/new", "/staff/members", Text("AdSoyad"), await Types(null, ct),
            Status(MemberStatuses.Aktif), new Field("KartNo", "KartNo", Required: false,
                Placeholder: text.English ? "Leave blank to generate a card number" : "Boş bırakırsanız kart numarası otomatik oluşur"));

    [HttpPost("new")]
    public async Task<IActionResult> NewMember(NewMemberForm request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        var member = await Api.CreateMemberAsync(new(RecordCodes.Resolve(request.KartNo, "U"), request.AdSoyad, request.UyeTuruId, request.Durum), ct);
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
