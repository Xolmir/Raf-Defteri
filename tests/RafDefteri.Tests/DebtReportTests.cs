// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Xunit;

namespace RafDefteri.Tests;

public sealed class DebtReportTests
{
    [Fact]
    public async Task SearchByReceiptHonoursMemberAndOutstandingFiltersAfterFinalPayment()
    {
        using var fixture = new IsolatedServerFixture();
        using var staff = await fixture.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        const string receipt = "mkb-demo-001";
        var partial = Assert.Single((await staff.GetDebtsAsync(q: receipt)).Items);
        Assert.True(partial.OdenenKurus > 0 && partial.KalanKurus > 0);
        Assert.Empty((await staff.GetDebtsAsync(memberId: partial.UyeId + 1, q: receipt)).Items);
        foreach (var query in new[] { partial.UyeAdSoyad, partial.KartNo, partial.KitapBaslik, partial.Barkod })
            Assert.Contains((await staff.GetDebtsAsync(q: query)).Items, d => d.BorcId == partial.BorcId);

        await staff.CreateDebtPaymentAsync(partial.BorcId, new("FINAL-DEMO", partial.KalanKurus));
        Assert.Equal(0, (await staff.GetDebtsAsync(q: receipt, onlyUnpaid: true)).TotalCount);
        var all = await staff.GetDebtsAsync(memberId: partial.UyeId, q: receipt, onlyUnpaid: false);
        Assert.Equal(1, all.TotalCount);
        var settled = Assert.Single(all.Items);
        Assert.Equal(0, settled.KalanKurus);
        Assert.Equal(settled.TutarKurus, settled.Odemeler.Sum(p => p.TutarKurus));
        Assert.Contains(settled.Odemeler, p => p.BelgeNo == "FINAL-DEMO");
    }
}
