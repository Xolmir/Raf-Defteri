// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RafDefteri.Contracts;
using RafDefteri.Server.Data;
using RafDefteri.Server.Infrastructure;

namespace RafDefteri.Server.Services;

public sealed class CirculationService
{
    private readonly SqliteDb _db;
    private readonly ILibraryClock _clock;

    public CirculationService(SqliteDb db, ILibraryClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<PagedResult<LoanListItemDto>> GetLoansAsync(
        string? status, string? cardNumber, string? barcode, long? memberId, int page, int pageSize, CancellationToken ct,
        string? q = null, long? loanId = null, string? konu = null)
    {
        (page, pageSize) = CatalogService.NormalizePage(page, pageSize);
        var today = _clock.TodayIstanbul;
        var todayIso = _clock.TodayIstanbulIso;

        return await _db.ExecuteReadAsync(async conn =>
        {
            var where = new List<string> { "1 = 1" };
            switch (status?.Trim().ToLowerInvariant())
            {
                case "open":
                    where.Add("O.Iade_Zamani IS NULL");
                    break;
                case "overdue":
                    where.Add("O.Iade_Zamani IS NULL AND O.Son_Teslim < @today");
                    break;
                case "lost":
                    where.Add("O.Iade_Zamani IS NULL AND N.Fiziksel_Durum = 'kayip'");
                    break;
                case "returned":
                    where.Add("O.Iade_Zamani IS NOT NULL");
                    break;
            }

            if (!string.IsNullOrWhiteSpace(cardNumber))
                where.Add("instr(tr_norm(U.Kart_No), tr_norm(@card)) > 0");
            if (!string.IsNullOrWhiteSpace(barcode))
                where.Add("instr(tr_norm(N.Barkod), tr_norm(@barcode)) > 0");
            if (memberId.HasValue)
                where.Add("O.Uye_Id = @mid");

            if (!string.IsNullOrWhiteSpace(konu))
                where.Add("tr_norm(K.Konu) = tr_norm(@konu)");
            if (loanId.HasValue)
                where.Add("O.Odunc_Id = @loan");
            if (!string.IsNullOrWhiteSpace(q))
                where.Add("""
                    (instr(tr_norm(U.Kart_No), tr_norm(@q)) > 0 OR instr(tr_norm(U.Ad_Soyad), tr_norm(@q)) > 0
                     OR instr(tr_norm(N.Barkod), tr_norm(@q)) > 0 OR instr(tr_norm(K.Baslik), tr_norm(@q)) > 0)
                    """);
            var whereSql = string.Join(" AND ", where);

            await using var cnt = conn.CreateSql($"""
                SELECT COUNT(1)
                FROM Odunc O
                JOIN Uye U ON U.Uye_Id = O.Uye_Id
                JOIN Nusha N ON N.Nusha_Id = O.Nusha_Id
                JOIN Kitap K ON K.Kitap_Id = N.Kitap_Id
                WHERE {whereSql};
                """);
            BindLoanFilters(cnt, todayIso, cardNumber, barcode, memberId, q, loanId, konu);
            var total = Convert.ToInt32(await cnt.ExecuteScalarAsync(ct));

            var items = new List<LoanListItemDto>();
            await using var cmd = conn.CreateSql($"""
                SELECT O.Odunc_Id, O.Istek_Id, O.Uye_Id, U.Kart_No, U.Ad_Soyad,
                       O.Nusha_Id, N.Barkod, N.Kitap_Id, K.Baslik, N.Fiziksel_Durum,
                       O.Veren_Id, PV.Ad_Soyad, O.Iade_Alan_Id, PI.Ad_Soyad,
                       O.Verilis_Zamani, O.Verilis_Tarihi, O.Son_Teslim, O.Iade_Zamani,
                       O.Gunluk_Ceza_Kurus, B.Borc_Id, B.Tutar_Kurus,
                       CASE WHEN O.Iade_Zamani IS NOT NULL THEN (
                           SELECT json_extract(IK.Ayrinti, '$.yeniFizikselDurum')
                           FROM Islem_Kaydi IK WHERE IK.Varlik = 'Odunc' AND IK.Islem = 'Iade'
                               AND IK.Varlik_Id = CAST(O.Odunc_Id AS TEXT)
                           ORDER BY IK.Islem_Kaydi_Id DESC LIMIT 1
                       ) END
                FROM Odunc O
                JOIN Uye U ON U.Uye_Id = O.Uye_Id
                JOIN Nusha N ON N.Nusha_Id = O.Nusha_Id
                JOIN Kitap K ON K.Kitap_Id = N.Kitap_Id
                JOIN Personel PV ON PV.Personel_Id = O.Veren_Id
                LEFT JOIN Personel PI ON PI.Personel_Id = O.Iade_Alan_Id
                LEFT JOIN Borc B ON B.Odunc_Id = O.Odunc_Id
                WHERE {whereSql}
                ORDER BY O.Verilis_Zamani DESC, O.Odunc_Id DESC
                LIMIT @limit OFFSET @offset;
                """)
                .Param("@limit", pageSize)
                .Param("@offset", (page - 1) * pageSize);
            BindLoanFilters(cmd, todayIso, cardNumber, barcode, memberId, q, loanId, konu);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var sonTeslim = r.GetString(16);
                var iadeZamani = r.IsDBNull(17) ? (long?)null : r.GetInt64(17);
                var daily = r.GetInt64(18);
                var borcId = r.IsDBNull(19) ? (long?)null : r.GetInt64(19);
                var settled = r.IsDBNull(20) ? (long?)null : r.GetInt64(20);

                int overdueDays;
                long fine;
                if (iadeZamani is null)
                {
                    overdueDays = LibraryClock.CalculateOverdueDays(sonTeslim, today);
                    fine = overdueDays * daily;
                }
                else
                {
                    fine = settled ?? 0;
                    overdueDays = daily > 0 ? (int)(fine / daily) : 0;
                }

                items.Add(new LoanListItemDto(
                    r.GetInt64(0),
                    r.GetString(1),
                    r.GetInt64(2),
                    r.GetString(3),
                    r.GetString(4),
                    r.GetInt64(5),
                    r.GetString(6),
                    r.GetInt64(7),
                    r.GetString(8),
                    r.GetString(9),
                    r.GetInt64(10),
                    r.GetString(11),
                    r.IsDBNull(12) ? null : r.GetInt64(12),
                    r.IsDBNull(13) ? null : r.GetString(13),
                    r.GetInt64(14),
                    r.GetString(15),
                    sonTeslim,
                    iadeZamani,
                    daily,
                    overdueDays,
                    fine,
                    borcId) { IadeFizikselDurum = r.IsDBNull(21) ? null : r.GetString(21) });
            }

            return CatalogService.BuildPage(items, page, pageSize, total);
        }, ct);
    }

    public async Task<LoanListItemDto> GetLoanAsync(long loanId, CancellationToken ct) =>
        (await GetLoansAsync(null, null, null, null, 1, 1, ct, loanId: loanId)).Items.SingleOrDefault()
        ?? throw ApiException.NotFound($"Ödünç kaydı bulunamadı (#{loanId}).");

    public async Task<(LoanCreatedDto Loan, bool IsReplay)> CreateLoanAsync(string staffAccountId, CreateLoanRequest request, CancellationToken ct)
    {
        var reqId = request.RequestId?.Trim() ?? string.Empty;
        var card = request.CardNumber?.Trim() ?? string.Empty;
        var barcode = request.Barcode?.Trim() ?? string.Empty;

        var errors = new Dictionary<string, string[]>();
        if (!Guid.TryParseExact(reqId, "D", out _))
            errors["requestId"] = ["requestId 36 karakterlik geçerli bir UUID olmalıdır."];
        if (string.IsNullOrEmpty(card))
            errors["cardNumber"] = ["Kart numarası zorunludur."];
        if (string.IsNullOrEmpty(barcode))
            errors["barcode"] = ["Barkod zorunludur."];
        if (request.SureGun is < 1 or > 36500)
            errors["sureGun"] = ["Ödünç süresi 1 ile 36500 gün arasında olmalıdır."];
        if (errors.Count > 0)
            throw ApiException.Validation("Ödünç isteği geçersiz.", errors);

        var today = _clock.TodayIstanbul;
        var todayIso = _clock.TodayIstanbulIso;
        var nowUnix = _clock.UtcNowUnix;

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            // 1. Idempotency check FIRST inside BEGIN IMMEDIATE
            await using (var idem = conn.CreateSql("""
                SELECT O.Odunc_Id, O.Istek_Id, O.Uye_Id, U.Kart_No, O.Nusha_Id, N.Barkod, K.Baslik,
                       O.Verilis_Zamani, O.Verilis_Tarihi, O.Son_Teslim, O.Gunluk_Ceza_Kurus,
                       (SELECT json_extract(IK.Ayrinti, '$.ozelSureGun') FROM Islem_Kaydi IK
                        WHERE IK.Varlik = 'Odunc' AND IK.Varlik_Id = CAST(O.Odunc_Id AS TEXT)
                          AND IK.Islem = 'Olustur' LIMIT 1)
                FROM Odunc O
                JOIN Uye U ON U.Uye_Id = O.Uye_Id
                JOIN Nusha N ON N.Nusha_Id = O.Nusha_Id
                JOIN Kitap K ON K.Kitap_Id = N.Kitap_Id
                WHERE O.Istek_Id = @reqId;
                """).Param("@reqId", reqId))
            await using (var r = await idem.ExecuteReaderAsync(ct))
            {
                if (await r.ReadAsync(ct))
                {
                    var existingCard = r.GetString(3);
                    var existingBarcode = r.GetString(5);
                    // Legacy loans omitted the override. Never recompute a replay from today's rule.
                    int? originalOverride = r.IsDBNull(11) ? null : r.GetInt32(11);
                    if (originalOverride != request.SureGun ||
                        !string.Equals(existingCard, card, StringComparison.Ordinal) ||
                        !string.Equals(existingBarcode, barcode, StringComparison.Ordinal))
                    {
                        throw ApiException.Conflict(ErrorCodes.RequestIdConflict,
                            "İstek kimliği çakışması",
                            "Aynı requestId farklı kart numarası, barkod veya ödünç süresi ile daha önce kullanılmış.");
                    }

                    var replay = new LoanCreatedDto(
                        r.GetInt64(0), r.GetString(1), r.GetInt64(2), existingCard,
                        r.GetInt64(4), existingBarcode, r.GetString(6),
                        r.GetInt64(7), r.GetString(8), r.GetString(9), r.GetInt64(10));
                    return (replay, true);
                }
            }

            // 2. Active staff check
            var staffId = await RequireActiveStaffIdAsync(conn, staffAccountId, ct);

            // 3. Member check
            long uyeId, uyeTuruId;
            string uyeDurum;
            await using (var mCmd = conn.CreateSql("SELECT Uye_Id, Uye_Turu_Id, Durum FROM Uye WHERE Kart_No = @c;").Param("@c", card))
            await using (var r = await mCmd.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct))
                    throw ApiException.NotFound($"Kart numarası bulunamadı: {card}");
                uyeId = r.GetInt64(0);
                uyeTuruId = r.GetInt64(1);
                uyeDurum = r.GetString(2);
            }

            if (uyeDurum != MemberStatuses.Aktif)
                throw ApiException.Conflict(ErrorCodes.MemberNotActive, "Üye uygun değil", $"Üyenin durumu '{uyeDurum}' olduğu için ödünç verilemez.");

            // 4. Approved rule check
            long kuralId, dailyFineKurus, debtLimitKurus;
            int maxBooks, sureGun, maxWarnings;
            bool approved;
            await using (var kCmd = conn.CreateSql("""
                SELECT Kural_Id, Max_Kitap, Sure_Gun, Gunluk_Ceza_Kurus, Borc_Siniri_Kurus, Max_Ihtar, Onayli
                FROM Kural WHERE Uye_Turu_Id = @ut;
                """).Param("@ut", uyeTuruId))
            await using (var r = await kCmd.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct))
                    throw ApiException.Conflict(ErrorCodes.RuleNotApproved, "Kural bulunamadı", "Üye türü için tanımlı bir ödünç kuralı yok.");
                kuralId = r.GetInt64(0);
                maxBooks = r.GetInt32(1);
                sureGun = request.SureGun ?? r.GetInt32(2);
                dailyFineKurus = r.GetInt64(3);
                debtLimitKurus = r.GetInt64(4);
                maxWarnings = r.GetInt32(5);
                approved = r.GetInt64(6) == 1;
            }

            if (!approved)
                throw ApiException.Conflict(ErrorCodes.RuleNotApproved, "Kural onaylı değil", "Üye türünün ödünç kuralı henüz yönetici tarafından onaylanmamış.");

            // 5. Copy & Book availability check
            long nushaId;
            string fizikselDurum, bookTitle;
            bool bookActive;
            await using (var cCmd = conn.CreateSql("""
                SELECT N.Nusha_Id, N.Fiziksel_Durum, K.Aktif, K.Baslik
                FROM Nusha N
                JOIN Kitap K ON K.Kitap_Id = N.Kitap_Id
                WHERE N.Barkod = @b;
                """).Param("@b", barcode))
            await using (var r = await cCmd.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct))
                    throw ApiException.NotFound($"Barkod bulunamadı: {barcode}");
                nushaId = r.GetInt64(0);
                fizikselDurum = r.GetString(1);
                bookActive = r.GetInt64(2) == 1;
                bookTitle = r.GetString(3);
            }

            if (!bookActive)
                throw ApiException.Conflict(ErrorCodes.BookInactive, "Kitap pasif", "Bu kitap pasif durumda olduğu için ödünç verilemez.");

            if (fizikselDurum != PhysicalStates.Kullanilabilir)
                throw ApiException.Conflict(ErrorCodes.CopyUnavailable, "Nüsha uygun değil", $"Nüshanın fiziksel durumu '{fizikselDurum}'.");

            await using (var openChk = conn.CreateSql("SELECT 1 FROM Odunc WHERE Nusha_Id = @nid AND Iade_Zamani IS NULL;").Param("@nid", nushaId))
            {
                if (await openChk.ExecuteScalarAsync(ct) is not null)
                    throw ApiException.Conflict(ErrorCodes.CopyUnavailable, "Nüsha ödünçte", "Bu nüsha şu anda başka bir ödünçte.");
            }

            // 6. Book limit & warning limit checks
            await using (var cntBooks = conn.CreateSql("SELECT COUNT(1) FROM Odunc WHERE Uye_Id = @uid AND Iade_Zamani IS NULL;").Param("@uid", uyeId))
            {
                var openCount = Convert.ToInt32(await cntBooks.ExecuteScalarAsync(ct));
                if (openCount >= maxBooks)
                    throw ApiException.Conflict(ErrorCodes.MaxLoansReached, "Kitap limiti dolu", $"Üye en fazla {maxBooks} açık ödünç alabilir.");
            }

            if (maxWarnings > 0)
            {
                await using var cntWarn = conn.CreateSql("SELECT COUNT(1) FROM Ihtar WHERE Uye_Id = @uid AND Aktif = 1;").Param("@uid", uyeId);
                var activeWarnings = Convert.ToInt32(await cntWarn.ExecuteScalarAsync(ct));
                if (activeWarnings >= maxWarnings)
                    throw ApiException.Conflict(ErrorCodes.MaxWarningsReached, "İhtar sınırı aşıldı", $"Üyenin {activeWarnings} aktif ihtarı var (sınır: {maxWarnings}).");
            }

            // 7. Debt limit check (settled remaining + open overdue estimate)
            long settledRemaining;
            await using (var dCmd = conn.CreateSql("SELECT COALESCE(SUM(Kalan_Kurus), 0) FROM V_Kesin_Borc WHERE Uye_Id = @uid;").Param("@uid", uyeId))
                settledRemaining = Convert.ToInt64(await dCmd.ExecuteScalarAsync(ct));

            var openEstimate = await MemberAndRuleService.ComputeOpenOverdueEstimateAsync(conn, uyeId, today, ct);
            var totalEffectiveDebt = settledRemaining + openEstimate;
            if (totalEffectiveDebt > debtLimitKurus)
            {
                throw ApiException.Conflict(ErrorCodes.DebtLimitExceeded,
                    "Borç sınırı aşıldı",
                    $"Üyenin etkin borcu ({totalEffectiveDebt} kuruş) sınırı ({debtLimitKurus} kuruş) aşıyor.");
            }

            // 8. Insert loan with immutable snapshot of Son_Teslim & Gunluk_Ceza_Kurus
            var dueIso = today.AddDays(sureGun).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            await using var ins = conn.CreateSql("""
                INSERT INTO Odunc (Istek_Id, Uye_Id, Nusha_Id, Kural_Id, Veren_Id, Verilis_Zamani, Verilis_Tarihi, Son_Teslim, Gunluk_Ceza_Kurus)
                VALUES (@req, @uid, @nid, @kid, @vid, @vz, @vt, @st, @gc);
                """)
                .Param("@req", reqId)
                .Param("@uid", uyeId)
                .Param("@nid", nushaId)
                .Param("@kid", kuralId)
                .Param("@vid", staffId)
                .Param("@vz", nowUnix)
                .Param("@vt", todayIso)
                .Param("@st", dueIso)
                .Param("@gc", dailyFineKurus);
            await ins.ExecuteNonQueryAsync(ct);
            var loanId = await conn.LastInsertRowIdAsync();

            await DatabaseBootstrapper.WriteAuditAsync(conn, staffAccountId, "Odunc", loanId.ToString(), "Olustur", nowUnix,
                new { requestId = reqId, uyeId, cardNumber = card, nushaId, barcode, sureGun, ozelSureGun = request.SureGun, sonTeslim = dueIso, gunlukCezaKurus = dailyFineKurus });

            var created = new LoanCreatedDto(loanId, reqId, uyeId, card, nushaId, barcode, bookTitle, nowUnix, todayIso, dueIso, dailyFineKurus);
            return (created, false);
        }, ct);
    }

    public async Task<(LoanReturnResultDto Result, bool IsReplay)> ReturnLoanByIdAsync(
        string staffAccountId, long loanId, ReturnLoanRequest? request, string? idempotencyKey, CancellationToken ct)
    {
        return await ReturnLoanInternalAsync(staffAccountId, loanId, null, request ?? new ReturnLoanRequest(), idempotencyKey, ct);
    }

    public async Task<(LoanReturnResultDto Result, bool IsReplay)> ReturnLoanByBarcodeAsync(
        string staffAccountId, ReturnByBarcodeRequest request, string? idempotencyKey, CancellationToken ct)
    {
        var barcode = request.Barcode?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(barcode))
            throw ApiException.ValidationField("barcode", "Barkod boş olamaz.");

        return await ReturnLoanInternalAsync(
            staffAccountId,
            null,
            barcode,
            new ReturnLoanRequest(request.FizikselDurum, request.Ihtar, request.UyeyiYasakla),
            idempotencyKey,
            ct);
    }

    private async Task<(LoanReturnResultDto Result, bool IsReplay)> ReturnLoanInternalAsync(
        string staffAccountId, long? loanId, string? barcode, ReturnLoanRequest request, string? idempotencyKey, CancellationToken ct)
    {
        var targetPhysical = string.IsNullOrWhiteSpace(request.FizikselDurum)
            ? PhysicalStates.Kullanilabilir
            : request.FizikselDurum.Trim();

        if (!PhysicalStates.IsValidForReturn(targetPhysical))
            throw ApiException.ValidationField("fizikselDurum", "İade sırasında fiziksel durum yalnızca 'kullanilabilir' veya 'hasarli' olabilir.");

        if (request.Ihtar is not null)
        {
            if (!WarningTypes.IsValid(request.Ihtar.Tur))
                throw ApiException.ValidationField("ihtar.tur", "Geçersiz ihtar türü.");
            var desc = request.Ihtar.Aciklama?.Trim() ?? string.Empty;
            if (desc.Length is < 1 or > 500)
                throw ApiException.ValidationField("ihtar.aciklama", "İhtar açıklaması 1..500 karakter arasında olmalıdır.");
        }

        var cleanIdemKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        var today = _clock.TodayIstanbul;
        var nowUnix = _clock.UtcNowUnix;

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            // 1. Persistent Idempotency-Key check FIRST (survives restarts & prevents closing a subsequent loan of the same copy!)
            if (cleanIdemKey is not null)
            {
                await using var idemCmd = conn.CreateSql("""
                    SELECT Ayrinti FROM Islem_Kaydi
                    WHERE Varlik = 'Odunc' AND Islem = 'Iade'
                      AND json_extract(Ayrinti, '$.idempotencyKey') = @key
                    ORDER BY Islem_Kaydi_Id DESC LIMIT 1;
                    """).Param("@key", cleanIdemKey);
                var json = await idemCmd.ExecuteScalarAsync(ct) as string;
                if (json is not null)
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("returnResult", out var resEl))
                    {
                        var replayed = JsonSerializer.Deserialize<LoanReturnResultDto>(resEl.GetRawText());
                        if (replayed is not null)
                            return (replayed, true);
                    }
                }
            }

            var staffId = await RequireActiveStaffIdAsync(conn, staffAccountId, ct);

            // 2. Locate target loan
            long foundLoanId, uyeId, nushaId, dailyFine, uyeTuruId;
            string foundBarcode, sonTeslim, oldPhysical, uyeDurum;
            long? existingReturnTime;

            if (loanId.HasValue)
            {
                await using var lCmd = conn.CreateSql("""
                    SELECT O.Odunc_Id, O.Uye_Id, O.Nusha_Id, N.Barkod, O.Son_Teslim, O.Iade_Zamani,
                           O.Gunluk_Ceza_Kurus, N.Fiziksel_Durum, U.Durum, U.Uye_Turu_Id
                    FROM Odunc O
                    JOIN Nusha N ON N.Nusha_Id = O.Nusha_Id
                    JOIN Uye U ON U.Uye_Id = O.Uye_Id
                    WHERE O.Odunc_Id = @id;
                    """).Param("@id", loanId.Value);
                await using var r = await lCmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                    throw ApiException.NotFound($"Ödünç kaydı bulunamadı (#{loanId.Value}).");

                foundLoanId = r.GetInt64(0);
                uyeId = r.GetInt64(1);
                nushaId = r.GetInt64(2);
                foundBarcode = r.GetString(3);
                sonTeslim = r.GetString(4);
                existingReturnTime = r.IsDBNull(5) ? null : r.GetInt64(5);
                dailyFine = r.GetInt64(6);
                oldPhysical = r.GetString(7);
                uyeDurum = r.GetString(8);
                uyeTuruId = r.GetInt64(9);
            }
            else
            {
                await using var lCmd = conn.CreateSql("""
                    SELECT O.Odunc_Id, O.Uye_Id, O.Nusha_Id, N.Barkod, O.Son_Teslim, O.Iade_Zamani,
                           O.Gunluk_Ceza_Kurus, N.Fiziksel_Durum, U.Durum, U.Uye_Turu_Id
                    FROM Odunc O
                    JOIN Nusha N ON N.Nusha_Id = O.Nusha_Id
                    JOIN Uye U ON U.Uye_Id = O.Uye_Id
                    WHERE N.Barkod = @b AND O.Iade_Zamani IS NULL;
                    """).Param("@b", barcode!);
                await using var r = await lCmd.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct))
                    throw ApiException.NotFound($"Bu barkoda ait açık ödünç bulunamadı: {barcode}");

                foundLoanId = r.GetInt64(0);
                uyeId = r.GetInt64(1);
                nushaId = r.GetInt64(2);
                foundBarcode = r.GetString(3);
                sonTeslim = r.GetString(4);
                existingReturnTime = r.IsDBNull(5) ? null : r.GetInt64(5);
                dailyFine = r.GetInt64(6);
                oldPhysical = r.GetString(7);
                uyeDurum = r.GetString(8);
                uyeTuruId = r.GetInt64(9);
            }

            if (existingReturnTime.HasValue)
                throw ApiException.Conflict(ErrorCodes.LoanAlreadyReturned, "Ödünç zaten iade edilmiş", $"Ödünç #{foundLoanId} daha önce iade edilmiş.");

            // 3. Close loan & update copy physical state (restores 'kayip' back to 'kullanilabilir'/'hasarli')
            await using (var updLoan = conn.CreateSql("UPDATE Odunc SET Iade_Zamani = @z, Iade_Alan_Id = @p WHERE Odunc_Id = @id;")
                             .Param("@z", nowUnix)
                             .Param("@p", staffId)
                             .Param("@id", foundLoanId))
            {
                await updLoan.ExecuteNonQueryAsync(ct);
            }

            if (!string.Equals(oldPhysical, targetPhysical, StringComparison.Ordinal))
            {
                await using var updCopy = conn.CreateSql("UPDATE Nusha SET Fiziksel_Durum = @f WHERE Nusha_Id = @nid;")
                    .Param("@f", targetPhysical)
                    .Param("@nid", nushaId);
                await updCopy.ExecuteNonQueryAsync(ct);
            }

            // 4. Calculate overdue fine & insert Borc with exact Kesinlesme_Zamani = Iade_Zamani
            var overdueDays = LibraryClock.CalculateOverdueDays(sonTeslim, today);
            var fineKurus = overdueDays * dailyFine;
            long? debtId = null;
            if (fineKurus > 0)
            {
                await using var insDebt = conn.CreateSql("""
                    INSERT INTO Borc (Odunc_Id, Tutar_Kurus, Kesinlesme_Zamani)
                    VALUES (@oid, @t, @z);
                    """)
                    .Param("@oid", foundLoanId)
                    .Param("@t", fineKurus)
                    .Param("@z", nowUnix);
                await insDebt.ExecuteNonQueryAsync(ct);
                debtId = await conn.LastInsertRowIdAsync();
            }

            // 5. Optional warning + automatic/manual ban evaluation
            long? createdWarningId = null;
            var autoBanned = false;
            var finalMemberStatus = uyeDurum;

            if (request.Ihtar is not null)
            {
                await using var insW = conn.CreateSql("""
                    INSERT INTO Ihtar (Uye_Id, Odunc_Id, Personel_Id, Tur, Aciklama, Zaman, Aktif)
                    VALUES (@uid, @oid, @pid, @tur, @acik, @z, 1);
                    """)
                    .Param("@uid", uyeId)
                    .Param("@oid", foundLoanId)
                    .Param("@pid", staffId)
                    .Param("@tur", request.Ihtar.Tur)
                    .Param("@acik", request.Ihtar.Aciklama!.Trim())
                    .Param("@z", nowUnix);
                await insW.ExecuteNonQueryAsync(ct);
                createdWarningId = await conn.LastInsertRowIdAsync();

                var (bannedNow, _) = await EvaluateWarningAutoBanAsync(
                    conn, staffAccountId, uyeId, uyeTuruId, request.Ihtar.Tur, finalMemberStatus, nowUnix, ct);
                if (bannedNow)
                {
                    autoBanned = true;
                    finalMemberStatus = MemberStatuses.Yasakli;
                }
            }

            if (request.UyeyiYasakla && finalMemberStatus != MemberStatuses.Yasakli)
            {
                await using var banCmd = conn.CreateSql("UPDATE Uye SET Durum = 'yasakli' WHERE Uye_Id = @uid;").Param("@uid", uyeId);
                await banCmd.ExecuteNonQueryAsync(ct);
                finalMemberStatus = MemberStatuses.Yasakli;
                await DatabaseBootstrapper.WriteAuditAsync(conn, staffAccountId, "Uye", uyeId.ToString(), "Yasakla", nowUnix,
                    new { oduncId = foundLoanId, neden = "IadeSirasindaGorevliKarari" });
            }

            var result = new LoanReturnResultDto(
                foundLoanId, nushaId, foundBarcode, uyeId, nowUnix,
                overdueDays, fineKurus, debtId, targetPhysical,
                createdWarningId, finalMemberStatus, autoBanned)
            {
                YeniYasakUygulandi = uyeDurum != MemberStatuses.Yasakli && finalMemberStatus == MemberStatuses.Yasakli
            };

            await DatabaseBootstrapper.WriteAuditAsync(conn, staffAccountId, "Odunc", foundLoanId.ToString(), "Iade", nowUnix,
                new
                {
                    idempotencyKey = cleanIdemKey,
                    eskiFizikselDurum = oldPhysical,
                    yeniFizikselDurum = targetPhysical,
                    returnResult = result
                });

            return (result, false);
        }, ct);
    }

    public Task<IReadOnlyList<LostLoanDto>> GetLostCandidatesAsync(CancellationToken ct) =>
        _db.ExecuteReadAsync(conn => ReadLostCandidatesAsync(conn, _clock.TodayIstanbul, null, false, ct), ct);

    public Task<MarkOverdueLostResultDto> MarkOverdueLostAsync(string? triggerAccountId, CancellationToken ct) =>
        MarkLostAsync(triggerAccountId, null, ct);

    public Task<MarkOverdueLostResultDto> MarkSelectedLostAsync(string triggerAccountId, MarkLostRequest request, CancellationToken ct)
    {
        if (request.LoanIds is not { Count: > 0 } || request.LoanIds.Any(id => id <= 0))
            throw ApiException.ValidationField("loanIds", "En az bir geçerli ödünç kaydı seçin.");

        return MarkLostAsync(triggerAccountId, request.LoanIds, ct);
    }

    private Task<MarkOverdueLostResultDto> MarkLostAsync(string? triggerAccountId, IReadOnlyList<long>? loanIds, CancellationToken ct)
    {
        var today = _clock.TodayIstanbul;
        var nowUnix = _clock.UtcNowUnix;

        return _db.ExecuteWriteAsync(async (conn, _) =>
        {
            if (triggerAccountId is not null)
                await RequireActiveStaffIdAsync(conn, triggerAccountId, ct);

            var candidates = await ReadLostCandidatesAsync(conn, today, loanIds, loanIds is null, ct);
            var markedBarcodes = new List<string>();
            var autoBannedMembers = new HashSet<long>();
            var operation = loanIds is null ? "OtomatikKayip" : "ElleKayip";

            foreach (var loan in candidates)
            {
                if (loanIds is null && loan.GecikmeGun < loan.KayipEsikGun)
                    continue;

                await using (var upd = conn.CreateSql("UPDATE Nusha SET Fiziksel_Durum = 'kayip' WHERE Nusha_Id = @nid;").Param("@nid", loan.NushaId))
                    await upd.ExecuteNonQueryAsync(ct);

                markedBarcodes.Add(loan.Barkod);
                await DatabaseBootstrapper.WriteAuditAsync(conn, triggerAccountId, "Nusha", loan.NushaId.ToString(), operation, nowUnix,
                    new { oduncId = loan.OduncId, barkod = loan.Barkod, uyeId = loan.UyeId, kayipEsikGun = loan.KayipEsikGun });

                if (loan.KayiptaYasakla && loan.UyeDurumu != MemberStatuses.Yasakli && autoBannedMembers.Add(loan.UyeId))
                {
                    await using var ban = conn.CreateSql("UPDATE Uye SET Durum = 'yasakli' WHERE Uye_Id = @uid;").Param("@uid", loan.UyeId);
                    await ban.ExecuteNonQueryAsync(ct);
                    await DatabaseBootstrapper.WriteAuditAsync(conn, triggerAccountId, "Uye", loan.UyeId.ToString(), "OtomatikYasakla", nowUnix,
                        new { neden = "KayipKitap", oduncId = loan.OduncId, barkod = loan.Barkod });
                }
            }

            return new MarkOverdueLostResultDto(markedBarcodes.Count, markedBarcodes, autoBannedMembers.ToList())
            {
                Loans = loanIds is null ? candidates.Where(loan => loan.GecikmeGun >= loan.KayipEsikGun).ToArray() : candidates
            };
        }, ct);
    }

    private static async Task<IReadOnlyList<LostLoanDto>> ReadLostCandidatesAsync(
        SqliteConnection conn, DateOnly today, IReadOnlyList<long>? loanIds, bool automatic, CancellationToken ct)
    {
        var candidates = new List<LostLoanDto>();
        await using var cmd = conn.CreateSql("""
            SELECT O.Odunc_Id, N.Nusha_Id, N.Barkod, B.Baslik, U.Uye_Id, U.Kart_No, U.Ad_Soyad,
                   U.Durum, O.Son_Teslim,
                   COALESCE(K.Kayip_Esik_Gun, Original.Kayip_Esik_Gun), COALESCE(K.Kayipta_Otomatik_Yasakla, Original.Kayipta_Otomatik_Yasakla)
            FROM Odunc O
            JOIN Nusha N ON N.Nusha_Id = O.Nusha_Id
            JOIN Kitap B ON B.Kitap_Id = N.Kitap_Id
            JOIN Uye U ON U.Uye_Id = O.Uye_Id
            LEFT JOIN Kural K ON K.Uye_Turu_Id = U.Uye_Turu_Id
            JOIN Kural Original ON Original.Kural_Id = O.Kural_Id
            WHERE O.Iade_Zamani IS NULL AND N.Fiziksel_Durum <> 'kayip' AND O.Son_Teslim < @today
              AND (@auto = 0 OR N.Fiziksel_Durum = 'kullanilabilir' AND K.Kural_Id IS NOT NULL)
              AND (@loans IS NULL OR O.Odunc_Id IN (SELECT value FROM json_each(@loans)))
            ORDER BY O.Son_Teslim, O.Odunc_Id;
            """).Param("@today", today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                .Param("@loans", loanIds is null ? null : JsonSerializer.Serialize(loanIds))
                .Param("@auto", automatic ? 1 : 0);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var due = reader.GetString(8);
            candidates.Add(new LostLoanDto(reader.GetInt64(0), reader.GetInt64(1), reader.GetString(2), reader.GetString(3),
                reader.GetInt64(4), reader.GetString(5), reader.GetString(6), reader.GetString(7), due,
                LibraryClock.CalculateOverdueDays(due, today), reader.GetInt32(9), reader.GetInt64(10) == 1));
        }
        return candidates;
    }

    public static async Task<(bool AutoBanned, int ActiveWarningCount)> EvaluateWarningAutoBanAsync(
        SqliteConnection conn,
        string? actorAccountId,
        long uyeId,
        long uyeTuruId,
        string? warningType,
        string currentMemberStatus,
        long nowUnix,
        CancellationToken ct)
    {
        int maxWarnings = 0;
        bool banOnLost = true;

        await using (var kCmd = conn.CreateSql("SELECT Max_Ihtar, Kayipta_Otomatik_Yasakla FROM Kural WHERE Uye_Turu_Id = @ut;")
                         .Param("@ut", uyeTuruId))
        await using (var r = await kCmd.ExecuteReaderAsync(ct))
        {
            if (await r.ReadAsync(ct))
            {
                maxWarnings = r.GetInt32(0);
                banOnLost = r.GetInt64(1) == 1;
            }
        }

        int activeCount;
        await using (var cCmd = conn.CreateSql("SELECT COUNT(1) FROM Ihtar WHERE Uye_Id = @uid AND Aktif = 1;").Param("@uid", uyeId))
            activeCount = Convert.ToInt32(await cCmd.ExecuteScalarAsync(ct));

        var shouldBanForLost = warningType == WarningTypes.Kayip && banOnLost;
        var shouldBanForCount = maxWarnings > 0 && activeCount >= maxWarnings;

        if ((shouldBanForLost || shouldBanForCount) && currentMemberStatus != MemberStatuses.Yasakli)
        {
            await using var banCmd = conn.CreateSql("UPDATE Uye SET Durum = 'yasakli' WHERE Uye_Id = @uid;").Param("@uid", uyeId);
            await banCmd.ExecuteNonQueryAsync(ct);

            await DatabaseBootstrapper.WriteAuditAsync(conn, actorAccountId, "Uye", uyeId.ToString(), "OtomatikYasakla", nowUnix,
                new
                {
                    neden = shouldBanForLost ? "KayipIhtari" : "MaxIhtarAsildi",
                    aktifIhtarSayisi = activeCount,
                    maxIhtar = maxWarnings
                });
            return (true, activeCount);
        }

        return (false, activeCount);
    }

    public static async Task<long> RequireActiveStaffIdAsync(SqliteConnection conn, string accountId, CancellationToken ct)
    {
        await using var cmd = conn.CreateSql("SELECT Personel_Id, Aktif FROM Personel WHERE Hesap_Id = @hid;").Param("@hid", accountId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct) || r.GetInt64(1) != 1)
            throw ApiException.Forbidden("Aktif personel kaydı bulunamadı.");
        return r.GetInt64(0);
    }

    private static void BindLoanFilters(SqliteCommand cmd, string todayIso, string? card, string? barcode, long? memberId, string? q, long? loanId, string? konu)
    {
        cmd.Param("@today", todayIso);
        if (!string.IsNullOrWhiteSpace(card)) cmd.Param("@card", card);
        if (!string.IsNullOrWhiteSpace(barcode)) cmd.Param("@barcode", barcode);
        if (memberId.HasValue) cmd.Param("@mid", memberId.Value);
        if (!string.IsNullOrWhiteSpace(q)) cmd.Param("@q", q.Trim());
        if (!string.IsNullOrWhiteSpace(konu)) cmd.Param("@konu", konu.Trim());
        if (loanId.HasValue) cmd.Param("@loan", loanId.Value);
    }
}

public sealed class LostBookMonitorService : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly CirculationSettings _settings;
    private readonly ILogger<LostBookMonitorService> _logger;

    public LostBookMonitorService(IServiceProvider services, CirculationSettings settings, ILogger<LostBookMonitorService> logger)
    {
        _services = services;
        _settings = settings;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_settings.AutoMarkLostEnabled)
            return;

        var interval = TimeSpan.FromMinutes(Math.Max(1, _settings.LostScanIntervalMinutes));
        using var timer = new PeriodicTimer(interval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _services.CreateScope();
                var circulation = scope.ServiceProvider.GetRequiredService<CirculationService>();
                var res = await circulation.MarkOverdueLostAsync(null, stoppingToken);
                if (res.MarkedCount > 0)
                    _logger.LogInformation("Otomatik kayıp taraması {Count} nüshayı kayıp işaretledi.", res.MarkedCount);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Otomatik kayıp taraması sırasında hata oluştu.");
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                    break;
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
