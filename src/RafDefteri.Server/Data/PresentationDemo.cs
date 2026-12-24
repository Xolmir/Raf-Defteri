// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Globalization;
using RafDefteri.Server.Infrastructure;

namespace RafDefteri.Server.Data;

/// <summary>Append the presentation scenarios once, including on older demo installations.</summary>
internal static class PresentationDemo
{
    private const string Version = "demo-circulation-v2";

    public static Task ApplyAsync(SqliteDb db, ILibraryClock clock) => db.ExecuteWriteAsync(async (conn, _) =>
    {
        // The seed audit and the completion marker are checked inside the same write transaction.
        await using var check = conn.CreateSql("""
            SELECT P.Personel_Id, P.Hesap_Id FROM Personel P JOIN AspNetUsers A ON A.Id = P.Hesap_Id
            WHERE A.UserName = 'gorevli'
              AND EXISTS (SELECT 1 FROM Islem_Kaydi WHERE Varlik = 'Sistem' AND Varlik_Id = 'demo-seed')
              AND NOT EXISTS (SELECT 1 FROM Islem_Kaydi WHERE Varlik = 'Sistem' AND Varlik_Id = @version)
              AND EXISTS (SELECT 1 FROM Uye_Turu WHERE Uye_Turu_Id = 1 AND Ad = 'Öğrenci')
              AND EXISTS (SELECT 1 FROM Kural WHERE Kural_Id = 1 AND Uye_Turu_Id = 1);
            """).Param("@version", Version);
        long staff;
        string account;
        await using (var reader = await check.ExecuteReaderAsync())
        {
            if (!await reader.ReadAsync()) return;
            staff = reader.GetInt64(0);
            account = reader.GetString(1);
        }

        var now = clock.UtcNowUnix;
        var today = clock.TodayIstanbul;
        long Ago(int days) => now - days * 86400L;
        string Date(int days) => today.AddDays(-days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        async Task<long?> AddMember(string card, string name, string status)
        {
            await using var insert = conn.CreateSql("""
                INSERT INTO Uye (Uye_Turu_Id, Kart_No, Ad_Soyad, Durum) VALUES (1, @card, @name, @status)
                ON CONFLICT(Kart_No) DO NOTHING RETURNING Uye_Id;
                """).Param("@card", card).Param("@name", name).Param("@status", status);
            var id = (long?)await insert.ExecuteScalarAsync();
            if (id.HasValue)
                await DatabaseBootstrapper.WriteAuditAsync(conn, account, "Uye", id.Value.ToString(), "Olustur",
                    Ago(140), new { kartNo = card, adSoyad = name });
            return id;
        }

        async Task<long?> Loan(long member, string barcode, int start, int? returned, params int[] payments)
        {
            // Leave previously used or modified copies alone. Original student loans had a 15-day term.
            await using var loan = conn.CreateSql("""
                INSERT INTO Odunc (Istek_Id, Uye_Id, Nusha_Id, Kural_Id, Veren_Id, Iade_Alan_Id,
                                   Verilis_Zamani, Verilis_Tarihi, Son_Teslim, Iade_Zamani, Gunluk_Ceza_Kurus)
                SELECT @request, @member, N.Nusha_Id, 1, @staff, @receiver, @start, @date, @due, @end, 500
                FROM Nusha N JOIN Kitap K ON N.Kitap_Id = K.Kitap_Id
                WHERE N.Barkod = @barcode AND N.Fiziksel_Durum = 'kullanilabilir' AND K.Aktif = 1
                  AND NOT EXISTS (SELECT 1 FROM Odunc WHERE Nusha_Id = N.Nusha_Id)
                  AND (@end IS NOT NULL OR (SELECT COUNT(*) FROM Odunc WHERE Uye_Id = @member AND Iade_Zamani IS NULL)
                      < (SELECT Max_Kitap FROM Kural WHERE Kural_Id = 1))
                RETURNING Odunc_Id;
                """).Param("@request", Guid.NewGuid().ToString()).Param("@member", member)
                .Param("@staff", staff).Param("@receiver", returned.HasValue ? staff : null)
                .Param("@start", Ago(start)).Param("@date", Date(start)).Param("@due", Date(start - 15))
                .Param("@end", returned.HasValue ? Ago(returned.Value) : null).Param("@barcode", barcode);
            var id = (long?)await loan.ExecuteScalarAsync();
            if (id is null || returned is null || start - returned <= 15) return id;

            var when = Ago(returned.Value);
            await using var debt = conn.CreateSql("""
                INSERT INTO Borc (Odunc_Id, Tutar_Kurus, Kesinlesme_Zamani)
                VALUES (@loan, @fine, @time) RETURNING Borc_Id;
                """).Param("@loan", id).Param("@fine", (start - 15 - returned.Value) * 500).Param("@time", when);
            var debtId = (long)(await debt.ExecuteScalarAsync())!;
            for (int i = 0; i < payments.Length; i++)
            {
                await using var payment = conn.CreateSql("""
                    INSERT INTO Borc_Odeme (Borc_Id, Personel_Id, Belge_No, Tutar_Kurus, Kayit_Zamani)
                    VALUES (@debt, @staff, @receipt, @amount, @time);
                    """).Param("@debt", debtId).Param("@staff", staff)
                    .Param("@receipt", $"DEMO-{debtId:D4}-{i+1}-{Guid.NewGuid().ToString("N")[..6]}")
                    .Param("@amount", payments[i]).Param("@time", when + 3600 + i * 86400L);
                await payment.ExecuteNonQueryAsync();
            }
            return id;
        }

        async Task Warn(long member, long? loan, string type, string message, int days, bool active = true)
        {
            await using var insert = conn.CreateSql("""
                INSERT INTO Ihtar (Uye_Id, Odunc_Id, Personel_Id, Tur, Aciklama, Zaman, Aktif)
                VALUES (@member, @loan, @staff, @type, @message, @time, @active);
                """).Param("@member", member).Param("@loan", loan).Param("@staff", staff)
                .Param("@type", type).Param("@message", message).Param("@time", Ago(days)).Param("@active", active);
            await insert.ExecuteNonQueryAsync();
        }

        await using var profile = conn.CreateSql("""
            SELECT U.Uye_Id FROM Uye U JOIN AspNetUsers A ON A.Id = U.Hesap_Id
            WHERE U.Kart_No = 'U-001' AND A.UserName = 'uye1' AND U.Uye_Turu_Id = 1 AND U.Durum = 'aktif'
              AND NOT EXISTS (SELECT 1 FROM Ihtar WHERE Uye_Id = U.Uye_Id)
              AND NOT EXISTS (SELECT 1 FROM Islem_Kaydi WHERE Varlik = 'Uye' AND Varlik_Id = CAST(U.Uye_Id AS TEXT));
            """);
        if (await profile.ExecuteScalarAsync() is long member)
        {
            var first = await Loan(member, "B-042", 112, 93, 750, 1250);
            if (first.HasValue)
            {
                await Warn(member, first, "diger", "Üyelik kartını başkasına kullandırmayın.", 93, false);
                await DatabaseBootstrapper.WriteAuditAsync(conn, account, "Uye", member.ToString(), "Yasakla",
                    Ago(93), new { neden = "GorevliKarari", oduncId = first });
                await DatabaseBootstrapper.WriteAuditAsync(conn, account, "Uye", member.ToString(), "Guncelle",
                    Ago(86), new { durum = "aktif" });
            }
            await Loan(member, "B-097", 80, 69);
            var partial = await Loan(member, "B-073", 64, 43, 500, 1000);
            if (partial.HasValue)
                await Warn(member, partial, "hasar", "Solaris’in arka kapağında kat izi görüldü.", 43);
            var unpaid = await Loan(member, "B-102", 39, 21);
            if (unpaid.HasValue)
                await Warn(member, unpaid, "gecikme", "Satranç üç gün gecikmeli teslim edildi.", 21);
            await Loan(member, "B-064", 17, null);
            await Loan(member, "B-100", 4, null);
        }

        if (await AddMember("U-011", "Deniz Ergin", "yasakli") is long banned)
        {
            var delayed = await Loan(banned, "B-025", 74, 52);
            await Warn(banned, delayed, "gecikme", "Teslim süresi aşıldı. İade tarihlerini takip edin.", 52);
            var damaged = await Loan(banned, "B-018", 43, 24, 500);
            await Warn(banned, damaged, "hasar", "Sayfalarda kalem izleri bulundu.", 24);
            await Warn(banned, null, "kayip", "Kayıp kitap için görevliye başvurun.", 8);
            await DatabaseBootstrapper.WriteAuditAsync(conn, account, "Uye", banned.ToString(), "Yasakla",
                Ago(8), new { neden = "GorevliKarari" });
        }
        await AddMember("U-012", "Ekin Sönmez", "pasif");
        if (await AddMember("U-013", "İpek Yaşar", "aktif") is long readerId)
        {
            await Loan(readerId, "B-043", 54, 42);
            await Loan(readerId, "B-098", 34, 17, 1000);
            await Loan(readerId, "B-103", 14, null);
            await Loan(readerId, "B-101", 6, null);
        }
        await DatabaseBootstrapper.WriteAuditAsync(conn, null, "Sistem", Version, "Olustur", now, new { demo = true });
    });
}
