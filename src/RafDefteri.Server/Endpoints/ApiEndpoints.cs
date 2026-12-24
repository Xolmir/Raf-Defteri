// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using RafDefteri.Contracts;
using RafDefteri.Server.Infrastructure;
using RafDefteri.Server.Security;
using RafDefteri.Server.Services;

namespace RafDefteri.Server.Endpoints;

public static class ApiEndpoints
{
    public const string PolicyAuthenticated = "Authenticated";
    public const string PolicyUye = "Uye";
    public const string PolicyGorevli = "GorevliOrAbove";
    public const string PolicyYonetici = "YoneticiOnly";

    public static void MapRafDefteriApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1");

        // ==================== 7.1 AUTH (5) ====================
        var auth = api.MapGroup("/auth").WithTags("Auth");
        auth.MapPost("/login", async (LoginRequest req, AuthService svc, CancellationToken ct) =>
            Results.Ok(await svc.LoginAsync(req, ct)));
        auth.MapPost("/refresh", async (RefreshRequest req, AuthService svc, CancellationToken ct) =>
            Results.Ok(await svc.RefreshAsync(req, ct)));
        auth.MapPost("/logout", async (ClaimsPrincipal user, AuthService svc, CancellationToken ct) =>
        {
            await svc.LogoutAsync(user.RequireAccountId(), ct);
            return Results.NoContent();
        }).RequireAuthorization(PolicyAuthenticated);
        auth.MapPost("/change-password", async (ClaimsPrincipal user, ChangePasswordRequest req, AuthService svc, CancellationToken ct) =>
        {
            await svc.ChangePasswordAsync(user.RequireAccountId(), req, ct);
            return Results.NoContent();
        }).RequireAuthorization(PolicyAuthenticated);
        auth.MapGet("/me", async (ClaimsPrincipal user, AuthService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetMeAsync(user.RequireAccountId(), ct)))
            .RequireAuthorization(PolicyAuthenticated);
        auth.MapGet("/2fa/status", async (ClaimsPrincipal user, AuthService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetTwoFactorStatusAsync(user.RequireAccountId(), ct)))
            .RequireAuthorization(PolicyAuthenticated);
        auth.MapPost("/2fa/setup", async (ClaimsPrincipal user, AuthService svc, CancellationToken ct) =>
            Results.Ok(await svc.SetupTwoFactorAsync(user.RequireAccountId(), ct)))
            .RequireAuthorization(PolicyAuthenticated);
        auth.MapPost("/2fa/enable", async (ClaimsPrincipal user, EnableTwoFactorRequest req, AuthService svc, CancellationToken ct) =>
            Results.Ok(await svc.EnableTwoFactorAsync(user.RequireAccountId(), req, ct)))
            .RequireAuthorization(PolicyAuthenticated);
        auth.MapPost("/2fa/disable", async (ClaimsPrincipal user, DisableTwoFactorRequest req, AuthService svc, CancellationToken ct) =>
            Results.Ok(await svc.DisableTwoFactorAsync(user.RequireAccountId(), req, ct)))
            .RequireAuthorization(PolicyAuthenticated);
        auth.MapPost("/2fa/recovery-codes", async (ClaimsPrincipal user, AuthService svc, CancellationToken ct) =>
            Results.Ok(await svc.RegenerateRecoveryCodesAsync(user.RequireAccountId(), ct)))
            .RequireAuthorization(PolicyAuthenticated);

        // ==================== 7.2 HEALTH & DASHBOARD (2) ====================
        api.MapGet("/health", (ServerSettings server, ILibraryClock clock) =>
            Results.Ok(new HealthDto(
                "ok",
                "1.0",
                server.InstanceName,
                server.Environment,
                clock.TimeZoneId,
                clock.UtcNow,
                clock.TodayIstanbulIso)))
            .WithTags("System");

        api.MapGet("/dashboard/summary", async (DebtWarningAdminService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetDashboardSummaryAsync(ct)))
            .RequireAuthorization(PolicyGorevli)
            .WithTags("System");

        // ==================== 7.3 CATALOG (13) ====================
        var books = api.MapGroup("/books").WithTags("Catalog");
        books.MapGet("", async (
            [FromQuery] string? q, [FromQuery] string? konu, [FromQuery] long? authorId, [FromQuery] bool? aktif,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CatalogService svc = default!, CancellationToken ct = default) =>
            Results.Ok(await svc.GetBooksAsync(q, konu, authorId, aktif, page, pageSize, ct)));
        books.MapGet("/{bookId:long}", async (long bookId, CatalogService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetBookByIdAsync(bookId, ct)));
        books.MapPost("", async (ClaimsPrincipal user, CreateBookRequest req, CatalogService svc, CancellationToken ct) =>
        {
            var created = await svc.CreateBookAsync(user.RequireAccountId(), req, ct);
            return Results.Created($"/api/v1/books/{created.KitapId}", created);
        }).RequireAuthorization(PolicyGorevli);
        books.MapPut("/{bookId:long}", async (ClaimsPrincipal user, long bookId, UpdateBookRequest req, CatalogService svc, CancellationToken ct) =>
            Results.Ok(await svc.UpdateBookAsync(user.RequireAccountId(), bookId, req, ct)))
            .RequireAuthorization(PolicyGorevli);
        books.MapPut("/{bookId:long}/summary", async (ClaimsPrincipal user, long bookId, SetBookSummaryRequest req,
            CatalogService svc, CancellationToken ct) =>
            Results.Ok(await svc.SetBookSummaryAsync(user.RequireAccountId(), bookId, req, ct)))
            .RequireAuthorization(PolicyGorevli);
        books.MapPut("/{bookId:long}/availability", async (ClaimsPrincipal user, long bookId, SetBookAvailabilityRequest req,
            CatalogService svc, CancellationToken ct) =>
        {
            await svc.SetAvailabilityAsync(user.RequireAccountId(), bookId, req, ct);
            return Results.NoContent();
        }).RequireAuthorization(PolicyGorevli);
        books.MapGet("/{bookId:long}/copies", async (long bookId, CatalogService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetBookCopiesAsync(bookId, ct)));
        books.MapPost("/{bookId:long}/copies", async (ClaimsPrincipal user, long bookId, CreateCopyRequest req, CatalogService svc, CancellationToken ct) =>
        {
            var created = await svc.CreateCopyAsync(user.RequireAccountId(), bookId, req, ct);
            return Results.Created($"/api/v1/books/{bookId}/copies", created);
        }).RequireAuthorization(PolicyGorevli);

        var copies = api.MapGroup("/copies").WithTags("Catalog");
        copies.MapPut("/{copyId:long}", async (ClaimsPrincipal user, long copyId, UpdateCopyRequest req, CatalogService svc, CancellationToken ct) =>
            Results.Ok(await svc.UpdateCopyAsync(user.RequireAccountId(), copyId, req, ct)))
            .RequireAuthorization(PolicyGorevli);
        copies.MapGet("/by-barcode/{barkod}", async (string barkod, CatalogService svc, CancellationToken ct) =>
            Results.Ok(await svc.LookupCopyByBarcodeAsync(barkod, ct)))
            .RequireAuthorization(PolicyGorevli);

        var authors = api.MapGroup("/authors").WithTags("Catalog");
        authors.MapGet("", async (
            [FromQuery] string? q, [FromQuery] bool? aktif,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CatalogService svc = default!, CancellationToken ct = default) =>
            Results.Ok(await svc.GetAuthorsAsync(q, aktif, page, pageSize, ct)));
        authors.MapGet("/{authorId:long}", async (long authorId, CatalogService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetAuthorByIdAsync(authorId, ct)));
        authors.MapPost("", async (ClaimsPrincipal user, CreateAuthorRequest req, CatalogService svc, CancellationToken ct) =>
        {
            var created = await svc.CreateAuthorAsync(user.RequireAccountId(), req, ct);
            return Results.Created($"/api/v1/authors/{created.YazarId}", created);
        }).RequireAuthorization(PolicyGorevli);
        authors.MapPut("/{authorId:long}", async (ClaimsPrincipal user, long authorId, UpdateAuthorRequest req, CatalogService svc, CancellationToken ct) =>
            Results.Ok(await svc.UpdateAuthorAsync(user.RequireAccountId(), authorId, req, ct)))
            .RequireAuthorization(PolicyGorevli);

        // ==================== 7.4 MEMBER SELF-SERVICE ====================
        var me = api.MapGroup("/me").RequireAuthorization(PolicyUye).WithTags("MemberSelfService");
        me.MapGet("", async (ClaimsPrincipal user, MemberAndRuleService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetMyProfileAsync(user.RequireAccountId(), ct)));
        me.MapGet("/loans", async (ClaimsPrincipal user, [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
            MemberAndRuleService svc = default!, CancellationToken ct = default) =>
            Results.Ok(await svc.GetMyLoansAsync(user.RequireAccountId(), status, page, pageSize, ct)));
        me.MapGet("/debts", async (ClaimsPrincipal user, [FromQuery] bool onlyUnpaid = false, MemberAndRuleService svc = default!, CancellationToken ct = default) =>
            Results.Ok(await svc.GetMyDebtsAsync(user.RequireAccountId(), onlyUnpaid, ct)));
        me.MapGet("/warnings", async (ClaimsPrincipal user, [FromQuery] bool onlyActive = true, MemberAndRuleService svc = default!, CancellationToken ct = default) =>
            Results.Ok(await svc.GetMyWarningsAsync(user.RequireAccountId(), onlyActive, ct)));
        me.MapGet("/notifications", async (ClaimsPrincipal user, MemberAndRuleService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetMyNotificationsAsync(user.RequireAccountId(), ct)));

        // ==================== 7.5 MEMBERS (7) ====================
        var members = api.MapGroup("/members").RequireAuthorization(PolicyGorevli).WithTags("Members");
        members.MapGet("", async (
            [FromQuery] string? q, [FromQuery] string? durum, [FromQuery] long? uyeTuruId,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20, MemberAndRuleService svc = default!, CancellationToken ct = default) =>
            Results.Ok(await svc.GetMembersAsync(q, durum, uyeTuruId, page, pageSize, ct)));
        members.MapGet("/{memberId:long}", async (long memberId, MemberAndRuleService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetMemberByIdAsync(memberId, ct)));
        members.MapGet("/by-card/{cardNumber}", async (string cardNumber, MemberAndRuleService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetMemberByCardAsync(cardNumber, ct)));
        members.MapPost("", async (ClaimsPrincipal user, CreateMemberRequest req, MemberAndRuleService svc, CancellationToken ct) =>
        {
            var created = await svc.CreateMemberAsync(user.RequireAccountId(), req, ct);
            return Results.Created($"/api/v1/members/{created.UyeId}", created);
        });
        members.MapPut("/{memberId:long}", async (ClaimsPrincipal user, long memberId, UpdateMemberRequest req, MemberAndRuleService svc, CancellationToken ct) =>
            Results.Ok(await svc.UpdateMemberAsync(user.RequireAccountId(), memberId, req, ct)));
        members.MapPost("/{memberId:long}/account", async (ClaimsPrincipal user, long memberId, LinkMemberAccountRequest req, MemberAndRuleService svc, CancellationToken ct) =>
        {
            var created = await svc.LinkMemberAccountAsync(user.RequireAccountId(), memberId, req, ct);
            return Results.Created($"/api/v1/members/{memberId}", created);
        });
        members.MapPost("/{memberId:long}/reset-password", async (ClaimsPrincipal user, long memberId, ResetPasswordRequest req, MemberAndRuleService svc, CancellationToken ct) =>
        {
            await svc.ResetMemberPasswordAsync(user.RequireAccountId(), memberId, req, ct);
            return Results.NoContent();
        });

        // ==================== 7.6 CIRCULATION / LOANS (5) ====================
        var loans = api.MapGroup("/loans").RequireAuthorization(PolicyGorevli).WithTags("Loans");
        loans.MapGet("", async (
            [FromQuery] string? status, [FromQuery] string? cardNumber, [FromQuery] string? barcode, [FromQuery] long? memberId, [FromQuery] string? q,
            [FromQuery] string? konu, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CirculationService svc = default!, CancellationToken ct = default) =>
            Results.Ok(await svc.GetLoansAsync(status, cardNumber, barcode, memberId, page, pageSize, ct, q, konu: konu)));
        loans.MapGet("/{loanId:long}", async (long loanId, CirculationService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetLoanAsync(loanId, ct)));
        loans.MapGet("/lost-candidates", async (CirculationService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetLostCandidatesAsync(ct)));
        loans.MapPost("/mark-lost", async (ClaimsPrincipal user, MarkLostRequest req, CirculationService svc, CancellationToken ct) =>
            Results.Ok(await svc.MarkSelectedLostAsync(user.RequireAccountId(), req, ct)));
        loans.MapPost("", async (HttpContext http, ClaimsPrincipal user, CreateLoanRequest req, CirculationService svc, CancellationToken ct) =>
        {
            var (loan, isReplay) = await svc.CreateLoanAsync(user.RequireAccountId(), req, ct);
            if (isReplay)
            {
                http.Response.Headers[ApiHeaders.IdempotentReplay] = "true";
                return Results.Ok(loan);
            }
            return Results.Created($"/api/v1/loans/{loan.OduncId}", loan);
        });
        loans.MapPut("/{loanId:long}/return", async (
            HttpContext http, ClaimsPrincipal user, long loanId, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ReturnLoanRequest? req,
            CirculationService svc, CancellationToken ct) =>
        {
            var key = http.Request.Headers[ApiHeaders.IdempotencyKey].FirstOrDefault();
            var (res, isReplay) = await svc.ReturnLoanByIdAsync(user.RequireAccountId(), loanId, req, key, ct);
            if (isReplay) http.Response.Headers[ApiHeaders.IdempotentReplay] = "true";
            return Results.Ok(res);
        });
        loans.MapPost("/return-by-barcode", async (HttpContext http, ClaimsPrincipal user, ReturnByBarcodeRequest req, CirculationService svc, CancellationToken ct) =>
        {
            var key = http.Request.Headers[ApiHeaders.IdempotencyKey].FirstOrDefault();
            var (res, isReplay) = await svc.ReturnLoanByBarcodeAsync(user.RequireAccountId(), req, key, ct);
            if (isReplay) http.Response.Headers[ApiHeaders.IdempotentReplay] = "true";
            return Results.Ok(res);
        });
        loans.MapPost("/mark-overdue-lost", async (ClaimsPrincipal user, CirculationService svc, CancellationToken ct) =>
            Results.Ok(await svc.MarkOverdueLostAsync(user.RequireAccountId(), ct)));

        // ==================== 7.7 DEBTS & PAYMENTS (2) ====================
        var debts = api.MapGroup("/debts").RequireAuthorization(PolicyGorevli).WithTags("Debts");
        debts.MapGet("", async (
            [FromQuery] long? memberId, [FromQuery] string? cardNumber, [FromQuery] string? q, [FromQuery] bool onlyUnpaid = true,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20, DebtWarningAdminService svc = default!, CancellationToken ct = default) =>
            Results.Ok(await svc.GetDebtsAsync(memberId, cardNumber, onlyUnpaid, page, pageSize, ct, q: q)));
        debts.MapGet("/{debtId:long}", async (long debtId, DebtWarningAdminService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetDebtAsync(debtId, ct)));
        debts.MapPost("/{debtId:long}/payments", async (HttpContext http, ClaimsPrincipal user, long debtId, CreateDebtPaymentRequest req, DebtWarningAdminService svc, CancellationToken ct) =>
        {
            var (res, isReplay) = await svc.CreatePaymentAsync(user.RequireAccountId(), debtId, req, ct);
            if (isReplay)
            {
                http.Response.Headers[ApiHeaders.IdempotentReplay] = "true";
                return Results.Ok(res);
            }
            return Results.Created($"/api/v1/debts/{debtId}/payments/{res.BorcOdemeId}", res);
        });

        // ==================== 7.8 WARNINGS (3) ====================
        var warnings = api.MapGroup("/warnings").RequireAuthorization(PolicyGorevli).WithTags("Warnings");
        warnings.MapGet("", async (
            [FromQuery] long? memberId, [FromQuery] string? tur, [FromQuery] string? q, [FromQuery] string? sort, [FromQuery] bool onlyActive = true,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20, DebtWarningAdminService svc = default!, CancellationToken ct = default) =>
            Results.Ok(await svc.GetWarningsAsync(memberId, tur, onlyActive, page, pageSize, ct, q, sort)));
        warnings.MapGet("/{warningId:long}", async (long warningId, DebtWarningAdminService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetWarningAsync(warningId, ct)));
        warnings.MapPost("", async (ClaimsPrincipal user, CreateWarningRequest req, DebtWarningAdminService svc, CancellationToken ct) =>
        {
            var created = await svc.CreateWarningAsync(user.RequireAccountId(), req, ct);
            return Results.Created($"/api/v1/warnings/{created.Ihtar.IhtarId}", created);
        });
        warnings.MapPut("/{warningId:long}/deactivate", async (
            ClaimsPrincipal user, long warningId, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] DeactivateWarningRequest? req,
            DebtWarningAdminService svc, CancellationToken ct) =>
            Results.Ok(await svc.DeactivateWarningAsync(user.RequireAccountId(), warningId, req, ct)));

        // ==================== 7.9 ADMIN: MEMBER TYPES, RULES, STAFF, AUDIT, BACKUP (9) ====================
        var memberTypes = api.MapGroup("/member-types").WithTags("Admin");
        memberTypes.MapGet("", async (MemberAndRuleService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetMemberTypesAsync(ct)))
            .RequireAuthorization(PolicyGorevli);
        memberTypes.MapPost("", async (ClaimsPrincipal user, CreateMemberTypeRequest req, MemberAndRuleService svc, CancellationToken ct) =>
        {
            var created = await svc.CreateMemberTypeAsync(user.RequireAccountId(), req, ct);
            return Results.Created($"/api/v1/member-types/{created.UyeTuruId}", created);
        }).RequireAuthorization(PolicyYonetici);
        memberTypes.MapPut("/{memberTypeId:long}/rule", async (ClaimsPrincipal user, long memberTypeId, UpdateRuleRequest req, MemberAndRuleService svc, CancellationToken ct) =>
            Results.Ok(await svc.UpsertRuleAsync(user.RequireAccountId(), memberTypeId, req, ct)))
            .RequireAuthorization(PolicyYonetici);

        var staff = api.MapGroup("/staff").RequireAuthorization(PolicyYonetici).WithTags("Admin");
        staff.MapGet("", async ([FromQuery] bool? aktif, DebtWarningAdminService svc, CancellationToken ct) =>
            Results.Ok(await svc.GetStaffAsync(aktif, ct)));
        staff.MapPost("", async (ClaimsPrincipal user, CreateStaffRequest req, DebtWarningAdminService svc, CancellationToken ct) =>
        {
            var created = await svc.CreateStaffAsync(user.RequireAccountId(), req, ct);
            return Results.Created($"/api/v1/staff/{created.PersonelId}", created);
        });
        staff.MapPut("/{staffId:long}", async (ClaimsPrincipal user, long staffId, UpdateStaffRequest req, DebtWarningAdminService svc, CancellationToken ct) =>
            Results.Ok(await svc.UpdateStaffAsync(user.RequireAccountId(), staffId, req, ct)));
        staff.MapPost("/{staffId:long}/reset-password", async (ClaimsPrincipal user, long staffId, ResetPasswordRequest req, DebtWarningAdminService svc, CancellationToken ct) =>
        {
            await svc.ResetStaffPasswordAsync(user.RequireAccountId(), staffId, req, ct);
            return Results.NoContent();
        });

        api.MapGet("/audit-logs", async (
            [FromQuery] string? varlik, [FromQuery] string? varlikId, [FromQuery] string? islem,
            [FromQuery] long? fromUnix, [FromQuery] long? toUnix, [FromQuery] string? search,
            [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
            DebtWarningAdminService svc = default!, CancellationToken ct = default) =>
            Results.Ok(await svc.GetAuditLogsAsync(varlik, varlikId, islem, fromUnix, toUnix, page, pageSize, ct, search)))
            .RequireAuthorization(PolicyYonetici)
            .WithTags("Admin");

        api.MapGet("/admin/backups", (DebtWarningAdminService svc) =>
            Results.Ok(svc.ListBackups()))
            .RequireAuthorization(PolicyYonetici)
            .WithTags("Admin");

        api.MapGet("/admin/backups/{fileName}", (string fileName, DebtWarningAdminService svc) =>
        {
            var path = svc.GetBackupFilePath(fileName);
            return Results.File(path, "application/octet-stream", Path.GetFileName(path));
        }).RequireAuthorization(PolicyYonetici)
            .WithTags("Admin");

        api.MapPost("/admin/backups/{fileName}/restore", async (ClaimsPrincipal user, string fileName, DebtWarningAdminService svc, CancellationToken ct) =>
            Results.Ok(await svc.RestoreBackupAsync(user.RequireAccountId(), fileName, ct)))
            .RequireAuthorization(PolicyYonetici)
            .WithTags("Admin");

        api.MapPost("/admin/backup", async (ClaimsPrincipal user, DebtWarningAdminService svc, CancellationToken ct) =>
        {
            var backup = await svc.CreateBackupAsync(user.RequireAccountId(), ct);
            return Results.Created($"/api/v1/admin/backup/{backup.FileName}", backup);
        }).RequireAuthorization(PolicyYonetici).WithTags("Admin");

        // Testing-only DB reset endpoint (strictly disabled outside Testing environment)
        api.MapPost("/testing/reset", async (IServiceProvider sp, ServerSettings server) =>
        {
            if (!string.Equals(server.Environment, "Testing", StringComparison.OrdinalIgnoreCase))
                throw ApiException.Forbidden("Bu uç yalnızca Testing ortamında etkindir.");

            await RafDefteri.Server.Data.DatabaseBootstrapper.ResetForTestingAsync(sp);
            return Results.Ok(new { status = "reset", instance = server.InstanceName });
        }).WithTags("Testing");
    }
}
