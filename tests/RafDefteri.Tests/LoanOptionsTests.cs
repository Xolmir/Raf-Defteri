// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.Json;
using RafDefteri.ClientSdk;
using RafDefteri.Contracts;
using Xunit;

namespace RafDefteri.Tests;

public sealed class LoanOptionsTests
{
    [Fact]
    public async Task Custom_Term_Is_Stored_Audited_And_Checked_On_Replay()
    {
        using var fx = new IsolatedServerFixture();
        using var admin = await fx.CreateAuthenticatedClientAsync("admin", "Admin123!");

        foreach (var days in new int?[] { 1, 36500, null })
        {
            var request = new CreateLoanRequest(Guid.NewGuid().ToString(), "U-001", "B-001", days);
            var created = await admin.CreateLoanAsync(request);
            var loan = await admin.GetLoanAsync(created.Data.OduncId);
            var expected = DateOnly.ParseExact(loan.VerilisTarihi, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                .AddDays(days ?? 15).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            Assert.Equal(expected, loan.SonTeslim);
            Assert.Equal(expected, created.Data.SonTeslim);
            var replay = await admin.CreateLoanAsync(request);
            Assert.True(replay.IsReplay);
            Assert.Equal(created.Data, replay.Data);
            foreach (var changed in new int?[] { 5, days.HasValue ? null : 15 })
            {
                var ex = await Assert.ThrowsAsync<RafDefteriApiException>(() =>
                    admin.CreateLoanAsync(request with { SureGun = changed }));
                Assert.Equal(409, ex.StatusCode);
                Assert.Equal(ErrorCodes.RequestIdConflict, ex.ErrorCode);
            }
            var logs = await admin.GetAuditLogsAsync("Odunc", loan.OduncId.ToString(), "Olustur");
            using var audit = JsonDocument.Parse(Assert.Single(logs.Items).AyrintiJson);
            Assert.Equal(days ?? 15, audit.RootElement.GetProperty("sureGun").GetInt32());
            Assert.Equal(days, audit.RootElement.GetProperty("ozelSureGun").Deserialize<int?>());
            Assert.Equal(expected, audit.RootElement.GetProperty("sonTeslim").GetString());
            await admin.ReturnLoanAsync(loan.OduncId);
        }
    }

    [Fact]
    public async Task Invalid_Terms_Are_Rejected_Before_Lending()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        foreach (var days in new[] { -1, 0, 36501 })
        {
            var ex = await Assert.ThrowsAsync<RafDefteriApiException>(() =>
                staff.CreateLoanAsync(new(Guid.NewGuid().ToString(), "U-001", "B-001", days)));
            Assert.Equal(400, ex.StatusCode);
            Assert.Equal(ErrorCodes.ValidationError, ex.ErrorCode);
        }
        Assert.Empty((await staff.GetLoansAsync(cardNumber: "U-001")).Items);
    }

    [Fact]
    public async Task Exact_Subject_Filter_Applies_Before_Count_And_Pagination()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        var page = await staff.GetLoansAsync(status: "open", konu: "DİSTOPYA", page: 2, pageSize: 1);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal("Cesur Yeni Dünya", Assert.Single(page.Items).KitapBaslik);
        Assert.Empty((await staff.GetLoansAsync(konu: "Roman")).Items);
        var result = await staff.GetLoansAsync(q: "ozgur", konu: "turk edebiyati");
        Assert.Equal("Tutunamayanlar", Assert.Single(result.Items).KitapBaslik);
        Assert.Equal("Vakıf", Assert.Single((await staff.GetLoansAsync(status: "returned", konu: "Bilim Kurgu")).Items).KitapBaslik);
    }
}
