// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RafDefteri.Contracts;
using RafDefteri.ClientSdk;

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

        return Screen(new Screen("Administration", [
            new(["Date", "UserName", "Entity", "Operation", "Details"],
                recent.Items.Select(e => Line(Display.Date(e.Zaman), e.UserName,
                    AuditDetails.Label("Entity", e.Varlik, text), AuditDetails.Label("Action", e.Islem, text),
                    AuditDetails.Parse(e.AyrintiJson, text))),
                Heading: "RecentActivity")
        ], [
            new("NewStaff", "/admin/staff/new"),
            new("NewMemberType", "/admin/rules/new"),
            new("Backup", "/admin/server/backup"),
            new("Audit", "/admin/audit"), new("Overdue", "/staff/loans?status=overdue"),
            new("Lost", "/staff/loans?status=lost"), new("BannedMembers", "/staff/members?status=yasakli")
        ])
        {
            Summaries = [new(["Instance", "Environment", "Date", "StaffCount", "MemberTypeCount", "OpenLoans", "Overdue", "Lost", "BannedMembers", "ActiveWarnings", "Balance"],
                [Line(health.Instance, health.Environment, health.TodayIstanbul, staff.Count(s => s.Aktif), types.Count,
                    summary.ActiveLoans, summary.OverdueLoans, summary.LostCopies, summary.BannedMembers, summary.ActiveWarnings,
                    Display.Money(summary.UnpaidDebtTotalKurus))])]
        });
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
        return staff is null ? NotFound() : EditWithContext("EditStaff", $"/admin/staff/{id}", "/admin/staff",
            StaffContext(staff), [Text("AdSoyad", staff.AdSoyad), Toggle("Aktif", staff.Aktif), Role(staff.Rol)], "StaffAccessNote");
    }

    [HttpPost("staff/{id:long}")]
    public async Task<IActionResult> Staff(long id, UpdateStaffRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return Invalid();
        await Api.UpdateStaffAsync(id, request, ct);
        return Saved("/admin/staff");
    }

    [HttpGet("staff/{id:long}/password")]
    public async Task<IActionResult> ResetPassword(long id, CancellationToken ct)
    {
        var staff = (await Api.GetStaffAsync(ct: ct)).FirstOrDefault(item => item.PersonelId == id);
        return staff is null ? NotFound() : EditWithContext("ResetPassword", $"/admin/staff/{id}/password", "/admin/staff",
            StaffContext(staff), [Password("NewPassword")], submitLabel: "ResetPassword");
    }

    private static Table StaffContext(StaffDto staff) =>
        new(["FullName", "UserName", "Email", "Role"], [Line(staff.AdSoyad, staff.UserName, staff.Email, staff.Rol)]);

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
        return Screen(new("Rules", [new(["MemberType", "LoanLimit", "LoanDays", "DailyFee", "DebtLimit", "WarningLimit", "KayipEsikGun", "KayiptaOtomatikYasakla", "Approved"],
            data.Select(t => With(Link("EditRule", "/admin/rules/", t.UyeTuruId), t.Ad, t.Kural?.MaxKitap, t.Kural?.SureGun,
                t.Kural is { } rule ? Display.Money(rule.GunlukCezaKurus) : null,
                t.Kural is { } limits ? Display.Money(limits.BorcSiniriKurus) : null, t.Kural?.MaxIhtar,
                t.Kural?.KayipEsikGun, t.Kural?.KayiptaOtomatikYasakla, t.Kural?.Onayli)))],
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
        var form = rule is null ? new RuleEditorForm() : new RuleEditorForm
        {
            MaxKitap = rule.MaxKitap, SureGun = rule.SureGun,
            GunlukCezaTl = LiraAmount.Format(rule.GunlukCezaKurus), BorcSiniriTl = LiraAmount.Format(rule.BorcSiniriKurus),
            KayipEsikGun = rule.KayipEsikGun, MaxIhtar = rule.MaxIhtar,
            KayiptaOtomatikYasakla = rule.KayiptaOtomatikYasakla, Onayli = rule.Onayli
        };
        return RuleEditor(type, form);
    }

    private IActionResult RuleEditor(MemberTypeWithRuleDto type, RuleEditorForm form, string? error = null) =>
        EditWithContext("EditRule", $"/admin/rules/{type.UyeTuruId}", "/admin/rules",
            new(["MemberType", "WarningLimit", "KayipEsikGun"], [Line(type.Ad, type.Kural?.MaxIhtar, type.Kural?.KayipEsikGun)]),
            [Number("MaxKitap", form.MaxKitap), Number("SureGun", form.SureGun), Lira("GunlukCezaTl", form.GunlukCezaTl),
             Lira("BorcSiniriTl", form.BorcSiniriTl), Number("KayipEsikGun", form.KayipEsikGun),
             Number("MaxIhtar", form.MaxIhtar), Toggle("KayiptaOtomatikYasakla", form.KayiptaOtomatikYasakla),
             Toggle("Onayli", form.Onayli)], "RuleChangeNote", error: error);

    [HttpPost("rules/{id:long}")]
    public async Task<IActionResult> Rule(long id, RuleEditorForm form, CancellationToken ct)
    {
        var type = (await Api.GetMemberTypesAsync(ct)).FirstOrDefault(item => item.UyeTuruId == id);
        if (type is null) return NotFound();
        if (!LiraAmount.TryParse(form.GunlukCezaTl, out var dailyFee) || !LiraAmount.TryParse(form.BorcSiniriTl, out var debtLimit))
        {
            Response.StatusCode = 400;
            return RuleEditor(type, form, "InvalidRuleLira");
        }
        if (!ModelState.IsValid || form.MaxKitap is null || form.SureGun is null || form.KayipEsikGun is null || form.MaxIhtar is null)
        {
            Response.StatusCode = 400;
            return RuleEditor(type, form, "InvalidRuleValues");
        }

        var request = new UpdateRuleRequest(form.MaxKitap.Value, form.SureGun.Value, dailyFee, debtLimit,
            form.KayipEsikGun.Value, form.MaxIhtar.Value, form.KayiptaOtomatikYasakla, form.Onayli);
        RuleDto result;
        try { result = await Api.UpdateRuleAsync(id, request, ct); }
        catch (RafDefteriApiException ex) when (ex.StatusCode == 400)
        {
            Response.StatusCode = 400;
            var errors = ex.Problem?.Errors;
            var invalidLimit = errors?.ContainsKey("gunlukCezaKurus") == true || errors?.ContainsKey("borcSiniriKurus") == true;
            return RuleEditor(type, form, invalidLimit ? "InvalidRuleLiraLimit" : "InvalidRuleValues");
        }
        return Screen(new Screen("RuleRecorded", [new(["FullName", "CardNumber"],
            result.YeniYasaklananUyeler.Select(member => With(new("Members", $"/staff/members/{member.UyeId}"), member.AdSoyad, member.KartNo)),
            Heading: "NewlyBannedMembers", EmptyMessage: "NoNewBans")], [new("Rules", "/admin/rules")])
        {
            Summaries = [new(["MemberType", "DailyFee", "DebtLimit", "WarningLimit", "KayipEsikGun"],
                [Line(type.Ad, Display.Money(result.GunlukCezaKurus), Display.Money(result.BorcSiniriKurus),
                    result.MaxIhtar, result.KayipEsikGun)])]
        });
    }

    [HttpGet("audit")]
    public async Task<IActionResult> Audit(string? q, string? entity, string? operation, DateOnly? from, DateOnly? to,
        int page = 1, CancellationToken ct = default)
    {
        var operations = new[] { "Iade", "Giris", "Cikis", "OtomatikKayip", "ElleKayip", "OtomatikYasakla", "Yasakla", "Olustur", "Guncelle", "PasifEt", "Yedekle", "YedekGeriYukle" };
        var entities = new[] { "Odunc", "Nusha", "Uye", "Ihtar", "Borc_Odeme", "Kural", "Kitap", "Yazar", "Personel", "Sistem", "Auth", "Uye_Turu" };
        var search = q?.Trim();
        var typedOperation = operations.FirstOrDefault(value =>
            string.Equals(AuditDetails.Label("Action", value, text), search, StringComparison.CurrentCultureIgnoreCase)
            || value == "Iade" && string.Equals(search, "İade", StringComparison.CurrentCultureIgnoreCase));
        var typedEntity = entities.FirstOrDefault(value => string.Equals(value, search, StringComparison.OrdinalIgnoreCase)
            || string.Equals(AuditDetails.Label("Entity", value, text), search, StringComparison.CurrentCultureIgnoreCase));
        var data = await Api.GetAuditLogsAsync(varlik: entity ?? typedEntity, islem: operation ?? typedOperation,
            fromUnix: AuditDate(from, TimeOnly.MinValue), toUnix: AuditDate(to, TimeOnly.MaxValue),
            page: page, ct: ct, search: typedOperation is null && typedEntity is null ? search : null);
        var rows = data.Items.Select(e =>
        {
            var url = e.Varlik switch
            {
                "Odunc" => "/staff/loans/",
                "Uye" => "/staff/members/",
                "Kitap" => "/staff/books/",
                "Personel" => "/admin/staff/",
                "Yazar" => "/staff/authors/",
                _ => null
            };
            var links = url is not null && long.TryParse(e.VarlikId, out var id) ? new[] { Link("Details", url, id) } : [];
            return new Row([Display.Date(e.Zaman), e.UserName ?? "SystemActor", AuditDetails.Label("Entity", e.Varlik, text),
                e.VarlikId, AuditDetails.Label("Action", e.Islem, text), AuditDetails.Parse(e.AyrintiJson, text)], links);
        });
        return View("Audit", new AuditPage(q, entity, operation, from, to, entities, operations,
            new(["Date", "UserName", "Entity", "EntityId", "Operation", "Details"], rows),
            new(data.Page, data.TotalPages, p => Url.Action(nameof(Audit), new { q, entity, operation, from, to, page = p })!)));
    }

    private static long? AuditDate(DateOnly? date, TimeOnly time)
    {
        if (!date.HasValue || date.Value == DateOnly.MinValue || date.Value == DateOnly.MaxValue) return null;
        var local = date.Value.ToDateTime(time);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUnixTimeSeconds();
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
    public async Task<IActionResult> Backup(CancellationToken ct)
    {
        var health = await Api.GetHealthAsync(ct);
        return EditWithContext("Backup", "/admin/server/backup", "/admin/server",
            new(["Instance", "Environment", "Date"], [Line(health.Instance, health.Environment, health.TodayIstanbul)]),
            [], "BackupNote", "Backup");
    }

    [HttpPost("server/backup")]
    public async Task<IActionResult> BackupConfirm(CancellationToken ct)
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
    public async Task<IActionResult> RestoreBackup(string fileName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return BadRequest();
        var backup = (await Api.GetBackupsAsync(ct)).FirstOrDefault(item => item.FileName == fileName);
        if (backup is null) return NotFound();
        return EditWithContext("RestoreBackup", $"/admin/server/backups/restore?fileName={Uri.EscapeDataString(backup.FileName)}",
            "/admin/server", new(["FileName", "Size", "Date"],
                [Line(backup.FileName, backup.SizeBytes, Display.Date(backup.CreatedAtUnix))]),
            [], "RestoreBackupNote", "RestoreBackup");
    }

    [HttpPost("server/backups/restore")]
    public async Task<IActionResult> RestoreBackupConfirm([FromQuery] string fileName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return Invalid();
        var res = await Api.RestoreBackupAsync(fileName, ct);
        return Result("BackupRestored", "/admin/server", ["FileName", "SafetyBackup", "Date"],
            res.RestoredFileName, res.SafetyBackupFileName, Display.Date(res.RestoredAtUnix));
    }

    private static Field Role(string current) => Select("Rol", current, Roles.Gorevli, Roles.Yonetici);
}


public sealed record AuditPage(string? Query, string? Entity, string? Operation, DateOnly? From, DateOnly? To,
    IReadOnlyList<string> Entities, IReadOnlyList<string> Operations, Table Rows, PageNavigation Pages);


public sealed class RuleEditorForm
{
    public int? MaxKitap { get; set; }
    public int? SureGun { get; set; }
    public string? GunlukCezaTl { get; set; }
    public string? BorcSiniriTl { get; set; }
    public int? KayipEsikGun { get; set; }
    public int? MaxIhtar { get; set; }
    public bool KayiptaOtomatikYasakla { get; set; }
    public bool Onayli { get; set; }
}
