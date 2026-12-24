// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using RafDefteri.ClientSdk;
using RafDefteri.Server.Data;
using Xunit;

namespace RafDefteri.Tests;

public sealed class BookSummaryTests
{
    [Fact]
    public async Task Only_Staff_Can_Set_Or_Clear_A_Public_Summary()
    {
        using var fx = new IsolatedServerFixture();
        using var guest = fx.CreateSdkClient();
        using var member = await fx.CreateAuthenticatedClientAsync("uye1", "Uye123!");
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        using var admin = await fx.CreateAuthenticatedClientAsync("admin", "Admin123!");
        const string text = "Petersburg’da bir öğrenci.\nBir karar ve sonuçları.";
        Assert.Null((await guest.GetBookAsync(1)).Ozet);
        var anonymous = await Assert.ThrowsAsync<RafDefteriApiException>(() => guest.SetBookSummaryAsync(1, new(text)));
        Assert.Equal(401, anonymous.StatusCode);

        var saved = await staff.SetBookSummaryAsync(1, new($"  {text}  "));
        Assert.Equal(text, saved.Ozet);
        var forbidden = await Assert.ThrowsAsync<RafDefteriApiException>(() => member.SetBookSummaryAsync(1, new(null)));
        Assert.Equal(403, forbidden.StatusCode);
        Assert.Equal(text, (await guest.GetBookAsync(1)).Ozet);

        await staff.SetBookSummaryAsync(1, new(text));
        var log = Assert.Single((await admin.GetAuditLogsAsync("Kitap", "1", "Guncelle")).Items);
        Assert.Equal("gorevli", log.UserName);
        using var audit = JsonDocument.Parse(log.AyrintiJson);
        Assert.False(audit.RootElement.GetProperty("ozetSilindi").GetBoolean());
        Assert.Equal(text.Length, audit.RootElement.GetProperty("ozetUzunlugu").GetInt32());

        var edited = await staff.UpdateBookAsync(1, new(saved.Baslik, saved.Isbn, "25. Baskı", saved.YayinYili,
            saved.BaskiYili, saved.Konu, true, saved.Yazarlar.Select(a => a.YazarId).ToArray()));
        Assert.Equal(text, edited.Ozet);
        Assert.Equal(text, (await guest.GetBookAsync(1)).Ozet);
        Assert.Null((await admin.SetBookSummaryAsync(1, new(null))).Ozet);
        Assert.Null((await guest.GetBookAsync(1)).Ozet);
    }

    [Fact]
    public async Task Summary_Length_And_Missing_Book_Are_Validated()
    {
        using var fx = new IsolatedServerFixture();
        using var staff = await fx.CreateAuthenticatedClientAsync("gorevli", "Gorevli123!");
        Assert.Equal("Ş", (await staff.SetBookSummaryAsync(1, new("Ş"))).Ozet);
        string limit = new('ğ', 2500);
        Assert.Equal(limit, (await staff.SetBookSummaryAsync(1, new(limit))).Ozet);
        foreach (var invalid in new[] { "", " \r\n ", limit+"ç", "a\0b" })
        {
            var error = await Assert.ThrowsAsync<RafDefteriApiException>(() => staff.SetBookSummaryAsync(1, new(invalid)));
            Assert.Equal(400, error.StatusCode);
        }
        Assert.Equal(limit, (await staff.GetBookAsync(1)).Ozet);
        var missing = await Assert.ThrowsAsync<RafDefteriApiException>(() => staff.SetBookSummaryAsync(99999, new(null)));
        Assert.Equal(404, missing.StatusCode);
    }

    [Fact]
    public async Task Upgrade_And_Restore_Preserve_Existing_Books_And_Summary_Data()
    {
        using var fx = new IsolatedServerFixture();
        using var admin = await fx.CreateAuthenticatedClientAsync("admin", "Admin123!");
        var db = fx.Factory.Services.GetRequiredService<SqliteDb>();
        var original = await admin.GetBookAsync(1);
        await db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using var oldSchema = conn.CreateSql("ALTER TABLE Kitap DROP COLUMN Ozet;");
            await oldSchema.ExecuteNonQueryAsync();
        });
        var legacy = await admin.CreateBackupAsync();
        await DatabaseBootstrapper.InitializeAsync(fx.Factory.Services);
        await DatabaseBootstrapper.InitializeAsync(fx.Factory.Services);
        Assert.Equal(original.Baslik, (await admin.GetBookAsync(1)).Baslik);
        await admin.SetBookSummaryAsync(1, new("Özet metni"));
        var current = await admin.CreateBackupAsync();
        await admin.RestoreBackupAsync(legacy.FileName);
        var restored = await admin.GetBookAsync(1);
        Assert.Null(restored.Ozet);
        Assert.Equal(original.Isbn, restored.Isbn);
        Assert.Equal(original.ToplamNusha, restored.ToplamNusha);
        await admin.SetBookSummaryAsync(1, new("İkinci metin"));
        await admin.RestoreBackupAsync(current.FileName);
        Assert.Equal("Özet metni", (await admin.GetBookAsync(1)).Ozet);

        var path = db.ResolveBackupFilePath(legacy.FileName);
        await using (var backup = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            await backup.OpenAsync();
            await using var incompatible = backup.CreateSql("ALTER TABLE Kitap ADD COLUMN Ozet INTEGER;");
            await incompatible.ExecuteNonQueryAsync();
        }
        var error = await Assert.ThrowsAsync<RafDefteriApiException>(() => admin.RestoreBackupAsync(legacy.FileName));
        Assert.Equal(400, error.StatusCode);
        Assert.Equal("Özet metni", (await admin.GetBookAsync(1)).Ozet);
    }
}
