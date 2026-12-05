using System.Net;
using System.Net.Http.Json;
using RafDefteri.ClientSdk;
using RafDefteri.Contracts;
using RafDefteri.Server.Infrastructure;
using Xunit;

namespace RafDefteri.Tests;

public sealed class RafDefteriIntegrationTests
{
    [Fact]
    public async Task Health_And_OpenApi_Endpoints_Work()
    {
        using var fx = new IsolatedServerFixture();
        using var sdk = fx.CreateSdkClient();
        using var raw = fx.CreateRawHttpClient();

        var health = await sdk.GetHealthAsync();
        Assert.Equal("ok", health.Status);
        Assert.Equal("1.0", health.ApiVersion);
        Assert.Equal("Europe/Istanbul", health.TimeZone);

        var openApi = await raw.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
        var openApiText = await openApi.Content.ReadAsStringAsync();
        Assert.Contains("/api/v1/loans", openApiText);

        // Verify Testing DB reset recreates AspNetUsers + domain tables + demo seed cleanly
        var resetResp = await raw.PostAsync("/api/v1/testing/reset", null);
        Assert.Equal(HttpStatusCode.OK, resetResp.StatusCode);
        var loginAfterReset = await sdk.LoginAsync("gorevli", "Gorevli123!");
        Assert.False(string.IsNullOrEmpty(loginAfterReset.AccessToken));
    }

    [Fact]
    public async Task Turkish_CaseInsensitive_Search_Works_Correctly()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");

        // "İki Şehrin Hikâyesi" with lowercase "iki şehrin" and "Hayvan Çiftliği" with "çiftliği"
        var books1 = await staff.GetBooksAsync(q: "iki şehrin");
        Assert.Contains(books1.Items, b => b.Baslik == "İki Şehrin Hikâyesi");

        var books2 = await staff.GetBooksAsync(q: "çiftliği");
        Assert.Contains(books2.Items, b => b.Baslik == "Hayvan Çiftliği");

        // "İsmail Yılmaz" with uppercase "İSMAİL" and "Şeyma Çelik" with "şeyma"
        var m1 = await staff.GetMembersAsync(q: "İSMAİL");
        Assert.Contains(m1.Items, m => m.KartNo == "U-001");

        var m2 = await staff.GetMembersAsync(q: "şeyma");
        Assert.Contains(m2.Items, m => m.KartNo == "U-002");

        // "Oğuz Atay" via author search with "oğuz"
        var authors = await staff.GetAuthorsAsync(q: "oğuz");
        Assert.Contains(authors.Items, a => a.AdSoyad == "Oğuz Atay");
    }

    [Fact]
    public async Task Role_Hierarchy_And_Immediate_Token_Revocation_Work()
    {
        using var fx = new IsolatedServerFixture();
        using var rawAnon = fx.CreateRawHttpClient();
        var anonResp = await rawAnon.GetAsync("/api/v1/loans");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);
        var anonProblem = await anonResp.Content.ReadFromJsonAsync<ApiProblemDetails>();
        Assert.Equal(ErrorCodes.Unauthorized, anonProblem?.ErrorCode);

        using var member = await fx.CreateAuthenticatedClientAsync("uye1", "Uye123!");
        var exMember = await Assert.ThrowsAsync<RafDefteriApiException>(() => member.GetLoansAsync());
        Assert.Equal(403, exMember.StatusCode);
        Assert.Equal(ErrorCodes.Forbidden, exMember.ErrorCode);

        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        var exStaffAdmin = await Assert.ThrowsAsync<RafDefteriApiException>(() => staff.GetStaffAsync());
        Assert.Equal(403, exStaffAdmin.StatusCode);

        // Admin creates a second admin, logs in as second admin, then demotes them -> old token must immediately fail!
        using var admin = await fx.CreateAuthenticatedClientAsync("admin", "Admin123!");
        var admin2 = await admin.CreateStaffAsync(new CreateStaffRequest("İkinci Yönetici", "admin2", "a2@test.local", "Pass123!", Roles.Yonetici));

        using var admin2Client = await fx.CreateAuthenticatedClientAsync("admin2", "Pass123!");
        var staffList = await admin2Client.GetStaffAsync();
        Assert.True(staffList.Count >= 3);

        // Demote admin2 to Gorevli -> SecurityStamp changes -> old token MUST fail immediately on next request!
        await admin.UpdateStaffAsync(admin2.PersonelId, new UpdateStaffRequest(admin2.AdSoyad, true, Roles.Gorevli));
        var staleEx = await Assert.ThrowsAsync<RafDefteriApiException>(() => admin2Client.GetStaffAsync());
        Assert.Equal(401, staleEx.StatusCode);

        // Last active admin cannot be deactivated or demoted
        var allStaff = await admin.GetStaffAsync();
        var primaryAdmin = allStaff.Single(s => s.UserName == "admin");
        var lastAdminEx = await Assert.ThrowsAsync<RafDefteriApiException>(() =>
            admin.UpdateStaffAsync(primaryAdmin.PersonelId, new UpdateStaffRequest(primaryAdmin.AdSoyad, false, Roles.Yonetici)));
        Assert.Equal(409, lastAdminEx.StatusCode);
        Assert.Equal(ErrorCodes.LastAdminRequired, lastAdminEx.ErrorCode);
    }

    [Fact]
    public async Task Loan_Idempotency_Limits_And_Unapproved_Rule_Work()
    {
        using var fx = new IsolatedServerFixture();
        using var admin = await fx.CreateAuthenticatedClientAsync("admin", "Admin123!");
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");

        // Create member type with unapproved rule
        var guestType = await admin.CreateMemberTypeAsync(new CreateMemberTypeRequest("Misafir"));
        await admin.UpdateRuleAsync(guestType.UyeTuruId, new UpdateRuleRequest(1, 7, 500, 1000, 30, 3, true, Onayli: false));
        var guestMember = await staff.CreateMemberAsync(new CreateMemberRequest("U-900", "Test Misafir", guestType.UyeTuruId));

        var unapprovedEx = await Assert.ThrowsAsync<RafDefteriApiException>(() =>
            staff.CreateLoanAsync(new CreateLoanRequest(Guid.NewGuid().ToString("D"), "U-900", "B-001")));
        Assert.Equal(409, unapprovedEx.StatusCode);
        Assert.Equal(ErrorCodes.RuleNotApproved, unapprovedEx.ErrorCode);

        // Valid loan + idempotent replay + conflicting requestId
        var reqId = Guid.NewGuid().ToString("D");
        var first = await staff.CreateLoanAsync(new CreateLoanRequest(reqId, "U-001", "B-001"));
        Assert.False(first.IsReplay);

        var replay = await staff.CreateLoanAsync(new CreateLoanRequest(reqId, "U-001", "B-001"));
        Assert.True(replay.IsReplay);
        Assert.Equal(first.Data.OduncId, replay.Data.OduncId);

        var conflict = await Assert.ThrowsAsync<RafDefteriApiException>(() =>
            staff.CreateLoanAsync(new CreateLoanRequest(reqId, "U-001", "B-002")));
        Assert.Equal(409, conflict.StatusCode);
        Assert.Equal(ErrorCodes.RequestIdConflict, conflict.ErrorCode);

        // Same copy cannot be loaned twice
        var dupCopy = await Assert.ThrowsAsync<RafDefteriApiException>(() =>
            staff.CreateLoanAsync(new CreateLoanRequest(Guid.NewGuid().ToString("D"), "U-002", "B-001")));
        Assert.Equal(409, dupCopy.StatusCode);
        Assert.Equal(ErrorCodes.CopyUnavailable, dupCopy.ErrorCode);
    }

    [Fact]
    public async Task Overdue_Fine_Debt_Payment_Idempotency_And_Return_Idempotency_Work()
    {
        using var fx = new IsolatedServerFixture();
        fx.Clock.SetOverride(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.FromHours(3)));

        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        using var member = await fx.CreateAuthenticatedClientAsync("uye1", "Uye123!");

        var loan = await staff.CreateLoanAsync(new CreateLoanRequest(Guid.NewGuid().ToString("D"), "U-001", "B-001"));
        Assert.Equal("2026-12-01", loan.Data.VerilisTarihi);
        Assert.Equal("2026-12-16", loan.Data.SonTeslim);

        // Advance 20 days -> 5 days overdue -> 5 * 500 = 2500 kurus
        fx.Clock.SetOverride(new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.FromHours(3)));

        // Invalid return state ('kayip') rejected
        var invalidReturn = await Assert.ThrowsAsync<RafDefteriApiException>(() =>
            staff.ReturnByBarcodeAsync(new ReturnByBarcodeRequest("B-001", FizikselDurum: PhysicalStates.Kayip)));
        Assert.Equal(400, invalidReturn.StatusCode);

        // Return by barcode with Idempotency-Key
        var returnKey = "ret-" + Guid.NewGuid().ToString("N");
        var ret1 = await staff.ReturnByBarcodeAsync(new ReturnByBarcodeRequest("B-001"), idempotencyKey: returnKey);
        Assert.False(ret1.IsReplay);
        Assert.Equal(5, ret1.Data.GecikmeGun);
        Assert.Equal(2500, ret1.Data.CezaKurus);
        Assert.NotNull(ret1.Data.BorcId);

        // Loan B-001 AGAIN to U-002, then replay the OLD returnKey -> MUST NOT close U-002's new loan!
        var newLoan = await staff.CreateLoanAsync(new CreateLoanRequest(Guid.NewGuid().ToString("D"), "U-002", "B-001"));
        var retReplay = await staff.ReturnByBarcodeAsync(new ReturnByBarcodeRequest("B-001"), idempotencyKey: returnKey);
        Assert.True(retReplay.IsReplay);
        Assert.Equal(loan.Data.OduncId, retReplay.Data.OduncId);

        var lookup = await staff.LookupCopyByBarcodeAsync("B-001");
        Assert.Equal(CopyStatuses.Oduncte, lookup.Nusha.Durum);
        Assert.Equal(newLoan.Data.OduncId, lookup.AcikOdunc?.OduncId);

        // Debt payment: partial + idempotent replay + overpayment rejected
        var debtId = ret1.Data.BorcId!.Value;
        var pay1 = await staff.CreateDebtPaymentAsync(debtId, new CreateDebtPaymentRequest("MKB-100", 1000));
        Assert.False(pay1.IsReplay);
        Assert.Equal(1500, pay1.Data.KalanKurus);

        var payReplay = await staff.CreateDebtPaymentAsync(debtId, new CreateDebtPaymentRequest("MKB-100", 1000));
        Assert.True(payReplay.IsReplay);
        Assert.Equal(pay1.Data.BorcOdemeId, payReplay.Data.BorcOdemeId);

        var overpay = await Assert.ThrowsAsync<RafDefteriApiException>(() =>
            staff.CreateDebtPaymentAsync(debtId, new CreateDebtPaymentRequest("MKB-101", 2000)));
        Assert.Equal(409, overpay.StatusCode);
        Assert.Equal(ErrorCodes.PaymentExceedsDebt, overpay.ErrorCode);

        // Member self-service sees their profile, loans, and remaining debt
        var myProfile = await member.GetMyProfileAsync();
        Assert.Equal("U-001", myProfile.KartNo);
        Assert.Equal(1500, myProfile.ToplamKalanBorcKurus);

        var myDebts = await member.GetMyDebtsAsync();
        Assert.Equal(1500, myDebts.ToplamKesinKalanKurus);
    }

    [Fact]
    public async Task Auto_Lost_Recovery_And_Dynamic_Warning_AutoBan_Work()
    {
        using var fx = new IsolatedServerFixture();
        fx.Clock.SetOverride(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(3)));

        using var admin = await fx.CreateAuthenticatedClientAsync("admin", "Admin123!");
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");

        // Loan B-003 to U-001 (due 2026-12-16, lost threshold 30 days -> 2027-01-15)
        await staff.CreateLoanAsync(new CreateLoanRequest(Guid.NewGuid().ToString("D"), "U-001", "B-003"));
        fx.Clock.SetOverride(new DateTimeOffset(2027, 1, 20, 10, 0, 0, TimeSpan.FromHours(3)));

        var lostRes = await staff.MarkOverdueLostAsync();
        Assert.Equal(1, lostRes.MarkedCount);
        Assert.Contains("B-003", lostRes.MarkedBarcodes);
        Assert.NotEmpty(lostRes.AutoBannedMemberIds);

        var memberAfterLost = await staff.GetMemberByCardAsync("U-001");
        Assert.Equal(MemberStatuses.Yasakli, memberAfterLost.Durum);

        // Book comes back later -> copy returns from 'kayip' to 'kullanilabilir' ('rafta')
        var recovered = await staff.ReturnByBarcodeAsync(new ReturnByBarcodeRequest("B-003", FizikselDurum: PhysicalStates.Kullanilabilir));
        Assert.Equal(PhysicalStates.Kullanilabilir, recovered.Data.YeniFizikselDurum);
        var copyAfter = await staff.LookupCopyByBarcodeAsync("B-003");
        Assert.Equal(CopyStatuses.Rafta, copyAfter.Nusha.Durum);

        // Dynamic Max_Ihtar lowering on U-002: give 2 warnings (limit is 3 -> still aktif), then lower limit to 2 -> auto-banned!
        var u2 = await staff.GetMemberByCardAsync("U-002");
        await staff.CreateWarningAsync(new CreateWarningRequest(u2.UyeId, null, WarningTypes.Hasar, "Sayfa kıvrılmış"));
        var w2 = await staff.CreateWarningAsync(new CreateWarningRequest(u2.UyeId, null, WarningTypes.Gecikme, "Tekrarlı gecikme"));
        Assert.Equal(MemberStatuses.Aktif, w2.UyeDurumu);

        await admin.UpdateRuleAsync(u2.UyeTuruId, new UpdateRuleRequest(3, 15, 500, 5000, 30, MaxIhtar: 2, KayiptaOtomatikYasakla: true, Onayli: true));
        var u2AfterRule = await staff.GetMemberByCardAsync("U-002");
        Assert.Equal(MemberStatuses.Yasakli, u2AfterRule.Durum);
    }

    [Fact]
    public async Task Online_Backup_And_DataDir_Isolation_Guards_Work()
    {
        using var fx = new IsolatedServerFixture();
        using var admin = await fx.CreateAuthenticatedClientAsync("admin", "Admin123!");

        var backup = await admin.CreateBackupAsync();
        Assert.EndsWith(".db", backup.FileName);
        Assert.True(backup.SizeBytes > 0);
        Assert.True(File.Exists(Path.Combine(fx.TempDataDir, "backups", backup.FileName)));

        // Second guard on the same open DataDir MUST throw (server.lock)
        var paths = new ResolvedStoragePaths(new StorageSettings { DataDir = fx.TempDataDir }, fx.TempDataDir);
        Assert.Throws<InvalidOperationException>(() =>
            DataDirGuard.Acquire(paths, new ServerSettings { Environment = "Testing" }, new BootstrapSettings(), new TestingSettings()));

        // Production-stamped directory CANNOT be opened by a Testing server even when stopped!
        var prodDir = Path.Combine(Path.GetTempPath(), "RafDefteriProdGuard", Guid.NewGuid().ToString("N"));
        try
        {
            var prodPaths = new ResolvedStoragePaths(new StorageSettings { DataDir = prodDir }, prodDir);
            using (DataDirGuard.Acquire(prodPaths, new ServerSettings { Environment = "Production", InstanceName = "prod" },
                       new BootstrapSettings { SeedDemoData = false }, new TestingSettings { AllowClockOverride = false }))
            {
                // Created & released cleanly
            }

            Assert.Throws<InvalidOperationException>(() =>
                DataDirGuard.Acquire(prodPaths, new ServerSettings { Environment = "Testing", InstanceName = "test" },
                    new BootstrapSettings(), new TestingSettings()));
        }
        finally
        {
            if (Directory.Exists(prodDir))
                Directory.Delete(prodDir, recursive: true);
        }
    }
}
