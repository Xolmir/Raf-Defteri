// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.Data.Sqlite;
using RafDefteri.Contracts;
using RafDefteri.Server.Data;
using RafDefteri.Server.Infrastructure;

namespace RafDefteri.Server.Services;

public sealed class CatalogService
{
    private readonly SqliteDb _db;
    private readonly ILibraryClock _clock;

    public CatalogService(SqliteDb db, ILibraryClock clock)
    {
        _db = db;
        _clock = clock;
    }

    // ==================== AUTHORS ====================

    public async Task<PagedResult<AuthorDto>> GetAuthorsAsync(string? q, bool? aktif, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = NormalizePage(page, pageSize);
        return await _db.ExecuteReadAsync(async conn =>
        {
            var where = new List<string> { "1 = 1" };
            if (!string.IsNullOrWhiteSpace(q))
                where.Add("instr(tr_norm(Y.Ad_Soyad), tr_norm(@q)) > 0");
            if (aktif.HasValue)
                where.Add("Y.Aktif = @aktif");

            var whereSql = string.Join(" AND ", where);

            await using var countCmd = conn.CreateSql($"SELECT COUNT(1) FROM Yazar Y WHERE {whereSql};");
            if (!string.IsNullOrWhiteSpace(q)) countCmd.Param("@q", q);
            if (aktif.HasValue) countCmd.Param("@aktif", aktif.Value ? 1 : 0);
            var total = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));

            var items = new List<AuthorDto>();
            await using var listCmd = conn.CreateSql($"""
                SELECT Y.Yazar_Id, Y.Ad_Soyad, Y.Aktif,
                       (SELECT COUNT(1) FROM Kitap_Yazar KY
                        JOIN Kitap K ON K.Kitap_Id = KY.Kitap_Id
                        WHERE KY.Yazar_Id = Y.Yazar_Id AND (@activeBooksOnly = 0 OR K.Aktif = 1)) AS KitapSayisi
                FROM Yazar Y
                WHERE {whereSql}
                ORDER BY Y.Ad_Soyad COLLATE TR_CI ASC
                LIMIT @limit OFFSET @offset;
                """)
                .Param("@activeBooksOnly", aktif == true ? 1 : 0)
                .Param("@limit", pageSize)
                .Param("@offset", (page - 1) * pageSize);
            if (!string.IsNullOrWhiteSpace(q)) listCmd.Param("@q", q);
            if (aktif.HasValue) listCmd.Param("@aktif", aktif.Value ? 1 : 0);

            await using var r = await listCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                items.Add(new AuthorDto(r.GetInt64(0), r.GetString(1), r.GetInt64(2) == 1, r.GetInt32(3)));
            }

            return BuildPage(items, page, pageSize, total);
        }, ct);
    }

    public async Task<AuthorDetailDto> GetAuthorByIdAsync(long authorId, CancellationToken ct)
    {
        return await _db.ExecuteReadAsync(async conn =>
        {
            long id;
            string name;
            bool active;

            await using (var cmd = conn.CreateSql("SELECT Yazar_Id, Ad_Soyad, Aktif FROM Yazar WHERE Yazar_Id = @id;").Param("@id", authorId))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct))
                    throw ApiException.NotFound($"Yazar bulunamadı (#{authorId}).");
                id = r.GetInt64(0);
                name = r.GetString(1);
                active = r.GetInt64(2) == 1;
            }

            var books = new List<AuthorBookItemDto>();
            await using (var bCmd = conn.CreateSql("""
                SELECT K.Kitap_Id, K.Baslik, K.Isbn, K.Baski, K.Yayin_Yili, K.Baski_Yili, K.Konu, K.Aktif
                FROM Kitap K
                JOIN Kitap_Yazar KY ON KY.Kitap_Id = K.Kitap_Id
                WHERE KY.Yazar_Id = @id
                ORDER BY K.Baslik COLLATE TR_CI ASC;
                """).Param("@id", authorId))
            await using (var br = await bCmd.ExecuteReaderAsync(ct))
            {
                while (await br.ReadAsync(ct))
                {
                    books.Add(new AuthorBookItemDto(
                        br.GetInt64(0),
                        br.GetString(1),
                        br.IsDBNull(2) ? null : br.GetString(2),
                        br.IsDBNull(3) ? null : br.GetString(3),
                        br.IsDBNull(4) ? (int?)null : br.GetInt32(4),
                        br.IsDBNull(5) ? (int?)null : br.GetInt32(5),
                        br.IsDBNull(6) ? null : br.GetString(6),
                        br.GetInt64(7) == 1));
                }
            }

            return new AuthorDetailDto(id, name, active, books);
        }, ct);
    }

    public async Task<AuthorDto> CreateAuthorAsync(string accountId, CreateAuthorRequest request, CancellationToken ct)
    {
        var name = request.AdSoyad?.Trim() ?? string.Empty;
        if (name.Length is < 1 or > 120)
            throw ApiException.ValidationField("adSoyad", "Yazar adı 1 ile 120 karakter arasında olmalıdır.");

        var id = await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using var cmd = conn.CreateSql("INSERT INTO Yazar (Ad_Soyad, Aktif) VALUES (@ad, 1);").Param("@ad", name);
            await cmd.ExecuteNonQueryAsync(ct);
            var newId = await conn.LastInsertRowIdAsync();
            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Yazar", newId.ToString(), "Olustur", _clock.UtcNowUnix,
                new { adSoyad = name });
            return newId;
        }, ct);

        return new AuthorDto(id, name, true, 0);
    }

    public async Task<AuthorDto> UpdateAuthorAsync(string accountId, long authorId, UpdateAuthorRequest request, CancellationToken ct)
    {
        var name = request.AdSoyad?.Trim() ?? string.Empty;
        if (name.Length is < 1 or > 120)
            throw ApiException.ValidationField("adSoyad", "Yazar adı 1 ile 120 karakter arasında olmalıdır.");

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using var upd = conn.CreateSql("UPDATE Yazar SET Ad_Soyad = @ad, Aktif = @a WHERE Yazar_Id = @id;")
                .Param("@ad", name)
                .Param("@a", request.Aktif ? 1 : 0)
                .Param("@id", authorId);
            if (await upd.ExecuteNonQueryAsync(ct) == 0)
                throw ApiException.NotFound($"Yazar bulunamadı (#{authorId}).");

            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Yazar", authorId.ToString(), "Guncelle", _clock.UtcNowUnix,
                new { adSoyad = name, aktif = request.Aktif });

            await using var cnt = conn.CreateSql("SELECT COUNT(1) FROM Kitap_Yazar WHERE Yazar_Id = @id;").Param("@id", authorId);
            var bookCount = Convert.ToInt32(await cnt.ExecuteScalarAsync(ct));
            return new AuthorDto(authorId, name, request.Aktif, bookCount);
        }, ct);
    }

    // ==================== BOOKS ====================

    public async Task<PagedResult<BookSummaryDto>> GetBooksAsync(
        string? q, string? konu, long? authorId, bool? aktif, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = NormalizePage(page, pageSize);
        return await _db.ExecuteReadAsync(async conn =>
        {
            var where = new List<string> { "1 = 1" };
            if (!string.IsNullOrWhiteSpace(q))
            {
                where.Add("""
                    (
                        instr(tr_norm(K.Baslik), tr_norm(@q)) > 0
                        OR instr(tr_norm(COALESCE(K.Isbn, '')), tr_norm(@q)) > 0
                        OR EXISTS (SELECT 1 FROM Nusha N WHERE N.Kitap_Id = K.Kitap_Id AND N.Barkod = trim(@q))
                        OR instr(tr_norm(COALESCE(K.Konu, '')), tr_norm(@q)) > 0
                        OR EXISTS (
                            SELECT 1 FROM Kitap_Yazar KY
                            JOIN Yazar Y ON Y.Yazar_Id = KY.Yazar_Id
                            WHERE KY.Kitap_Id = K.Kitap_Id
                              AND instr(tr_norm(Y.Ad_Soyad), tr_norm(@q)) > 0
                        )
                    )
                    """);
            }
            if (!string.IsNullOrWhiteSpace(konu))
                where.Add("tr_norm(K.Konu) = tr_norm(@konu)");
            if (authorId.HasValue)
                where.Add("EXISTS (SELECT 1 FROM Kitap_Yazar KY WHERE KY.Kitap_Id = K.Kitap_Id AND KY.Yazar_Id = @authorId)");
            if (aktif.HasValue)
                where.Add("K.Aktif = @aktif");

            var whereSql = string.Join(" AND ", where);

            await using var countCmd = conn.CreateSql($"SELECT COUNT(1) FROM Kitap K WHERE {whereSql};");
            BindBookFilters(countCmd, q, konu, authorId, aktif);
            var total = Convert.ToInt32(await countCmd.ExecuteScalarAsync(ct));

            var rawBooks = new List<(long Id, string Baslik, string? Isbn, string? Baski, int? YayinYili, int? BaskiYili, string? Konu, bool Aktif, int Toplam, int Rafta, string? RafNo)>();
            await using var cmd = conn.CreateSql($"""
                SELECT K.Kitap_Id, K.Baslik, K.Isbn, K.Baski, K.Yayin_Yili, K.Baski_Yili, K.Konu, K.Aktif,
                       (SELECT COUNT(1) FROM V_Nusha_Durumu VN WHERE VN.Kitap_Id = K.Kitap_Id) AS ToplamNusha,
                       (SELECT COUNT(1) FROM V_Nusha_Durumu VN WHERE VN.Kitap_Id = K.Kitap_Id AND VN.Durum = 'rafta') AS RaftakiNusha,
                       (SELECT VN.Raf_No FROM V_Nusha_Durumu VN WHERE VN.Kitap_Id = K.Kitap_Id
                        ORDER BY (VN.Barkod = @barcode) DESC, (VN.Durum = 'rafta') DESC, VN.Nusha_Id
                        LIMIT 1) AS RafNo
                FROM Kitap K
                WHERE {whereSql}
                ORDER BY K.Baslik COLLATE TR_CI ASC
                LIMIT @limit OFFSET @offset;
                """)
                .Param("@limit", pageSize)
                .Param("@offset", (page - 1) * pageSize);
            cmd.Param("@barcode", q?.Trim() ?? "");
            BindBookFilters(cmd, q, konu, authorId, aktif);

            await using (var r = await cmd.ExecuteReaderAsync(ct))
            {
                while (await r.ReadAsync(ct))
                {
                    rawBooks.Add((
                        r.GetInt64(0),
                        r.GetString(1),
                        r.IsDBNull(2) ? null : r.GetString(2),
                        r.IsDBNull(3) ? null : r.GetString(3),
                        r.IsDBNull(4) ? (int?)null : r.GetInt32(4),
                        r.IsDBNull(5) ? (int?)null : r.GetInt32(5),
                        r.IsDBNull(6) ? null : r.GetString(6),
                        r.GetInt64(7) == 1,
                        r.GetInt32(8),
                        r.GetInt32(9),
                        r.IsDBNull(10) ? null : r.GetString(10)));
                }
            }

            var items = new List<BookSummaryDto>(rawBooks.Count);
            foreach (var b in rawBooks)
            {
                var authors = await GetBookAuthorsAsync(conn, b.Id, ct);
                items.Add(new BookSummaryDto(b.Id, b.Baslik, b.Isbn, b.Baski, b.YayinYili, b.BaskiYili, b.Konu, b.Aktif, authors, b.Toplam, b.Rafta, b.RafNo));
            }

            return BuildPage(items, page, pageSize, total);
        }, ct);
    }

    public async Task<BookDetailDto> GetBookByIdAsync(long bookId, CancellationToken ct)
    {
        return await _db.ExecuteReadAsync(conn => ReadBookDetailAsync(conn, bookId, ct), ct);
    }

    public async Task<BookDetailDto> CreateBookAsync(string accountId, CreateBookRequest request, CancellationToken ct)
    {
        ValidateBookFields(request.Baslik, request.Isbn, request.Baski, request.YayinYili, request.BaskiYili, request.Konu);
        var cleanIsbn = string.IsNullOrWhiteSpace(request.Isbn) ? null : request.Isbn.Trim().ToUpperInvariant();
        var authorIds = (request.YazarIds ?? []).Distinct().ToList();

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await EnsureAuthorsExistAsync(conn, authorIds, ct);

            await using var ins = conn.CreateSql("""
                INSERT INTO Kitap (Baslik, Isbn, Baski, Yayin_Yili, Baski_Yili, Konu, Aktif)
                VALUES (@baslik, @isbn, @baski, @yil, @baskiYil, @konu, 1);
                """)
                .Param("@baslik", request.Baslik.Trim())
                .Param("@isbn", cleanIsbn)
                .Param("@baski", string.IsNullOrWhiteSpace(request.Baski) ? null : request.Baski.Trim())
                .Param("@yil", request.YayinYili)
                .Param("@baskiYil", request.BaskiYili)
                .Param("@konu", string.IsNullOrWhiteSpace(request.Konu) ? null : request.Konu.Trim());
            await ins.ExecuteNonQueryAsync(ct);
            var bookId = await conn.LastInsertRowIdAsync();

            foreach (var aid in authorIds)
            {
                await using var link = conn.CreateSql("INSERT INTO Kitap_Yazar (Kitap_Id, Yazar_Id) VALUES (@k, @y);")
                    .Param("@k", bookId)
                    .Param("@y", aid);
                await link.ExecuteNonQueryAsync(ct);
            }

            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Kitap", bookId.ToString(), "Olustur", _clock.UtcNowUnix,
                new { baslik = request.Baslik.Trim(), isbn = cleanIsbn, yazarIds = authorIds });

            return await ReadBookDetailAsync(conn, bookId, ct);
        }, ct);
    }

    public Task<BookDetailDto> SetBookSummaryAsync(string accountId, long bookId, SetBookSummaryRequest request, CancellationToken ct)
    {
        var summary = request.Ozet?.Trim();
        if (summary is { Length: 0 or > 2500 } || summary?.Contains('\0') == true)
            throw ApiException.ValidationField("ozet", "Özet 1 ile 2500 karakter arasında olmalıdır.");

        return _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using var update = conn.CreateSql("""
                UPDATE Kitap SET Ozet = @summary WHERE Kitap_Id = @id AND Ozet IS NOT @summary;
                """).Param("@summary", summary).Param("@id", bookId);
            if (await update.ExecuteNonQueryAsync(ct) > 0)
            {
                await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Kitap", bookId.ToString(), "Guncelle",
                    _clock.UtcNowUnix, new { ozetSilindi = summary == null, ozetUzunlugu = summary?.Length ?? 0 });
            }
            return await ReadBookDetailAsync(conn, bookId, ct);
        }, ct);
    }

    public Task SetAvailabilityAsync(string accountId, long bookId, SetBookAvailabilityRequest request, CancellationToken ct) =>
        _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using var command = conn.CreateSql("""
                UPDATE Kitap SET Aktif = @active WHERE Kitap_Id = @id AND Aktif <> @active;
                """).Param("@active", request.Aktif ? 1 : 0).Param("@id", bookId);
            if (await command.ExecuteNonQueryAsync(ct) == 0)
            {
                await using var exists = conn.CreateSql("SELECT 1 FROM Kitap WHERE Kitap_Id = @id;").Param("@id", bookId);
                if (await exists.ExecuteScalarAsync(ct) is null)
                    throw ApiException.NotFound($"Kitap bulunamadı (#{bookId}).");
                return false;
            }

            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Kitap", bookId.ToString(), "Guncelle", _clock.UtcNowUnix,
                new { aktif = request.Aktif });
            return true;
        }, ct);

    public async Task<BookDetailDto> UpdateBookAsync(string accountId, long bookId, UpdateBookRequest request, CancellationToken ct)
    {
        ValidateBookFields(request.Baslik, request.Isbn, request.Baski, request.YayinYili, request.BaskiYili, request.Konu);
        var cleanIsbn = string.IsNullOrWhiteSpace(request.Isbn) ? null : request.Isbn.Trim().ToUpperInvariant();
        var authorIds = (request.YazarIds ?? []).Distinct().ToList();

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await EnsureAuthorsExistAsync(conn, authorIds, ct);

            await using var upd = conn.CreateSql("""
                UPDATE Kitap
                SET Baslik = @baslik, Isbn = @isbn, Baski = @baski, Yayin_Yili = @yil, Baski_Yili = @baskiYil, Konu = @konu, Aktif = @aktif
                WHERE Kitap_Id = @id;
                """)
                .Param("@baslik", request.Baslik.Trim())
                .Param("@isbn", cleanIsbn)
                .Param("@baski", string.IsNullOrWhiteSpace(request.Baski) ? null : request.Baski.Trim())
                .Param("@yil", request.YayinYili)
                .Param("@baskiYil", request.BaskiYili)
                .Param("@konu", string.IsNullOrWhiteSpace(request.Konu) ? null : request.Konu.Trim())
                .Param("@aktif", request.Aktif ? 1 : 0)
                .Param("@id", bookId);

            if (await upd.ExecuteNonQueryAsync(ct) == 0)
                throw ApiException.NotFound($"Kitap bulunamadı (#{bookId}).");

            await using (var del = conn.CreateSql("DELETE FROM Kitap_Yazar WHERE Kitap_Id = @k;").Param("@k", bookId))
                await del.ExecuteNonQueryAsync(ct);

            foreach (var aid in authorIds)
            {
                await using var link = conn.CreateSql("INSERT INTO Kitap_Yazar (Kitap_Id, Yazar_Id) VALUES (@k, @y);")
                    .Param("@k", bookId)
                    .Param("@y", aid);
                await link.ExecuteNonQueryAsync(ct);
            }

            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Kitap", bookId.ToString(), "Guncelle", _clock.UtcNowUnix,
                new { baslik = request.Baslik.Trim(), aktif = request.Aktif, yazarIds = authorIds });

            return await ReadBookDetailAsync(conn, bookId, ct);
        }, ct);
    }

    // ==================== COPIES ====================

    public async Task<IReadOnlyList<CopyStatusDto>> GetBookCopiesAsync(long bookId, CancellationToken ct)
    {
        return await _db.ExecuteReadAsync(async conn =>
        {
            await using (var exists = conn.CreateSql("SELECT 1 FROM Kitap WHERE Kitap_Id = @id;").Param("@id", bookId))
            {
                if (await exists.ExecuteScalarAsync(ct) is null)
                    throw ApiException.NotFound($"Kitap bulunamadı (#{bookId}).");
            }

            var list = new List<CopyStatusDto>();
            await using var cmd = conn.CreateSql("""
                SELECT Nusha_Id, Kitap_Id, Barkod, Raf_No, Fiziksel_Durum, Durum, Son_Teslim
                FROM V_Nusha_Durumu
                WHERE Kitap_Id = @id
                ORDER BY Barkod COLLATE TR_CI ASC;
                """).Param("@id", bookId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(ReadCopyStatus(r));
            }
            return list;
        }, ct);
    }

    public async Task<CopyStatusDto> CreateCopyAsync(string accountId, long bookId, CreateCopyRequest request, CancellationToken ct)
    {
        var barkod = request.Barkod?.Trim() ?? string.Empty;
        var rafNo = request.RafNo?.Trim() ?? string.Empty;
        var fiziksel = string.IsNullOrWhiteSpace(request.FizikselDurum) ? PhysicalStates.Kullanilabilir : request.FizikselDurum.Trim();

        if (barkod.Length is < 1 or > 30)
            throw ApiException.ValidationField("barkod", "Barkod 1 ile 30 karakter arasında olmalıdır.");
        if (rafNo.Length is < 1 or > 40)
            throw ApiException.ValidationField("rafNo", "Raf numarası 1 ile 40 karakter arasında olmalıdır.");
        if (!PhysicalStates.IsValid(fiziksel))
            throw ApiException.ValidationField("fizikselDurum", "Geçersiz fiziksel durum.");

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using (var exists = conn.CreateSql("SELECT 1 FROM Kitap WHERE Kitap_Id = @id;").Param("@id", bookId))
            {
                if (await exists.ExecuteScalarAsync(ct) is null)
                    throw ApiException.NotFound($"Kitap bulunamadı (#{bookId}).");
            }

            await using var ins = conn.CreateSql("""
                INSERT INTO Nusha (Kitap_Id, Barkod, Raf_No, Fiziksel_Durum)
                VALUES (@k, @b, @r, @f);
                """)
                .Param("@k", bookId)
                .Param("@b", barkod)
                .Param("@r", rafNo)
                .Param("@f", fiziksel);
            await ins.ExecuteNonQueryAsync(ct);
            var copyId = await conn.LastInsertRowIdAsync();

            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Nusha", copyId.ToString(), "Olustur", _clock.UtcNowUnix,
                new { kitapId = bookId, barkod, rafNo, fizikselDurum = fiziksel });

            return await ReadCopyStatusByIdAsync(conn, copyId, ct);
        }, ct);
    }

    public async Task<CopyStatusDto> UpdateCopyAsync(string accountId, long copyId, UpdateCopyRequest request, CancellationToken ct)
    {
        var rafNo = request.RafNo?.Trim() ?? string.Empty;
        var fiziksel = request.FizikselDurum?.Trim() ?? string.Empty;

        if (rafNo.Length is < 1 or > 40)
            throw ApiException.ValidationField("rafNo", "Raf numarası 1 ile 40 karakter arasında olmalıdır.");
        if (!PhysicalStates.IsValid(fiziksel))
            throw ApiException.ValidationField("fizikselDurum", "Geçersiz fiziksel durum.");

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using var upd = conn.CreateSql("UPDATE Nusha SET Raf_No = @r, Fiziksel_Durum = @f WHERE Nusha_Id = @id;")
                .Param("@r", rafNo)
                .Param("@f", fiziksel)
                .Param("@id", copyId);
            if (await upd.ExecuteNonQueryAsync(ct) == 0)
                throw ApiException.NotFound($"Nüsha bulunamadı (#{copyId}).");

            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Nusha", copyId.ToString(), "Guncelle", _clock.UtcNowUnix,
                new { rafNo, fizikselDurum = fiziksel });

            return await ReadCopyStatusByIdAsync(conn, copyId, ct);
        }, ct);
    }

    public async Task<CopyLookupDto> LookupCopyByBarcodeAsync(string barkod, CancellationToken ct)
    {
        var clean = barkod?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(clean))
            throw ApiException.ValidationField("barkod", "Barkod boş olamaz.");

        var today = _clock.TodayIstanbul;

        return await _db.ExecuteReadAsync(async conn =>
        {
            CopyStatusDto copy;
            string bookTitle;
            string? isbn;
            bool bookActive;

            await using (var cmd = conn.CreateSql("""
                SELECT V.Nusha_Id, V.Kitap_Id, V.Barkod, V.Raf_No, V.Fiziksel_Durum, V.Durum, V.Son_Teslim,
                       K.Baslik, K.Isbn, K.Aktif
                FROM V_Nusha_Durumu V
                JOIN Kitap K ON K.Kitap_Id = V.Kitap_Id
                WHERE V.Barkod = @b;
                """).Param("@b", clean))
            await using (var r = await cmd.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct))
                    throw ApiException.NotFound($"Barkod bulunamadı: {clean}");

                copy = ReadCopyStatus(r);
                bookTitle = r.GetString(7);
                isbn = r.IsDBNull(8) ? null : r.GetString(8);
                bookActive = r.GetInt64(9) == 1;
            }

            OpenLoanBriefDto? openLoan = null;
            await using (var lCmd = conn.CreateSql("""
                SELECT O.Odunc_Id, O.Uye_Id, U.Kart_No, U.Ad_Soyad, O.Verilis_Tarihi, O.Son_Teslim, O.Gunluk_Ceza_Kurus
                FROM Odunc O
                JOIN Uye U ON U.Uye_Id = O.Uye_Id
                WHERE O.Nusha_Id = @nid AND O.Iade_Zamani IS NULL;
                """).Param("@nid", copy.NushaId))
            await using (var lr = await lCmd.ExecuteReaderAsync(ct))
            {
                if (await lr.ReadAsync(ct))
                {
                    var sonTeslim = lr.GetString(5);
                    var dailyFine = lr.GetInt64(6);
                    var overdue = LibraryClock.CalculateOverdueDays(sonTeslim, today);
                    openLoan = new OpenLoanBriefDto(
                        lr.GetInt64(0),
                        lr.GetInt64(1),
                        lr.GetString(2),
                        lr.GetString(3),
                        lr.GetString(4),
                        sonTeslim,
                        overdue,
                        overdue * dailyFine);
                }
            }

            return new CopyLookupDto(copy, bookTitle, isbn, bookActive, openLoan);
        }, ct);
    }

    // ==================== HELPERS ====================

    private static void ValidateBookFields(string? baslik, string? isbn, string? baski, int? yayinYili, int? baskiYili, string? konu)
    {
        var errors = new Dictionary<string, string[]>();
        var title = baslik?.Trim() ?? string.Empty;
        if (title.Length is < 1 or > 200)
            errors["baslik"] = ["Başlık 1 ile 200 karakter arasında olmalıdır."];
        if (!string.IsNullOrWhiteSpace(isbn))
        {
            var c = isbn.Trim().ToUpperInvariant();
            var valid13 = c.Length == 13 && c.All(char.IsAsciiDigit);
            var valid10 = c.Length == 10 && c[..9].All(char.IsAsciiDigit) && (char.IsAsciiDigit(c[9]) || c[9] == 'X');
            if (!valid13 && !valid10)
                errors["isbn"] = ["ISBN 10 veya 13 haneli geçerli biçimde olmalıdır."];
        }
        if (baski is not null && baski.Trim().Length > 80)
            errors["baski"] = ["Baskı en fazla 80 karakter olabilir."];
        if (yayinYili.HasValue && yayinYili.Value is < 1 or > 9999)
            errors["yayinYili"] = ["Yayın yılı 1 ile 9999 arasında olmalıdır."];
        if (baskiYili.HasValue && baskiYili.Value is < 1 or > 9999)
            errors["baskiYili"] = ["Baskı yılı 1 ile 9999 arasında olmalıdır."];
        if (konu is not null && konu.Trim().Length > 100)
            errors["konu"] = ["Konu en fazla 100 karakter olabilir."];

        if (errors.Count > 0)
            throw ApiException.Validation("Kitap alanları geçersiz.", errors);
    }

    private static async Task EnsureAuthorsExistAsync(SqliteConnection conn, IReadOnlyList<long> authorIds, CancellationToken ct)
    {
        foreach (var aid in authorIds)
        {
            await using var cmd = conn.CreateSql("SELECT 1 FROM Yazar WHERE Yazar_Id = @id;").Param("@id", aid);
            if (await cmd.ExecuteScalarAsync(ct) is null)
                throw ApiException.NotFound($"Yazar bulunamadı (#{aid}).");
        }
    }

    private static async Task<IReadOnlyList<AuthorRefDto>> GetBookAuthorsAsync(SqliteConnection conn, long bookId, CancellationToken ct)
    {
        var list = new List<AuthorRefDto>();
        await using var cmd = conn.CreateSql("""
            SELECT Y.Yazar_Id, Y.Ad_Soyad, Y.Aktif
            FROM Yazar Y
            JOIN Kitap_Yazar KY ON KY.Yazar_Id = Y.Yazar_Id
            WHERE KY.Kitap_Id = @id
            ORDER BY Y.Ad_Soyad COLLATE TR_CI ASC;
            """).Param("@id", bookId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new AuthorRefDto(r.GetInt64(0), r.GetString(1)) { Aktif = r.GetInt64(2) == 1 });
        return list;
    }

    private static async Task<BookDetailDto> ReadBookDetailAsync(SqliteConnection conn, long bookId, CancellationToken ct)
    {
        await using var cmd = conn.CreateSql("""
            SELECT K.Kitap_Id, K.Baslik, K.Isbn, K.Baski, K.Yayin_Yili, K.Baski_Yili, K.Konu, K.Aktif,
                   (SELECT COUNT(1) FROM V_Nusha_Durumu VN WHERE VN.Kitap_Id = K.Kitap_Id) AS ToplamNusha,
                   (SELECT COUNT(1) FROM V_Nusha_Durumu VN WHERE VN.Kitap_Id = K.Kitap_Id AND VN.Durum = 'rafta') AS RaftakiNusha,
                   K.Ozet
            FROM Kitap K
            WHERE K.Kitap_Id = @id;
            """).Param("@id", bookId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw ApiException.NotFound($"Kitap bulunamadı (#{bookId}).");

        var id = r.GetInt64(0);
        var baslik = r.GetString(1);
        var isbn = r.IsDBNull(2) ? null : r.GetString(2);
        var baski = r.IsDBNull(3) ? null : r.GetString(3);
        var yil = r.IsDBNull(4) ? (int?)null : r.GetInt32(4);
        var baskiYil = r.IsDBNull(5) ? (int?)null : r.GetInt32(5);
        var konu = r.IsDBNull(6) ? null : r.GetString(6);
        var aktif = r.GetInt64(7) == 1;
        var toplam = r.GetInt32(8);
        var rafta = r.GetInt32(9);
        var ozet = r.IsDBNull(10) ? null : r.GetString(10);
        await r.CloseAsync();

        var authors = await GetBookAuthorsAsync(conn, id, ct);
        return new BookDetailDto(id, baslik, isbn, baski, yil, baskiYil, konu, aktif, authors, toplam, rafta, ozet);
    }

    private static async Task<CopyStatusDto> ReadCopyStatusByIdAsync(SqliteConnection conn, long copyId, CancellationToken ct)
    {
        await using var cmd = conn.CreateSql("""
            SELECT Nusha_Id, Kitap_Id, Barkod, Raf_No, Fiziksel_Durum, Durum, Son_Teslim
            FROM V_Nusha_Durumu
            WHERE Nusha_Id = @id;
            """).Param("@id", copyId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw ApiException.NotFound($"Nüsha bulunamadı (#{copyId}).");
        return ReadCopyStatus(r);
    }

    private static CopyStatusDto ReadCopyStatus(SqliteDataReader r) =>
        new(
            r.GetInt64(0),
            r.GetInt64(1),
            r.GetString(2),
            r.GetString(3),
            r.GetString(4),
            r.GetString(5),
            r.IsDBNull(6) ? null : r.GetString(6));

    private static void BindBookFilters(SqliteCommand cmd, string? q, string? konu, long? authorId, bool? aktif)
    {
        if (!string.IsNullOrWhiteSpace(q)) cmd.Param("@q", q);
        if (!string.IsNullOrWhiteSpace(konu)) cmd.Param("@konu", konu);
        if (authorId.HasValue) cmd.Param("@authorId", authorId.Value);
        if (aktif.HasValue) cmd.Param("@aktif", aktif.Value ? 1 : 0);
    }

    public static (int Page, int PageSize) NormalizePage(int page, int pageSize)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 20;
        if (pageSize > 100) pageSize = 100;
        return (page, pageSize);
    }

    public static PagedResult<T> BuildPage<T>(IReadOnlyList<T> items, int page, int pageSize, int total)
    {
        var totalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSize);
        return new PagedResult<T>(items, page, pageSize, total, totalPages);
    }
}
