// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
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

        // "İsmail Efe Telli" with uppercase "İSMAİL" and "Şeyma Çelik" with "şeyma"
        var m1 = await staff.GetMembersAsync(q: "İSMAİL");
        Assert.Contains(m1.Items, m => m.KartNo == "U-008");

        var m2 = await staff.GetMembersAsync(q: "şeyma");
        Assert.Contains(m2.Items, m => m.KartNo == "U-002");

        var ascii = await staff.GetBooksAsync(q: "suc ve ceza");
        Assert.Contains(ascii.Items, book => book.Baslik == "Suç ve Ceza");

        // "Oğuz Atay" via author search with "oğuz"
        var authors = await staff.GetAuthorsAsync(q: "oğuz");
        Assert.Contains(authors.Items, a => a.AdSoyad == "Oğuz Atay");
    }

    [Fact]
    public async Task Catalog_Matches_Exact_Text_Barcodes_And_Returns_The_Matching_Shelf()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        var book = await staff.CreateBookAsync(new("Raf denemesi", null, null, null, null, null, [1]));
        Assert.Null(Assert.Single((await staff.GetBooksAsync(q: book.Baslik)).Items).RafNo);
        await staff.CreateCopyAsync(book.KitapId, new("0043210", "F-01", PhysicalStates.Hasarli));
        await staff.CreateCopyAsync(book.KitapId, new("0043211", "F-02"));
        Assert.Equal("F-02", Assert.Single((await staff.GetBooksAsync(q: book.Baslik)).Items).RafNo);
        var result = await staff.GetBooksAsync(q: "0043210", aktif: true);
        Assert.Equal(1, result.TotalCount);
        var match = Assert.Single(result.Items);
        Assert.Equal(book.KitapId, match.KitapId);
        Assert.Equal("F-01", match.RafNo);
        Assert.Empty((await staff.GetBooksAsync(q: "43210")).Items);
        Assert.Equal("Suç ve Ceza", Assert.Single((await staff.GetBooksAsync(q: "B-001")).Items).Baslik);
    }

    [Fact]
    public async Task Public_Author_Count_Excludes_Inactive_Books()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        var book = Assert.Single((await staff.GetBooksAsync(q: "Hayvan Çiftliği")).Items);
        await staff.SetBookAvailabilityAsync(book.KitapId, new(false));
        var active = Assert.Single((await staff.GetAuthorsAsync(q: "George Orwell", aktif: true)).Items);
        var all = Assert.Single((await staff.GetAuthorsAsync(q: "George Orwell")).Items);
        Assert.Equal(1, active.KitapSayisi);
        Assert.Equal(2, all.KitapSayisi);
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
    public async Task Warnings_Search_And_Sort_Before_Paging()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        var member = await staff.GetMemberByCardAsync("U-002");
        var otherLoan = await staff.CreateLoanAsync(new(Guid.NewGuid().ToString("D"), "U-001", "B-001"));
        var mismatch = await Assert.ThrowsAsync<RafDefteriApiException>(() => staff.CreateWarningAsync(
            new(member.UyeId, otherLoan.Data.OduncId, WarningTypes.Hasar, "Yanlış üye")));
        Assert.Equal(400, mismatch.StatusCode);
        var first = await staff.CreateWarningAsync(new(member.UyeId, null, WarningTypes.Hasar, "Çizilmiş sayfa"));
        var last = await staff.CreateWarningAsync(new(member.UyeId, null, WarningTypes.Gecikme, "Geç kalan kitap"));
        var page = await staff.GetWarningsAsync(q: "U-002", pageSize: 1, sort: "oldest");
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(first.Ihtar.IhtarId, Assert.Single(page.Items).IhtarId);
        Assert.Equal(last.Ihtar.IhtarId, Assert.Single((await staff.GetWarningsAsync(q: member.AdSoyad, pageSize: 1)).Items).IhtarId);
        Assert.Single((await staff.GetWarningsAsync(q: "ÇİZİLMİŞ")).Items);
        Assert.Empty((await staff.GetWarningsAsync(q: "ÇİZİLMİŞ", tur: WarningTypes.Gecikme)).Items);
        await staff.DeactivateWarningAsync(first.Ihtar.IhtarId);
        Assert.Empty((await staff.GetWarningsAsync(q: "ÇİZİLMİŞ")).Items);
        Assert.Single((await staff.GetWarningsAsync(q: "ÇİZİLMİŞ", onlyActive: false)).Items);
    }

    [Fact]
    public async Task Member_Notifications_Show_Only_Their_Warnings_And_Automatic_Ban()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        using var member = await fx.CreateAuthenticatedClientAsync("uye1", "Uye123!");
        using var anonymous = fx.CreateRawHttpClient();

        var denied = await anonymous.GetAsync("/api/v1/me/notifications");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.Empty(await member.GetMyNotificationsAsync());

        var profile = await member.GetMyProfileAsync();
        var otherMember = await staff.GetMemberByCardAsync("U-002");
        await staff.CreateWarningAsync(new(otherMember.UyeId, null, WarningTypes.Diger, "Başka üyenin ihtarı"));
        var inactive = await staff.CreateWarningAsync(new(profile.UyeId, null, WarningTypes.Hasar, "Kapatılacak ihtar"));
        await staff.DeactivateWarningAsync(inactive.Ihtar.IhtarId);

        await staff.CreateWarningAsync(new(profile.UyeId, null, WarningTypes.Hasar, "Birinci aktif ihtar"));
        var second = await staff.CreateWarningAsync(new(profile.UyeId, null, WarningTypes.Gecikme, "İkinci aktif ihtar"));
        Assert.Equal(2, second.AktifIhtarSayisi);
        Assert.Equal(MemberStatuses.Aktif, second.UyeDurumu);

        var third = await staff.CreateWarningAsync(new(profile.UyeId, null, WarningTypes.Diger, "Üçüncü aktif ihtar"));
        Assert.True(third.OtomatikYasaklandi);
        Assert.Equal(MemberStatuses.Yasakli, (await member.GetMyProfileAsync()).Durum);

        var alerts = await member.GetMyNotificationsAsync();
        var suspension = Assert.Single(alerts, item => item.Tur == "yasak");
        Assert.Equal("MaxIhtarAsildi", suspension.Aciklama);
        Assert.Equal(4, alerts.Count(item => item.Tur == "ihtar"));
        Assert.Contains(alerts, item => item.Aciklama == "Üçüncü aktif ihtar");
        Assert.DoesNotContain(alerts, item => item.Aciklama == "Başka üyenin ihtarı");

        var target = await staff.GetMemberAsync(profile.UyeId);
        await staff.DeactivateWarningAsync(third.Ihtar.IhtarId);
        await staff.UpdateMemberAsync(target.UyeId, new(target.AdSoyad, target.UyeTuruId, MemberStatuses.Aktif));
        var manualBan = new UpdateMemberRequest(target.AdSoyad, target.UyeTuruId, MemberStatuses.Yasakli);
        await staff.UpdateMemberAsync(target.UyeId, manualBan);
        await staff.UpdateMemberAsync(target.UyeId, manualBan);
        Assert.Single(await member.GetMyNotificationsAsync(), item => item.Tur == "yasak" && item.Aciklama == "GorevliKarari");
    }

    [Fact]
    public async Task Changing_Member_Type_Applies_The_New_Warning_Limit()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        using var member = await fx.CreateAuthenticatedClientAsync("uye1", "Uye123!");

        var student = await staff.GetMemberByCardAsync("U-001");
        var academic = await staff.GetMemberByCardAsync("U-009");
        await staff.UpdateMemberAsync(student.UyeId, new(student.AdSoyad, academic.UyeTuruId, MemberStatuses.Aktif));

        for (var i = 1; i <= 3; i++)
        {
            var result = await staff.CreateWarningAsync(new(student.UyeId, null, WarningTypes.Diger, $"İhtar {i}"));
            Assert.Equal(MemberStatuses.Aktif, result.UyeDurumu);
        }

        var moved = await staff.UpdateMemberAsync(student.UyeId, new(student.AdSoyad, student.UyeTuruId, MemberStatuses.Aktif));
        Assert.Equal(MemberStatuses.Yasakli, moved.Durum);
        Assert.Equal("MaxIhtarAsildi", Assert.Single(await member.GetMyNotificationsAsync(), item => item.Tur == "yasak").Aciklama);
    }

    [Fact]
    public async Task Selected_Lost_Loans_Use_Due_Date_And_Report_The_Actual_Member()
    {
        using var fx = new IsolatedServerFixture();
        fx.Clock.SetOverride(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.FromHours(3)));
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");

        var overdue = (await staff.CreateLoanAsync(new(Guid.NewGuid().ToString(), "U-001", "B-001"))).Data;
        fx.Clock.SetOverride(new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.FromHours(3)));
        var dueToday = (await staff.CreateLoanAsync(new(Guid.NewGuid().ToString(), "U-002", "B-002"))).Data;
        fx.Clock.SetOverride(new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.FromHours(3)));

        Assert.Equal(0, (await staff.MarkOverdueLostAsync()).MarkedCount);
        var candidates = await staff.GetLostCandidatesAsync();
        Assert.Contains(candidates, candidate => candidate.OduncId == overdue.OduncId);
        Assert.DoesNotContain(candidates, candidate => candidate.OduncId == dueToday.OduncId);

        var result = await staff.MarkLostAsync(new([overdue.OduncId, dueToday.OduncId]));
        var marked = Assert.Single(result.Loans);
        Assert.Equal("U-001", marked.KartNo);
        Assert.Equal(overdue.UyeId, Assert.Single(result.AutoBannedMemberIds));
        var banned = await staff.GetMemberByCardAsync("U-001");
        Assert.Equal("KayipKitap", banned.YasakBilgisi?.Neden);
        Assert.Equal(overdue.OduncId, banned.YasakBilgisi?.OduncId);
        Assert.Equal(0, (await staff.MarkLostAsync(new([overdue.OduncId]))).MarkedCount);
        Assert.Equal(PhysicalStates.Kullanilabilir, (await staff.GetLoanAsync(dueToday.OduncId)).FizikselDurum);
    }

    [Fact]
    public async Task Returning_An_Old_Loan_By_Id_Cannot_Close_A_New_Loan_Of_The_Copy()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        var first = (await staff.CreateLoanAsync(new(Guid.NewGuid().ToString(), "U-001", "B-001"))).Data;
        await staff.ReturnLoanAsync(first.OduncId);
        var next = (await staff.CreateLoanAsync(new(Guid.NewGuid().ToString(), "U-002", "B-001"))).Data;

        var error = await Assert.ThrowsAsync<RafDefteriApiException>(() => staff.ReturnLoanAsync(first.OduncId));
        Assert.Equal(ErrorCodes.LoanAlreadyReturned, error.ErrorCode);
        var receipt = await staff.GetLoanAsync(first.OduncId);
        Assert.Equal(first.KitapBaslik, receipt.KitapBaslik);
        Assert.Equal("U-001", receipt.KartNo);
        Assert.NotNull(receipt.IadeAlanAdSoyad);
        Assert.Equal(PhysicalStates.Kullanilabilir, receipt.IadeFizikselDurum);
        Assert.Null((await staff.GetLoanAsync(next.OduncId)).IadeZamani);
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

        // List, download, and restore from backup (verifying state actually rolls back!)
        var backups = await admin.GetBackupsAsync();
        Assert.Contains(backups, b => b.FileName == backup.FileName);

        var downloaded = await admin.DownloadBackupAsync(backup.FileName);
        Assert.Equal(backup.SizeBytes, downloaded.Length);

        var createdAfterBackup = await admin.CreateAuthorAsync(new CreateAuthorRequest("Yedek Sonrası Geçici Yazar"));
        var foundBeforeRestore = await admin.GetAuthorsAsync(q: "Geçici Yazar");
        Assert.Contains(foundBeforeRestore.Items, a => a.YazarId == createdAfterBackup.YazarId);

        var restored = await admin.RestoreBackupAsync(backup.FileName);
        Assert.Equal(backup.FileName, restored.RestoredFileName);
        Assert.StartsWith("pre-restore-", restored.SafetyBackupFileName);

        var foundAfterRestore = await admin.GetAuthorsAsync(q: "Geçici Yazar");
        Assert.DoesNotContain(foundAfterRestore.Items, a => a.YazarId == createdAfterBackup.YazarId);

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

    [Fact]
    public async Task Book_BaskiYili_And_Diversified_Demo_Seed_Work()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");

        var books1984 = await staff.GetBooksAsync(q: "1984");
        var book1984 = Assert.Single(books1984.Items, b => b.Baslik == "1984");
        Assert.Equal(1949, book1984.YayinYili);
        Assert.Equal(2023, book1984.BaskiYili);
        Assert.Equal(4, book1984.ToplamNusha);
        Assert.Equal(3, book1984.RaftakiNusha);

        var summary = await staff.GetDashboardSummaryAsync();
        Assert.Equal(50, summary.TotalBooks);
        Assert.True(summary.TotalCopies > 100);
        Assert.Equal(8, summary.ActiveLoans);
        Assert.True(summary.OverdueLoans >= 2);
        Assert.Equal(1, summary.LostCopies);
        Assert.Equal(3000, summary.UnpaidDebtTotalKurus);
        Assert.Equal(2, summary.ActiveWarnings);

        var created = await staff.CreateBookAsync(new CreateBookRequest(
            "Test Baskı Kitabı", null, "4. Baskı", 1960, 2024, "Deneme", [1]));
        Assert.Equal(1960, created.YayinYili);
        Assert.Equal(2024, created.BaskiYili);

        var updated = await staff.UpdateBookAsync(created.KitapId, new UpdateBookRequest(
            "Test Baskı Kitabı", null, "5. Baskı", 1960, 2025, "Deneme", true, [1]));
        Assert.Equal(2025, updated.BaskiYili);
    }

    [Fact]
    public async Task TwoFactor_Totp_Setup_Login_RecoveryCode_And_Disable_Work()
    {
        using var fx = new IsolatedServerFixture();
        using var member = await fx.CreateAuthenticatedClientAsync("uye1", "Uye123!");

        var status0 = await member.GetTwoFactorStatusAsync();
        Assert.False(status0.Enabled);

        var setup = await member.SetupTwoFactorAsync();
        Assert.False(string.IsNullOrWhiteSpace(setup.SharedKey));
        Assert.Contains("otpauth://totp/", setup.AuthenticatorUri);

        // Invalid code rejected
        var badEnable = await Assert.ThrowsAsync<RafDefteriApiException>(() => member.EnableTwoFactorAsync("000000"));
        Assert.Equal(400, badEnable.StatusCode);
        Assert.Equal(ErrorCodes.InvalidTwoFactorCode, badEnable.ErrorCode);

        // Valid RFC 6238 TOTP code enables 2FA and returns 8 recovery codes
        var totpCode = ComputeTotp(setup.SharedKey);
        var enabled = await member.EnableTwoFactorAsync(totpCode);
        Assert.Equal(8, enabled.RecoveryCodes.Count);

        var status1 = await member.GetTwoFactorStatusAsync();
        Assert.True(status1.Enabled);
        Assert.Equal(8, status1.RecoveryCodesLeft);

        // Login without 2FA code MUST fail with TWO_FACTOR_REQUIRED
        using var freshClient = fx.CreateSdkClient();
        var req2fa = await Assert.ThrowsAsync<RafDefteriApiException>(() => freshClient.LoginAsync("uye1", "Uye123!"));
        Assert.Equal(401, req2fa.StatusCode);
        Assert.Equal(ErrorCodes.TwoFactorRequired, req2fa.ErrorCode);

        // Login with valid TOTP succeeds
        var loginTotp = await freshClient.LoginAsync("uye1", "Uye123!", twoFactorCode: ComputeTotp(setup.SharedKey));
        Assert.False(string.IsNullOrEmpty(loginTotp.AccessToken));

        // Login with one-time recovery code succeeds and burns that code
        var firstRecovery = enabled.RecoveryCodes[0];
        using var recoveryClient = fx.CreateSdkClient();
        var loginRec = await recoveryClient.LoginAsync("uye1", "Uye123!", twoFactorCode: null, recoveryCode: firstRecovery);
        Assert.False(string.IsNullOrEmpty(loginRec.AccessToken));

        var status2 = await recoveryClient.GetTwoFactorStatusAsync();
        Assert.Equal(7, status2.RecoveryCodesLeft);

        // Reusing the same recovery code fails
        using var replayClient = fx.CreateSdkClient();
        var replayEx = await Assert.ThrowsAsync<RafDefteriApiException>(() =>
            replayClient.LoginAsync("uye1", "Uye123!", twoFactorCode: null, recoveryCode: firstRecovery));
        Assert.Equal(401, replayEx.StatusCode);
        Assert.Equal(ErrorCodes.InvalidTwoFactorCode, replayEx.ErrorCode);

        // Disable 2FA and confirm normal password-only login works again
        await recoveryClient.DisableTwoFactorAsync("Uye123!");
        var status3 = await recoveryClient.GetTwoFactorStatusAsync();
        Assert.False(status3.Enabled);

        using var normalClient = fx.CreateSdkClient();
        var loginNormal = await normalClient.LoginAsync("uye1", "Uye123!");
        Assert.False(string.IsNullOrEmpty(loginNormal.AccessToken));
    }

    [Fact]
    public async Task Defensive_Input_Parameterization_And_Path_Guards_Work()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        using var admin = await fx.CreateAuthenticatedClientAsync("admin", "Admin123!");

        // Special SQL metacharacters in search inputs must be treated as plain text literals
        var specialInput = "' OR 1=1; --";
        var books = await staff.GetBooksAsync(q: specialInput);
        Assert.Empty(books.Items);

        var authors = await staff.GetAuthorsAsync(q: specialInput);
        Assert.Empty(authors.Items);

        var members = await staff.GetMembersAsync(q: specialInput);
        Assert.Empty(members.Items);

        // Catalog must remain completely intact (all 50 books still present)
        var allBooks = await staff.GetBooksAsync(page: 1, pageSize: 10);
        Assert.Equal(50, allBooks.TotalCount);

        // Non-admin role cannot list or restore backups
        var staffBackupEx = await Assert.ThrowsAsync<RafDefteriApiException>(() => staff.GetBackupsAsync());
        Assert.Equal(403, staffBackupEx.StatusCode);

        // Path traversal / invalid backup filenames must be rejected cleanly
        var badRestore1 = await Assert.ThrowsAsync<RafDefteriApiException>(() => admin.RestoreBackupAsync("..kutuphane.db"));
        Assert.Equal(400, badRestore1.StatusCode);

        var badRestore2 = await Assert.ThrowsAsync<RafDefteriApiException>(() => admin.RestoreBackupAsync("notes.txt"));
        Assert.Equal(400, badRestore2.StatusCode);

        var missingRestore = await Assert.ThrowsAsync<RafDefteriApiException>(() => admin.RestoreBackupAsync("nonexistent.db"));
        Assert.Equal(404, missingRestore.StatusCode);
    }

    private static string ComputeTotp(string base32Secret)
    {
        var key = Base32Decode(base32Secret);
        var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var counterBytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian)
            Array.Reverse(counterBytes);

        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(counterBytes);
        var offset = hash[^1] & 0x0F;
        var binary =
            ((hash[offset] & 0x7F) << 24) |
            ((hash[offset + 1] & 0xFF) << 16) |
            ((hash[offset + 2] & 0xFF) << 8) |
            (hash[offset + 3] & 0xFF);
        return (binary % 1_000_000).ToString("D6");
    }

    private static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var cleaned = input.Trim().Replace(" ", string.Empty).Replace("-", string.Empty).ToUpperInvariant();
        var output = new List<byte>();
        int buffer = 0, bitsLeft = 0;
        foreach (var ch in cleaned)
        {
            if (ch == '=') break;
            var val = alphabet.IndexOf(ch);
            if (val < 0) continue;
            buffer = (buffer << 5) | val;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                bitsLeft -= 8;
                output.Add((byte)((buffer >> bitsLeft) & 0xFF));
            }
        }
        return output.ToArray();
    }
}
