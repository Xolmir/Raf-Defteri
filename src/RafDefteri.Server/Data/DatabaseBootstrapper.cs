// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RafDefteri.Contracts;
using RafDefteri.Server.Infrastructure;

namespace RafDefteri.Server.Data;

public static class DatabaseBootstrapper
{
    public static async Task InitializeAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;

        var identityDb = sp.GetRequiredService<AppIdentityDbContext>();
        var sqliteDb = sp.GetRequiredService<SqliteDb>();
        var bootstrap = sp.GetRequiredService<BootstrapSettings>();
        var serverSettings = sp.GetRequiredService<ServerSettings>();
        var clock = sp.GetRequiredService<ILibraryClock>();

        // 1. Create ASP.NET Core Identity tables if missing.
        await identityDb.Database.EnsureCreatedAsync();

        // 2. Apply Raf Defteri domain SQL schema if missing.
        if (bootstrap.ApplySchemaOnStartup)
        {
            await ApplyDomainSchemaIfNeededAsync(sqliteDb);
            await using var connection = await sqliteDb.OpenConnectionAsync();
            await EnsureBookSummaryColumnAsync(connection);
        }

        // 3. Ensure standard roles exist.
        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var roleName in new[] { Roles.Uye, Roles.Gorevli, Roles.Yonetici })
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                var res = await roleManager.CreateAsync(new IdentityRole(roleName));
                if (!res.Succeeded)
                    throw new InvalidOperationException($"Rol oluşturulamadı ({roleName}): {string.Join(", ", res.Errors.Select(e => e.Description))}");
            }
        }

        // 4. Seed initial admin if requested and no admin exists yet.
        var userManager = sp.GetRequiredService<UserManager<IdentityUser>>();
        if (bootstrap.SeedDefaultAdmin)
        {
            await EnsureDefaultAdminAsync(userManager, sqliteDb, bootstrap, serverSettings, clock);
        }

        // 5. Seed demo data if enabled (typically for Testing / Development).
        if (bootstrap.SeedDemoData)
        {
            await SeedDemoDataIfEmptyAsync(userManager, sqliteDb, clock);
            if (serverSettings.Environment == "Development" && serverSettings.InstanceName is "sunum-demo" or "portable-demo")
                await PresentationDemo.ApplyAsync(sqliteDb, clock);
        }
    }

    public static async Task ResetForTestingAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var identityDb = sp.GetRequiredService<AppIdentityDbContext>();

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        await identityDb.Database.EnsureDeletedAsync();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        await InitializeAsync(services);
    }

    private static async Task ApplyDomainSchemaIfNeededAsync(SqliteDb db)
    {
        await using var conn = await db.OpenConnectionAsync();
        await using (var check = conn.CreateSql("SELECT 1 FROM sqlite_master WHERE type='table' AND name='Kitap';"))
        {
            var exists = await check.ExecuteScalarAsync();
            if (exists is not null)
                return;
        }

        var schemaPath = FindSchemaPath();
        var sql = await File.ReadAllTextAsync(schemaPath);

        await using var cmd = conn.CreateSql(sql);
        await cmd.ExecuteNonQueryAsync();
    }

    // Also run after restoring a backup made with the pre-summary schema.
    internal static async Task EnsureBookSummaryColumnAsync(Microsoft.Data.Sqlite.SqliteConnection connection)
    {
        await using var check = connection.CreateSql(
            "SELECT 1 FROM pragma_table_info('Kitap') WHERE name = 'Ozet' COLLATE NOCASE;");
        if (await check.ExecuteScalarAsync() != null) return;
        await using var upgrade = connection.CreateSql(
            "ALTER TABLE Kitap ADD COLUMN Ozet TEXT CHECK (length(trim(Ozet)) BETWEEN 1 AND 2500);");
        await upgrade.ExecuteNonQueryAsync();
    }

    private static string FindSchemaPath()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "kutuphane-sqlite.sql"),
            Path.Combine(Directory.GetCurrentDirectory(), "kutuphane-sqlite.sql"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "kutuphane-sqlite.sql"))
        };

        foreach (var c in candidates)
        {
            if (File.Exists(c))
                return c;
        }

        throw new FileNotFoundException("kutuphane-sqlite.sql şema dosyası bulunamadı.");
    }

    private static async Task EnsureDefaultAdminAsync(
        UserManager<IdentityUser> userManager,
        SqliteDb db,
        BootstrapSettings bootstrap,
        ServerSettings server,
        ILibraryClock clock)
    {
        var admins = await userManager.GetUsersInRoleAsync(Roles.Yonetici);
        if (admins.Count > 0)
            return;

        var password = bootstrap.DefaultAdminPassword
            ?? Environment.GetEnvironmentVariable("RAFDEFTERI_ADMIN_PASSWORD");

        if (string.IsNullOrWhiteSpace(password))
        {
            var isTestingOrDev = !string.Equals(server.Environment, "Production", StringComparison.OrdinalIgnoreCase);
            if (!isTestingOrDev)
            {
                throw new InvalidOperationException(
                    "Production ortamında ilk yönetici parolası RAFDEFTERI_ADMIN_PASSWORD ortam değişkeni veya --Bootstrap:DefaultAdminPassword ile verilmelidir.");
            }

            password = "Admin123!";
        }

        var existing = await userManager.FindByNameAsync(bootstrap.DefaultAdminUserName);
        IdentityUser adminUser;
        if (existing is null)
        {
            adminUser = new IdentityUser
            {
                UserName = bootstrap.DefaultAdminUserName,
                Email = bootstrap.DefaultAdminEmail,
                EmailConfirmed = true
            };
            var created = await userManager.CreateAsync(adminUser, password);
            if (!created.Succeeded)
                throw new InvalidOperationException("İlk yönetici hesabı oluşturulamadı: " + string.Join(", ", created.Errors.Select(e => e.Description)));
        }
        else
        {
            adminUser = existing;
        }

        if (!await userManager.IsInRoleAsync(adminUser, Roles.Yonetici))
            await userManager.AddToRoleAsync(adminUser, Roles.Yonetici);

        await db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using var existsCmd = conn.CreateSql("SELECT Personel_Id FROM Personel WHERE Hesap_Id = @hid;")
                .Param("@hid", adminUser.Id);
            if (await existsCmd.ExecuteScalarAsync() is null)
            {
                await using var ins = conn.CreateSql("INSERT INTO Personel (Hesap_Id, Ad_Soyad, Aktif) VALUES (@hid, @ad, 1);")
                    .Param("@hid", adminUser.Id)
                    .Param("@ad", "Kemal Aydın");
                await ins.ExecuteNonQueryAsync();
                var pid = await conn.LastInsertRowIdAsync();

                await WriteAuditAsync(conn, adminUser.Id, "Personel", pid.ToString(), "Olustur", clock.UtcNowUnix,
                    new { bootstrap = true, rol = Roles.Yonetici });
            }
        });
    }

    private static async Task SeedDemoDataIfEmptyAsync(UserManager<IdentityUser> userManager, SqliteDb db, ILibraryClock clock)
    {
        var hasData = await db.ExecuteReadAsync(async conn =>
        {
            await using var cmd = conn.CreateSql("SELECT COUNT(1) FROM Uye_Turu;");
            return Convert.ToInt64(await cmd.ExecuteScalarAsync()) > 0;
        });

        if (hasData)
            return;

        // Seed 1 staff (gorevli) & 1 member (uye1) Identity accounts
        var staffUser = new IdentityUser { UserName = "gorevli", Email = "gorevli@rafdefteri.local", EmailConfirmed = true };
        if (await userManager.FindByNameAsync(staffUser.UserName) is null)
        {
            await userManager.CreateAsync(staffUser, "Gorevli123!");
            await userManager.AddToRoleAsync(staffUser, Roles.Gorevli);
        }
        else
        {
            staffUser = (await userManager.FindByNameAsync(staffUser.UserName))!;
        }

        var memberUser = new IdentityUser { UserName = "uye1", Email = "uye1@rafdefteri.local", EmailConfirmed = true };
        if (await userManager.FindByNameAsync(memberUser.UserName) is null)
        {
            await userManager.CreateAsync(memberUser, "Uye123!");
            await userManager.AddToRoleAsync(memberUser, Roles.Uye);
        }
        else
        {
            memberUser = (await userManager.FindByNameAsync(memberUser.UserName))!;
        }

        await db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using (var p = conn.CreateSql("INSERT OR IGNORE INTO Personel (Hesap_Id, Ad_Soyad, Aktif) VALUES (@h, 'Zeynep Kara', 1);").Param("@h", staffUser.Id))
                await p.ExecuteNonQueryAsync();

            long staffPersonelId;
            await using (var spCmd = conn.CreateSql("SELECT Personel_Id FROM Personel WHERE Hesap_Id = @h;").Param("@h", staffUser.Id))
                staffPersonelId = Convert.ToInt64(await spCmd.ExecuteScalarAsync());

            await using (var ut = conn.CreateSql("INSERT INTO Uye_Turu (Ad) VALUES ('Öğrenci'), ('Akademisyen');"))
                await ut.ExecuteNonQueryAsync();

            await using (var k = conn.CreateSql("""
                INSERT INTO Kural (Uye_Turu_Id, Max_Kitap, Sure_Gun, Gunluk_Ceza_Kurus, Borc_Siniri_Kurus, Kayip_Esik_Gun, Max_Ihtar, Kayipta_Otomatik_Yasakla, Onayli)
                VALUES
                    (1, 3, 15, 500, 5000, 30, 3, 1, 1),
                    (2, 10, 30, 250, 10000, 60, 5, 1, 1);
                """))
                await k.ExecuteNonQueryAsync();

            // 10 realistic members (8 Öğrenci, 2 Akademisyen; U-001 linked to uye1)
            (string? HesapId, int TurId, string KartNo, string AdSoyad)[] members =
            [
                (memberUser.Id, 1, "U-001", "Xolmir"),
                (null,          1, "U-002", "Şeyma Çelik"),
                (null,          1, "U-003", "Çağrı Öztürk"),
                (null,          1, "U-004", "Gökçe Demir"),
                (null,          1, "U-005", "Yağmur Şahin"),
                (null,          1, "U-006", "Mert Aksoy"),
                (null,          1, "U-007", "Ceren Yıldız"),
                (null,          1, "U-008", "İsmail Efe Telli"),
                (null,          2, "U-009", "Dr. Özgür Kaya"),
                (null,          2, "U-010", "Doç. Dr. Elif Arslan")
            ];

            var memberIdsByCard = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var m in members)
            {
                await using var uCmd = conn.CreateSql("""
                    INSERT INTO Uye (Hesap_Id, Uye_Turu_Id, Kart_No, Ad_Soyad, Durum)
                    VALUES (@h, @ut, @k, @ad, 'aktif');
                    """)
                    .Param("@h", m.HesapId)
                    .Param("@ut", m.TurId)
                    .Param("@k", m.KartNo)
                    .Param("@ad", m.AdSoyad);
                await uCmd.ExecuteNonQueryAsync();
                memberIdsByCard[m.KartNo] = await conn.LastInsertRowIdAsync();
            }

            // 50 curated world, dystopia, sci-fi, philosophy & Turkish classic books
            // YayinYili = original publication year, BaskiYili = edition print year, NushaSayisi = varied 1..4 copies
            (string Baslik, string Yazar, string Baski, int YayinYili, int BaskiYili, string Konu, string Raf, int NushaSayisi)[] catalog =
            [
                ("Suç ve Ceza", "Fyodor Dostoyevski", "24. Baskı", 1866, 2022, "Klasik Roman", "A-01", 2),
                ("1984", "George Orwell", "35. Baskı", 1949, 2023, "Distopya", "A-02", 4),
                ("Hayvan Çiftliği", "George Orwell", "42. Baskı", 1945, 2023, "Distopya", "A-02", 3),
                ("Cesur Yeni Dünya", "Aldous Huxley", "28. Baskı", 1932, 2022, "Distopya", "A-03", 1),
                ("Fahrenheit 451", "Ray Bradbury", "19. Baskı", 1953, 2021, "Distopya", "A-03", 3),
                ("Biz", "Yevgeni Zamyatin", "11. Baskı", 1924, 2020, "Distopya", "A-04", 2),
                ("Otomatik Portakal", "Anthony Burgess", "16. Baskı", 1962, 2021, "Distopya", "A-04", 2),
                ("Körlük", "José Saramago", "22. Baskı", 1995, 2022, "Roman", "A-05", 3),
                ("Dava", "Franz Kafka", "18. Baskı", 1925, 2021, "Klasik Roman", "A-06", 3),
                ("Dönüşüm", "Franz Kafka", "31. Baskı", 1915, 2022, "Klasik Roman", "A-06", 4),
                ("Şato", "Franz Kafka", "12. Baskı", 1926, 2020, "Klasik Roman", "A-06", 1),
                ("Yabancı", "Albert Camus", "38. Baskı", 1942, 2023, "Felsefi Roman", "A-07", 3),
                ("Veba", "Albert Camus", "20. Baskı", 1947, 2022, "Felsefi Roman", "A-07", 2),
                ("Karamazov Kardeşler", "Fyodor Dostoyevski", "15. Baskı", 1880, 2021, "Klasik Roman", "A-08", 2),
                ("Yeraltından Notlar", "Fyodor Dostoyevski", "25. Baskı", 1864, 2022, "Klasik Roman", "A-08", 3),
                ("Kumarbaz", "Fyodor Dostoyevski", "17. Baskı", 1867, 2020, "Klasik Roman", "A-08", 1),
                ("Savaş ve Barış", "Lev Tolstoy", "14. Baskı", 1869, 2021, "Klasik Roman", "B-01", 2),
                ("Anna Karenina", "Lev Tolstoy", "19. Baskı", 1878, 2022, "Klasik Roman", "B-01", 3),
                ("İnsan Ne İle Yaşar?", "Lev Tolstoy", "33. Baskı", 1885, 2023, "Öykü", "B-02", 4),
                ("İvan İlyiç'in Ölümü", "Lev Tolstoy", "16. Baskı", 1886, 2021, "Klasik Roman", "B-02", 2),
                ("Sefiller", "Victor Hugo", "21. Baskı", 1862, 2022, "Klasik Roman", "B-03", 3),
                ("İki Şehrin Hikâyesi", "Charles Dickens", "18. Baskı", 1859, 2021, "Klasik Roman", "B-04", 2),
                ("Monte Kristo Kontu", "Alexandre Dumas", "13. Baskı", 1844, 2020, "Macera", "B-05", 2),
                ("Don Kişot", "Miguel de Cervantes", "15. Baskı", 1605, 2021, "Klasik Roman", "B-06", 1),
                ("Frankenstein", "Mary Shelley", "14. Baskı", 1818, 2022, "Bilim Kurgu", "C-01", 2),
                ("Dracula", "Bram Stoker", "12. Baskı", 1897, 2021, "Gotik", "C-02", 2),
                ("Dune", "Frank Herbert", "26. Baskı", 1965, 2023, "Bilim Kurgu", "C-03", 4),
                ("Vakıf", "Isaac Asimov", "19. Baskı", 1951, 2022, "Bilim Kurgu", "C-04", 3),
                ("Ben, Robot", "Isaac Asimov", "15. Baskı", 1950, 2021, "Bilim Kurgu", "C-04", 2),
                ("2001: Bir Uzay Destanı", "Arthur C. Clarke", "11. Baskı", 1968, 2020, "Bilim Kurgu", "C-05", 1),
                ("Solaris", "Stanisław Lem", "10. Baskı", 1961, 2021, "Bilim Kurgu", "C-06", 2),
                ("Mülksüzler", "Ursula K. Le Guin", "23. Baskı", 1974, 2022, "Bilim Kurgu", "C-07", 3),
                ("Karanlığın Sol Eli", "Ursula K. Le Guin", "14. Baskı", 1969, 2021, "Bilim Kurgu", "C-07", 2),
                ("Otostopçunun Galaksi Rehberi", "Douglas Adams", "27. Baskı", 1979, 2023, "Bilim Kurgu", "C-08", 3),
                ("Mezbaha Beş", "Kurt Vonnegut", "12. Baskı", 1969, 2021, "Bilim Kurgu", "C-09", 1),
                ("Gülün Adı", "Umberto Eco", "24. Baskı", 1980, 2022, "Tarihi Roman", "D-01", 2),
                ("Usta ile Margarita", "Mihail Bulgakov", "17. Baskı", 1967, 2022, "Fantastik", "D-02", 2),
                ("Yüzyıllık Yalnızlık", "Gabriel García Márquez", "36. Baskı", 1967, 2023, "Roman", "D-03", 3),
                ("Fareler ve İnsanlar", "John Steinbeck", "45. Baskı", 1937, 2023, "Klasik Roman", "D-04", 4),
                ("Gazap Üzümleri", "John Steinbeck", "18. Baskı", 1939, 2021, "Klasik Roman", "D-04", 2),
                ("Martin Eden", "Jack London", "29. Baskı", 1909, 2022, "Klasik Roman", "D-05", 3),
                ("Beyaz Diş", "Jack London", "22. Baskı", 1906, 2021, "Macera", "D-05", 2),
                ("Satranç", "Stefan Zweig", "51. Baskı", 1942, 2023, "Novella", "D-06", 4),
                ("Bilinmeyen Bir Kadının Mektubu", "Stefan Zweig", "34. Baskı", 1922, 2022, "Novella", "D-06", 2),
                ("Siddhartha", "Hermann Hesse", "20. Baskı", 1922, 2022, "Felsefi Roman", "D-07", 2),
                ("Bozkırkurdu", "Hermann Hesse", "13. Baskı", 1927, 2021, "Felsefi Roman", "D-07", 1),
                ("Şeker Portakalı", "José Mauro de Vasconcelos", "48. Baskı", 1968, 2023, "Roman", "E-01", 3),
                ("Tutunamayanlar", "Oğuz Atay", "55. Baskı", 1972, 2023, "Türk Edebiyatı", "E-02", 3),
                ("Saatleri Ayarlama Enstitüsü", "Ahmet Hamdi Tanpınar", "41. Baskı", 1961, 2022, "Türk Edebiyatı", "E-03", 3),
                ("Aylak Adam", "Yusuf Atılgan", "28. Baskı", 1959, 2022, "Türk Edebiyatı", "E-04", 2)
            ];

            var authorIds = new Dictionary<string, long>(StringComparer.Ordinal);
            var copyIdsByBookIndex = new Dictionary<int, List<long>>();
            var copySeq = 1;

            for (var i = 0; i < catalog.Length; i++)
            {
                var item = catalog[i];
                if (!authorIds.TryGetValue(item.Yazar, out var authorId))
                {
                    await using var yCmd = conn.CreateSql("INSERT INTO Yazar (Ad_Soyad, Aktif) VALUES (@ad, 1);")
                        .Param("@ad", item.Yazar);
                    await yCmd.ExecuteNonQueryAsync();
                    authorId = await conn.LastInsertRowIdAsync();
                    authorIds[item.Yazar] = authorId;
                }

                var isbn = $"978975{(1000000 + i + 1):D7}";
                await using var bCmd = conn.CreateSql("""
                    INSERT INTO Kitap (Baslik, Isbn, Baski, Yayin_Yili, Baski_Yili, Konu, Aktif)
                    VALUES (@baslik, @isbn, @baski, @yil, @baskiYil, @konu, 1);
                    """)
                    .Param("@baslik", item.Baslik)
                    .Param("@isbn", isbn)
                    .Param("@baski", item.Baski)
                    .Param("@yil", item.YayinYili)
                    .Param("@baskiYil", item.BaskiYili)
                    .Param("@konu", item.Konu);
                await bCmd.ExecuteNonQueryAsync();
                var bookId = await conn.LastInsertRowIdAsync();

                await using var kyCmd = conn.CreateSql("INSERT INTO Kitap_Yazar (Kitap_Id, Yazar_Id) VALUES (@k, @y);")
                    .Param("@k", bookId)
                    .Param("@y", authorId);
                await kyCmd.ExecuteNonQueryAsync();

                var bookCopies = new List<long>(item.NushaSayisi);
                for (var cIdx = 0; cIdx < item.NushaSayisi; cIdx++)
                {
                    var barcode = $"B-{copySeq:D3}";
                    copySeq++;

                    // Keep B-001..B-005 clean/available for tests; assign a few realistic damaged/lost states on other copies.
                    var physical = (i, cIdx) switch
                    {
                        (4, 2) => PhysicalStates.Hasarli,  // Fahrenheit 451 copy #3
                        (20, 2) => PhysicalStates.Hasarli, // Sefiller copy #3
                        (26, 3) => PhysicalStates.Hasarli, // Dune copy #4
                        (34, 0) => PhysicalStates.Kayip,   // Mezbaha Beş (only copy -> 0/1)
                        _ => PhysicalStates.Kullanilabilir
                    };

                    await using var nCmd = conn.CreateSql("""
                        INSERT INTO Nusha (Kitap_Id, Barkod, Raf_No, Fiziksel_Durum)
                        VALUES (@k, @b, @r, @f);
                        """)
                        .Param("@k", bookId)
                        .Param("@b", barcode)
                        .Param("@r", item.Raf)
                        .Param("@f", physical);
                    await nCmd.ExecuteNonQueryAsync();
                    bookCopies.Add(await conn.LastInsertRowIdAsync());
                }

                copyIdsByBookIndex[i] = bookCopies;
            }

            // Realistic circulation activity (kept off B-001..B-005 and U-001..U-002 so integration tests stay deterministic)
            var today = clock.TodayIstanbul;
            var nowUnix = clock.UtcNowUnix;

            // 8 active loans on Akademisyen members (U-009, U-010 -> Sure_Gun=30, Kayip_Esik_Gun=60)
            // Includes 2 mildly overdue loans so dashboard/loans views start with realistic live data.
            (string Card, int BookIdx, int CopyIdx, int DaysAgoLoaned, int DueOffsetFromToday)[] openDemoLoans =
            [
                ("U-009", 1,  3, 3,  27), // 1984 (4th copy -> 3/4 on shelf)
                ("U-009", 2,  2, 6,  24), // Hayvan Çiftliği (3rd copy -> 2/3 on shelf)
                ("U-009", 26, 0, 4,  26), // Dune (1st copy loaned + 4th damaged -> 2/4 on shelf)
                ("U-009", 47, 0, 34, -4), // Tutunamayanlar (4 days overdue -> 2/3 on shelf)
                ("U-010", 3,  0, 5,  25), // Cesur Yeni Dünya (only copy -> 0/1 on shelf)
                ("U-010", 9,  0, 2,  28), // Dönüşüm (3/4 on shelf)
                ("U-010", 11, 0, 7,  23), // Yabancı (2/3 on shelf)
                ("U-010", 48, 0, 33, -3)  // Saatleri Ayarlama Enstitüsü (3 days overdue -> 2/3 on shelf)
            ];

            for (var li = 0; li < openDemoLoans.Length; li++)
            {
                var ol = openDemoLoans[li];
                var loanDate = today.AddDays(-ol.DaysAgoLoaned).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var dueDate = today.AddDays(ol.DueOffsetFromToday).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var loanUnix = nowUnix - (ol.DaysAgoLoaned * 86400L);

                await using var lCmd = conn.CreateSql("""
                    INSERT INTO Odunc (Istek_Id, Uye_Id, Nusha_Id, Kural_Id, Veren_Id, Verilis_Zamani, Verilis_Tarihi, Son_Teslim, Gunluk_Ceza_Kurus)
                    VALUES (@req, @uid, @nid, 2, @vid, @vz, @vt, @st, 250);
                    """)
                    .Param("@req", $"00000000-0000-4000-8000-0000000001{li + 1:D2}")
                    .Param("@uid", memberIdsByCard[ol.Card])
                    .Param("@nid", copyIdsByBookIndex[ol.BookIdx][ol.CopyIdx])
                    .Param("@vid", staffPersonelId)
                    .Param("@vz", loanUnix)
                    .Param("@vt", loanDate)
                    .Param("@st", dueDate);
                await lCmd.ExecuteNonQueryAsync();
            }

            // 2 completed overdue loans on U-004 & U-007 with settled debts + 1 partial payment
            (string Card, int BookIdx, int CopyIdx, int DaysAgoLoaned, int DaysAgoDue, int DaysAgoReturned, long FineKurus, long? PaidKurus, string? ReceiptNo)[] closedDemoLoans =
            [
                ("U-004", 8,  0, 25, 10, 7, 1500, 1000, "MKB-DEMO-001"), // Dava: 3 days overdue -> 15 TL debt, 10 TL paid, 5 TL left
                ("U-007", 27, 0, 24, 9,  4, 2500, null, null)            // Vakıf: 5 days overdue -> 25 TL unpaid debt
            ];

            for (var ci = 0; ci < closedDemoLoans.Length; ci++)
            {
                var cl = closedDemoLoans[ci];
                var loanUnix = nowUnix - (cl.DaysAgoLoaned * 86400L);
                var returnUnix = nowUnix - (cl.DaysAgoReturned * 86400L);
                var loanDate = today.AddDays(-cl.DaysAgoLoaned).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var dueDate = today.AddDays(-cl.DaysAgoDue).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

                await using var clCmd = conn.CreateSql("""
                    INSERT INTO Odunc (Istek_Id, Uye_Id, Nusha_Id, Kural_Id, Veren_Id, Iade_Alan_Id, Verilis_Zamani, Verilis_Tarihi, Son_Teslim, Iade_Zamani, Gunluk_Ceza_Kurus)
                    VALUES (@req, @uid, @nid, 1, @vid, @aid, @vz, @vt, @st, @iz, 500);
                    """)
                    .Param("@req", $"00000000-0000-4000-8000-0000000002{ci + 1:D2}")
                    .Param("@uid", memberIdsByCard[cl.Card])
                    .Param("@nid", copyIdsByBookIndex[cl.BookIdx][cl.CopyIdx])
                    .Param("@vid", staffPersonelId)
                    .Param("@aid", staffPersonelId)
                    .Param("@vz", loanUnix)
                    .Param("@vt", loanDate)
                    .Param("@st", dueDate)
                    .Param("@iz", returnUnix);
                await clCmd.ExecuteNonQueryAsync();
                var closedLoanId = await conn.LastInsertRowIdAsync();

                await using var bCmd = conn.CreateSql("""
                    INSERT INTO Borc (Odunc_Id, Tutar_Kurus, Kesinlesme_Zamani)
                    VALUES (@oid, @tutar, @kz);
                    """)
                    .Param("@oid", closedLoanId)
                    .Param("@tutar", cl.FineKurus)
                    .Param("@kz", returnUnix);
                await bCmd.ExecuteNonQueryAsync();
                var debtId = await conn.LastInsertRowIdAsync();

                if (cl.PaidKurus.HasValue && !string.IsNullOrEmpty(cl.ReceiptNo))
                {
                    await using var payCmd = conn.CreateSql("""
                        INSERT INTO Borc_Odeme (Borc_Id, Personel_Id, Belge_No, Tutar_Kurus, Kayit_Zamani)
                        VALUES (@bid, @pid, @bno, @tutar, @kz);
                        """)
                        .Param("@bid", debtId)
                        .Param("@pid", staffPersonelId)
                        .Param("@bno", cl.ReceiptNo)
                        .Param("@tutar", cl.PaidKurus.Value)
                        .Param("@kz", returnUnix + 3600);
                    await payCmd.ExecuteNonQueryAsync();
                }
            }

            // 2 active warnings on U-005 & U-006 (leaving U-001 & U-002 clean for integration tests)
            await using (var w1 = conn.CreateSql("""
                INSERT INTO Ihtar (Uye_Id, Odunc_Id, Personel_Id, Tur, Aciklama, Zaman, Aktif)
                VALUES (@uid, NULL, @pid, 'hasar', 'Cilt sırtında yıpranma tespit edildi.', @z, 1);
                """)
                .Param("@uid", memberIdsByCard["U-005"])
                .Param("@pid", staffPersonelId)
                .Param("@z", nowUnix - (3 * 86400L)))
                await w1.ExecuteNonQueryAsync();

            await using (var w2 = conn.CreateSql("""
                INSERT INTO Ihtar (Uye_Id, Odunc_Id, Personel_Id, Tur, Aciklama, Zaman, Aktif)
                VALUES (@uid, NULL, @pid, 'gecikme', 'Tekrarlı teslim gecikmesi uyarısı.', @z, 1);
                """)
                .Param("@uid", memberIdsByCard["U-006"])
                .Param("@pid", staffPersonelId)
                .Param("@z", nowUnix - (2 * 86400L)))
                await w2.ExecuteNonQueryAsync();

            await WriteAuditAsync(conn, null, "Sistem", "demo-seed", "Olustur", clock.UtcNowUnix,
                new { demo = true, kitapSayisi = catalog.Length, uyeSayisi = members.Length, nushaSayisi = copySeq - 1 });
        });
    }

    public static async Task WriteAuditAsync(
        Microsoft.Data.Sqlite.SqliteConnection conn,
        string? hesapId,
        string varlik,
        string varlikId,
        string islem,
        long zaman,
        object ayrinti)
    {
        var json = JsonSerializer.Serialize(ayrinti);
        await using var cmd = conn.CreateSql("""
            INSERT INTO Islem_Kaydi (Hesap_Id, Varlik, Varlik_Id, Islem, Zaman, Ayrinti)
            VALUES (@hid, @v, @vid, @i, @z, @a);
            """)
            .Param("@hid", hesapId)
            .Param("@v", varlik)
            .Param("@vid", varlikId)
            .Param("@i", islem)
            .Param("@z", zaman)
            .Param("@a", json);
        await cmd.ExecuteNonQueryAsync();
    }
}
