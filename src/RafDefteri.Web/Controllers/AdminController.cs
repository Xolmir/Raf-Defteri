// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RafDefteri.Contracts;

namespace RafDefteri.Web.Controllers;

[Authorize(Policy = "Admin")]
[Route("admin")]
public sealed class AdminController(LibrarySessions sessions, UiText text) : WorkController(sessions)
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var health = await Api.GetHealthAsync(ct);
        var summary = await Api.GetDashboardSummaryAsync(ct);
        var staff = await Api.GetStaffAsync(ct: ct);
        var types = await Api.GetMemberTypesAsync(ct);
        var recent = await Api.GetAuditLogsAsync(page: 1, pageSize: 5, ct: ct);

        return Screen(new("Administration", [
            new(["Instance", "Environment", "Date", "StaffCount", "MemberTypeCount", "OpenLoans", "Balance"],
                [Line(health.Instance, health.Environment, health.TodayIstanbul, staff.Count(s => s.Aktif), types.Count, summary.ActiveLoans, Display.Money(summary.UnpaidDebtTotalKurus))],
                Heading: "Dashboard"),
            new(["Date", "UserName", "Entity", "Operation", "Details"],
                recent.Items.Select(e => Line(Display.Date(e.Zaman), e.UserName,
                    AuditDetails.Label("Entity", e.Varlik, text), AuditDetails.Label("Action", e.Islem, text),
                    AuditDetails.Parse(e.AyrintiJson, text))),
                Heading: "RecentActivity")
        ], [
            new("NewStaff", "/admin/staff/new"),
            new("NewMemberType", "/admin/rules/new"),
            new("Backup", "/admin/server/backup"),
            new("Audit", "/admin/audit")
        ]));
    }

    [HttpGet("staff")]
    public async Task<IActionResult> Personnel(CancellationToken ct)
    {
        var data = await Api.GetStaffAsync(ct: ct);
        return Screen(new("Personnel", [new(["FullName", "UserName", "Email", "Role", "Active"],
            data.Select(s => new Row([s.AdSoyad, s.UserName, s.Email, s.Rol, s.Aktif],
                [Link("Edit", "/admin/staff/", s.PersonelId), new("ResetPassword", $"/admin/staff/{s.PersonelId}/password")])))],
            [new("NewStaff", "/admin/staff/new")]));
    }

    [HttpGet("staff/new")]
    public IActionResult NewStaff() => Editor("NewStaff", "/admin/staff/new", "/admin/staff", Text("AdSoyad"), Text("UserName"),
        new Field("Email", "Email", Type: "email"), Password("Password"), Role(Roles.Gorevli));

    [HttpPost("staff/new")]
    public async Task<IActionResult> NewStaff(CreateStaffRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.CreateStaffAsync(request, ct);
        return Saved("/admin/staff");
    }

    [HttpGet("staff/{id:long}")]
    public async Task<IActionResult> Staff(long id, CancellationToken ct)
    {
        var staff = (await Api.GetStaffAsync(ct: ct)).FirstOrDefault(s => s.PersonelId == id);
        return staff is null ? NotFound() : Editor("EditStaff", $"/admin/staff/{id}", "/admin/staff",
            Text("AdSoyad", staff.AdSoyad), Toggle("Aktif", staff.Aktif), Role(staff.Rol));
    }

    [HttpPost("staff/{id:long}")]
    public async Task<IActionResult> Staff(long id, UpdateStaffRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.UpdateStaffAsync(id, request, ct);
        return Saved("/admin/staff");
    }

    [HttpGet("staff/{id:long}/password")]
    public IActionResult ResetPassword(long id) =>
        Editor("ResetPassword", $"/admin/staff/{id}/password", "/admin/staff", Password("NewPassword"));

    [HttpPost("staff/{id:long}/password")]
    public async Task<IActionResult> ResetPassword(long id, ResetPasswordRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.ResetStaffPasswordAsync(id, request.NewPassword, ct);
        return Saved("/admin/staff");
    }

    [HttpGet("rules")]
    public async Task<IActionResult> Rules(CancellationToken ct)
    {
        var data = await Api.GetMemberTypesAsync(ct);
        return Screen(new("Rules", [new(["MemberType", "LoanLimit", "LoanDays", "DailyFee", "DebtLimit", "WarningLimit", "Approved"],
            data.Select(t => With(Link("EditRule", "/admin/rules/", t.UyeTuruId), t.Ad, t.Kural?.MaxKitap, t.Kural?.SureGun,
                t.Kural is { } rule ? Display.Money(rule.GunlukCezaKurus) : null,
                t.Kural is { } limits ? Display.Money(limits.BorcSiniriKurus) : null, t.Kural?.MaxIhtar, t.Kural?.Onayli)))],
            [new("NewMemberType", "/admin/rules/new")]));
    }

    [HttpGet("rules/new")]
    public IActionResult NewType() => Editor("NewMemberType", "/admin/rules/new", "/admin/rules", Text("Ad"));

    [HttpPost("rules/new")]
    public async Task<IActionResult> NewType(CreateMemberTypeRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        var type = await Api.CreateMemberTypeAsync(request, ct);
        return Saved($"/admin/rules/{type.UyeTuruId}");
    }

    [HttpGet("rules/{id:long}")]
    public async Task<IActionResult> Rule(long id, CancellationToken ct)
    {
        var type = (await Api.GetMemberTypesAsync(ct)).FirstOrDefault(t => t.UyeTuruId == id);
        if (type is null) return NotFound();
        var rule = type.Kural;
        return Editor("EditRule", $"/admin/rules/{id}", "/admin/rules", Number("MaxKitap", rule?.MaxKitap),
            Number("SureGun", rule?.SureGun), Number("GunlukCezaKurus", rule?.GunlukCezaKurus),
            Number("BorcSiniriKurus", rule?.BorcSiniriKurus), Number("KayipEsikGun", rule?.KayipEsikGun),
            Number("MaxIhtar", rule?.MaxIhtar), Toggle("KayiptaOtomatikYasakla", rule?.KayiptaOtomatikYasakla ?? false),
            Toggle("Onayli", rule?.Onayli ?? false));
    }

    [HttpPost("rules/{id:long}")]
    public async Task<IActionResult> Rule(long id, UpdateRuleRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.UpdateRuleAsync(id, request, ct);
        return Saved("/admin/rules");
    }

    [HttpGet("audit")]
    public async Task<IActionResult> Audit(string? q, int page = 1, CancellationToken ct = default)
    {
        var data = await Api.GetAuditLogsAsync(varlik: q, page: page, ct: ct);
        return Screen(new("Audit", [new(["Date", "UserName", "Entity", "EntityId", "Operation", "Details"],
            data.Items.Select(e => Line(Display.Date(e.Zaman), e.UserName,
                AuditDetails.Label("Entity", e.Varlik, text), e.VarlikId, AuditDetails.Label("Action", e.Islem, text),
                AuditDetails.Parse(e.AyrintiJson, text))))],
            [], "/admin/audit", q, new(data.Page, data.TotalPages, p => Url.Action(nameof(Audit), new { q, page = p })!)));
    }

    [HttpGet("server")]
    public async Task<IActionResult> Server(CancellationToken ct)
    {
        var health = await Api.GetHealthAsync(ct);
        var backups = await Api.GetBackupsAsync(ct);
        return Screen(new("Server", [
            new(["Instance", "Environment", "ApiVersion", "Status", "Timezone", "Date"],
                [Line(health.Instance, health.Environment, health.ApiVersion, health.Status, health.TimeZone, health.TodayIstanbul)]),
            new(["FileName", "Size", "Date"],
                backups.Select(b => new Row([b.FileName, b.SizeBytes, Display.Date(b.CreatedAtUnix)],
                    [
                        new("Download", $"/admin/server/backups/download?fileName={Uri.EscapeDataString(b.FileName)}"),
                        new("RestoreBackup", $"/admin/server/backups/restore?fileName={Uri.EscapeDataString(b.FileName)}")
                    ])),
                Heading: "Backups", EmptyMessage: "NoBackups")
        ], [new("Backup", "/admin/server/backup")]));
    }

    [HttpGet("server/backup")]
    public IActionResult Backup() => Editor("Backup", "/admin/server/backup", "/admin/server");

    [HttpPost("server/backup")]
    public async Task<IActionResult> Backup(CancellationToken ct)
    {
        var backup = await Api.CreateBackupAsync(ct);
        return Result("BackupCreated", "/admin/server", ["FileName", "Size", "Date"], backup.FileName, backup.SizeBytes, Display.Date(backup.CreatedAtUnix));
    }

    [HttpGet("server/backups/download")]
    public async Task<IActionResult> DownloadBackup(string fileName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return BadRequest();
        var bytes = await Api.DownloadBackupAsync(fileName, ct);
        return File(bytes, "application/octet-stream", Path.GetFileName(fileName));
    }

    [HttpGet("server/backups/restore")]
    public IActionResult RestoreBackup(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return BadRequest();
        return Editor("RestoreBackup",
            $"/admin/server/backups/restore?fileName={Uri.EscapeDataString(fileName)}",
            "/admin/server",
            new Field("FileName", "FileName", fileName, Required: true));
    }

    [HttpPost("server/backups/restore")]
    public async Task<IActionResult> RestoreBackupConfirm(string fileName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return Invalid();
        var res = await Api.RestoreBackupAsync(fileName, ct);
        return Result("BackupRestored", "/admin/server", ["FileName", "SafetyBackup", "Date"],
            res.RestoredFileName, res.SafetyBackupFileName, Display.Date(res.RestoredAtUnix));
    }

    private static Field Role(string current) => Select("Rol", current, Roles.Gorevli, Roles.Yonetici);
}
