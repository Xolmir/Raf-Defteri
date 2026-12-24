// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.Extensions.DependencyInjection;
using RafDefteri.Server.Data;
using RafDefteri.Server.Infrastructure;
using Xunit;

namespace RafDefteri.Tests;

public class PresentationDemoTests
{
    private static Task UpgradeAsync(IsolatedServerFixture fx)
    {
        var services = fx.Factory.Services;
        var settings = services.GetRequiredService<ServerSettings>();
        settings.Environment = "Development";
        settings.InstanceName = "sunum-demo";
        return DatabaseBootstrapper.InitializeAsync(services);
    }

    [Fact]
    public async Task Upgrade_Adds_Presentation_History_Once()
    {
        using var fx = new IsolatedServerFixture();
        using var member = await fx.CreateAuthenticatedClientAsync("uye1", "Uye123!");
        Assert.Empty(await member.GetMyNotificationsAsync());
        await UpgradeAsync(fx);
        await UpgradeAsync(fx);
        Assert.Equal(2, (await member.GetMyLoansAsync("open")).TotalCount);
        Assert.Equal(4, (await member.GetMyLoansAsync("returned")).TotalCount);
        var debts = await member.GetMyDebtsAsync();
        Assert.Equal(3000, debts.ToplamKesinKalanKurus);
        Assert.Equal(3, debts.Borclar.Count);
        Assert.Contains(debts.Borclar, d => d.KalanKurus == 0 && d.Odemeler.Count == 2);
        Assert.Contains(debts.Borclar, d => d.OdenenKurus == 1500 && d.KalanKurus == 1500);
        Assert.Contains(debts.Borclar, d => d.OdenenKurus == 0);
        Assert.Equal(2, (await member.GetMyWarningsAsync()).Count);
        Assert.Contains(await member.GetMyNotificationsAsync(), n => n.Tur == "yasak");
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        Assert.NotNull((await staff.GetMemberByCardAsync("U-011")).YasakBilgisi);
        Assert.Equal("pasif", (await staff.GetMemberByCardAsync("U-012")).Durum);
        Assert.Equal(13, (await staff.GetMembersAsync()).TotalCount);
        Assert.Equal(12, (await staff.GetDashboardSummaryAsync()).ActiveLoans);
    }

    [Fact]
    public async Task Upgrade_Requires_An_Existing_Demo_Seed_Marker()
    {
        using var fx = new IsolatedServerFixture();
        var db = fx.Factory.Services.GetRequiredService<SqliteDb>();
        await db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using var removeMarker = conn.CreateSql("DELETE FROM Islem_Kaydi WHERE Varlik_Id = 'demo-seed';");
            await removeMarker.ExecuteNonQueryAsync();
        });
        await UpgradeAsync(fx);
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        Assert.Equal(10, (await staff.GetMembersAsync()).TotalCount);
        Assert.Equal(8, (await staff.GetDashboardSummaryAsync()).ActiveLoans);
    }

    [Fact]
    public async Task Upgrade_Preserves_Existing_Cards_And_Copies()
    {
        using var fx = new IsolatedServerFixture();
        var db = fx.Factory.Services.GetRequiredService<SqliteDb>();
        await db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using var update = conn.CreateSql("""
                INSERT INTO Uye (Kart_No, Uye_Turu_Id, Ad_Soyad) VALUES ('U-011', 1, 'Önceki Üye');
                UPDATE Nusha SET Fiziksel_Durum = 'hasarli' WHERE Barkod = 'B-064';
                """);
            await update.ExecuteNonQueryAsync();
        });
        await UpgradeAsync(fx);
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        var original = await staff.GetMemberByCardAsync("U-011");
        Assert.Equal("Önceki Üye", original.AdSoyad);
        Assert.Equal("aktif", original.Durum);
        Assert.Equal(0, original.AktifIhtarSayisi);
        Assert.Equal(1, (await staff.GetMemberByCardAsync("U-001")).AktifOduncSayisi);
    }
}
