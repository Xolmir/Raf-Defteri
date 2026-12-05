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
                (memberUser.Id, 1, "U-001", "İsmail Yılmaz"),
                (null,          1, "U-002", "Şeyma Çelik"),
                (null,          1, "U-003", "Çağrı Öztürk"),
                (null,          1, "U-004", "Gökçe Demir"),
                (null,          1, "U-005", "Yağmur Şahin"),
                (null,          1, "U-006", "Mert Aksoy"),
                (null,          1, "U-007", "Ceren Yıldız"),
                (null,          1, "U-008", "Burak Özkan"),
                (null,          2, "U-009", "Dr. Özgür Kaya"),
                (null,          2, "U-010", "Doç. Dr. Elif Arslan")
            ];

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
            }

            // 50 curated world, dystopia, sci-fi, philosophy & Turkish classic books
            (string Baslik, string Yazar, string Baski, int Yil, string Konu, string Raf)[] catalog =
            [
                ("Suç ve Ceza", "Fyodor Dostoyevski", "24. Baskı", 2022, "Klasik Roman", "A-01"),
                ("1984", "George Orwell", "35. Baskı", 2023, "Distopya", "A-02"),
                ("Hayvan Çiftliği", "George Orwell", "42. Baskı", 2023, "Distopya", "A-02"),
                ("Cesur Yeni Dünya", "Aldous Huxley", "28. Baskı", 2022, "Distopya", "A-03"),
                ("Fahrenheit 451", "Ray Bradbury", "19. Baskı", 2021, "Distopya", "A-03"),
                ("Biz", "Yevgeni Zamyatin", "11. Baskı", 2020, "Distopya", "A-04"),
                ("Otomatik Portakal", "Anthony Burgess", "16. Baskı", 2021, "Distopya", "A-04"),
                ("Körlük", "José Saramago", "22. Baskı", 2022, "Roman", "A-05"),
                ("Dava", "Franz Kafka", "18. Baskı", 2021, "Klasik Roman", "A-06"),
                ("Dönüşüm", "Franz Kafka", "31. Baskı", 2022, "Klasik Roman", "A-06"),
                ("Şato", "Franz Kafka", "12. Baskı", 2020, "Klasik Roman", "A-06"),
                ("Yabancı", "Albert Camus", "38. Baskı", 2023, "Felsefi Roman", "A-07"),
                ("Veba", "Albert Camus", "20. Baskı", 2022, "Felsefi Roman", "A-07"),
                ("Karamazov Kardeşler", "Fyodor Dostoyevski", "15. Baskı", 2021, "Klasik Roman", "A-08"),
                ("Yeraltından Notlar", "Fyodor Dostoyevski", "25. Baskı", 2022, "Klasik Roman", "A-08"),
                ("Kumarbaz", "Fyodor Dostoyevski", "17. Baskı", 2020, "Klasik Roman", "A-08"),
                ("Savaş ve Barış", "Lev Tolstoy", "14. Baskı", 2021, "Klasik Roman", "B-01"),
                ("Anna Karenina", "Lev Tolstoy", "19. Baskı", 2022, "Klasik Roman", "B-01"),
                ("İnsan Ne İle Yaşar?", "Lev Tolstoy", "33. Baskı", 2023, "Öykü", "B-02"),
                ("İvan İlyiç'in Ölümü", "Lev Tolstoy", "16. Baskı", 2021, "Klasik Roman", "B-02"),
                ("Sefiller", "Victor Hugo", "21. Baskı", 2022, "Klasik Roman", "B-03"),
                ("İki Şehrin Hikâyesi", "Charles Dickens", "18. Baskı", 2021, "Klasik Roman", "B-04"),
                ("Monte Kristo Kontu", "Alexandre Dumas", "13. Baskı", 2020, "Macera", "B-05"),
                ("Don Kişot", "Miguel de Cervantes", "15. Baskı", 2021, "Klasik Roman", "B-06"),
                ("Frankenstein", "Mary Shelley", "14. Baskı", 2022, "Bilim Kurgu", "C-01"),
                ("Dracula", "Bram Stoker", "12. Baskı", 2021, "Gotik", "C-02"),
                ("Dune", "Frank Herbert", "26. Baskı", 2023, "Bilim Kurgu", "C-03"),
                ("Vakıf", "Isaac Asimov", "19. Baskı", 2022, "Bilim Kurgu", "C-04"),
                ("Ben, Robot", "Isaac Asimov", "15. Baskı", 2021, "Bilim Kurgu", "C-04"),
                ("2001: Bir Uzay Destanı", "Arthur C. Clarke", "11. Baskı", 2020, "Bilim Kurgu", "C-05"),
                ("Solaris", "Stanisław Lem", "10. Baskı", 2021, "Bilim Kurgu", "C-06"),
                ("Mülksüzler", "Ursula K. Le Guin", "23. Baskı", 2022, "Bilim Kurgu", "C-07"),
                ("Karanlığın Sol Eli", "Ursula K. Le Guin", "14. Baskı", 2021, "Bilim Kurgu", "C-07"),
                ("Otostopçunun Galaksi Rehberi", "Douglas Adams", "27. Baskı", 2023, "Bilim Kurgu", "C-08"),
                ("Mezbaha Beş", "Kurt Vonnegut", "12. Baskı", 2021, "Bilim Kurgu", "C-09"),
                ("Gülün Adı", "Umberto Eco", "24. Baskı", 2022, "Tarihi Roman", "D-01"),
                ("Usta ile Margarita", "Mihail Bulgakov", "17. Baskı", 2022, "Fantastik", "D-02"),
                ("Yüzyıllık Yalnızlık", "Gabriel García Márquez", "36. Baskı", 2023, "Roman", "D-03"),
                ("Fareler ve İnsanlar", "John Steinbeck", "45. Baskı", 2023, "Klasik Roman", "D-04"),
                ("Gazap Üzümleri", "John Steinbeck", "18. Baskı", 2021, "Klasik Roman", "D-04"),
                ("Martin Eden", "Jack London", "29. Baskı", 2022, "Klasik Roman", "D-05"),
                ("Beyaz Diş", "Jack London", "22. Baskı", 2021, "Macera", "D-05"),
                ("Satranç", "Stefan Zweig", "51. Baskı", 2023, "Novella", "D-06"),
                ("Bilinmeyen Bir Kadının Mektubu", "Stefan Zweig", "34. Baskı", 2022, "Novella", "D-06"),
                ("Siddhartha", "Hermann Hesse", "20. Baskı", 2022, "Felsefi Roman", "D-07"),
                ("Bozkırkurdu", "Hermann Hesse", "13. Baskı", 2021, "Felsefi Roman", "D-07"),
                ("Şeker Portakalı", "José Mauro de Vasconcelos", "48. Baskı", 2023, "Roman", "E-01"),
                ("Tutunamayanlar", "Oğuz Atay", "55. Baskı", 2023, "Türk Edebiyatı", "E-02"),
                ("Saatleri Ayarlama Enstitüsü", "Ahmet Hamdi Tanpınar", "41. Baskı", 2022, "Türk Edebiyatı", "E-03"),
                ("Aylak Adam", "Yusuf Atılgan", "28. Baskı", 2022, "Türk Edebiyatı", "E-04")
            ];

            var authorIds = new Dictionary<string, long>(StringComparer.Ordinal);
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
                    INSERT INTO Kitap (Baslik, Isbn, Baski, Yayin_Yili, Konu, Aktif)
                    VALUES (@baslik, @isbn, @baski, @yil, @konu, 1);
                    """)
                    .Param("@baslik", item.Baslik)
                    .Param("@isbn", isbn)
                    .Param("@baski", item.Baski)
                    .Param("@yil", item.Yil)
                    .Param("@konu", item.Konu);
                await bCmd.ExecuteNonQueryAsync();
                var bookId = await conn.LastInsertRowIdAsync();

                await using var kyCmd = conn.CreateSql("INSERT INTO Kitap_Yazar (Kitap_Id, Yazar_Id) VALUES (@k, @y);")
                    .Param("@k", bookId)
                    .Param("@y", authorId);
                await kyCmd.ExecuteNonQueryAsync();

                // 2 physical copies per book (B-001 .. B-100)
                for (var cIdx = 0; cIdx < 2; cIdx++)
                {
                    var barcode = $"B-{copySeq:D3}";
                    copySeq++;
                    await using var nCmd = conn.CreateSql("""
                        INSERT INTO Nusha (Kitap_Id, Barkod, Raf_No, Fiziksel_Durum)
                        VALUES (@k, @b, @r, 'kullanilabilir');
                        """)
                        .Param("@k", bookId)
                        .Param("@b", barcode)
                        .Param("@r", item.Raf);
                    await nCmd.ExecuteNonQueryAsync();
                }
            }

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
