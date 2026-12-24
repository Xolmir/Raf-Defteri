// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using RafDefteri.Contracts;
using RafDefteri.Server.Data;
using RafDefteri.Server.Infrastructure;

namespace RafDefteri.Server.Services;

public sealed class DebtWarningAdminService
{
    private readonly SqliteDb _db;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly ILibraryClock _clock;

    public DebtWarningAdminService(SqliteDb db, UserManager<IdentityUser> userManager, ILibraryClock clock)
    {
        _db = db;
        _userManager = userManager;
        _clock = clock;
    }

    // ==================== DEBTS & PAYMENTS ====================

    public async Task<PagedResult<DebtDetailDto>> GetDebtsAsync(long? memberId, string? cardNumber, bool onlyUnpaid, int page, int pageSize, CancellationToken ct, long? debtId = null, string? q = null)
    {
        (page, pageSize) = CatalogService.NormalizePage(page, pageSize);
        return await _db.ExecuteReadAsync(async conn =>
        {
            var where = new List<string> { "1 = 1" };
            if (memberId.HasValue) where.Add("VB.Uye_Id = @mid");
            if (!string.IsNullOrWhiteSpace(cardNumber)) where.Add("instr(tr_norm(U.Kart_No), tr_norm(@card)) > 0");
            if (onlyUnpaid) where.Add("VB.Kalan_Kurus > 0");
            if (debtId.HasValue) where.Add("VB.Borc_Id = @debt");
            if (!string.IsNullOrWhiteSpace(q))
                where.Add("""
                    (instr(tr_norm(U.Kart_No), tr_norm(@q)) > 0 OR instr(tr_norm(U.Ad_Soyad), tr_norm(@q)) > 0
                     OR instr(tr_norm(N.Barkod), tr_norm(@q)) > 0 OR instr(tr_norm(K.Baslik), tr_norm(@q)) > 0
                     OR EXISTS (SELECT 1 FROM Borc_Odeme P WHERE P.Borc_Id = VB.Borc_Id
                                AND instr(tr_norm(P.Belge_No), tr_norm(@q)) > 0))
                    """);
            var source = $"""
                FROM V_Kesin_Borc VB
                JOIN Borc B ON B.Borc_Id = VB.Borc_Id
                JOIN Odunc O ON O.Odunc_Id = VB.Odunc_Id
                JOIN Uye U ON U.Uye_Id = VB.Uye_Id
                JOIN Nusha N ON N.Nusha_Id = O.Nusha_Id
                JOIN Kitap K ON K.Kitap_Id = N.Kitap_Id
                WHERE {string.Join(" AND ", where)}
                """;

            void Bind(SqliteCommand command)
            {
                if (memberId.HasValue) command.Param("@mid", memberId.Value);
                if (!string.IsNullOrWhiteSpace(cardNumber)) command.Param("@card", cardNumber);
                if (debtId.HasValue) command.Param("@debt", debtId.Value);
                if (!string.IsNullOrWhiteSpace(q)) command.Param("@q", q);
            }

            await using var cnt = conn.CreateSql($"SELECT COUNT(1) {source};");
            Bind(cnt);
            var total = Convert.ToInt32(await cnt.ExecuteScalarAsync(ct));

            var raw = new List<(long BorcId, long UyeId, string KartNo, string UyeAd, long OduncId, string Barkod, string Baslik, long Tutar, long Odenen, long Kalan, long Kesinlesme)>();
            await using (var cmd = conn.CreateSql($"""
                SELECT VB.Borc_Id, VB.Uye_Id, U.Kart_No, U.Ad_Soyad, VB.Odunc_Id, N.Barkod, K.Baslik,
                       VB.Tutar_Kurus, VB.Odenen_Kurus, VB.Kalan_Kurus, B.Kesinlesme_Zamani
                {source}
                ORDER BY B.Kesinlesme_Zamani DESC, B.Borc_Id DESC
                LIMIT @limit OFFSET @offset;
                """)
                .Param("@limit", pageSize)
                .Param("@offset", (page - 1) * pageSize))
            {
                Bind(cmd);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    raw.Add((
                        r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3),
                        r.GetInt64(4), r.GetString(5), r.GetString(6),
                        r.GetInt64(7), r.GetInt64(8), r.GetInt64(9), r.GetInt64(10)));
                }
            }

            var items = new List<DebtDetailDto>(raw.Count);
            foreach (var d in raw)
            {
                var payments = await ReadPaymentsForDebtAsync(conn, d.BorcId, ct);
                items.Add(new DebtDetailDto(d.BorcId, d.UyeId, d.KartNo, d.UyeAd, d.OduncId, d.Barkod, d.Baslik,
                    d.Tutar, d.Odenen, d.Kalan, d.Kesinlesme, payments));
            }

            return CatalogService.BuildPage(items, page, pageSize, total);
        }, ct);
    }

    public async Task<DebtDetailDto> GetDebtAsync(long debtId, CancellationToken ct) =>
        (await GetDebtsAsync(null, null, false, 1, 1, ct, debtId)).Items.SingleOrDefault()
        ?? throw ApiException.NotFound($"Borç kaydı bulunamadı (#{debtId}).");

    public async Task<(DebtPaymentResultDto Result, bool IsReplay)> CreatePaymentAsync(
        string staffAccountId, long debtId, CreateDebtPaymentRequest request, CancellationToken ct)
    {
        var belgeNo = request.BelgeNo?.Trim() ?? string.Empty;
        var errors = new Dictionary<string, string[]>();
        if (belgeNo.Length is < 1 or > 80) errors["belgeNo"] = ["Belge numarası 1..80 karakter arasında olmalıdır."];
        if (request.TutarKurus <= 0) errors["tutarKurus"] = ["Ödeme tutarı 0'dan büyük olmalıdır."];
        if (errors.Count > 0) throw ApiException.Validation("Ödeme isteği geçersiz.", errors);

        var nowUnix = _clock.UtcNowUnix;

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            var staffId = await CirculationService.RequireActiveStaffIdAsync(conn, staffAccountId, ct);

            // Idempotency via unique Belge_No
            await using (var dup = conn.CreateSql("""
                SELECT Borc_Odeme_Id, Borc_Id, Belge_No, Tutar_Kurus, Kayit_Zamani
                FROM Borc_Odeme WHERE Belge_No = @b;
                """).Param("@b", belgeNo))
            await using (var r = await dup.ExecuteReaderAsync(ct))
            {
                if (await r.ReadAsync(ct))
                {
                    var existingId = r.GetInt64(0);
                    var existingDebtId = r.GetInt64(1);
                    var existingAmount = r.GetInt64(3);
                    var existingTime = r.GetInt64(4);
                    await r.CloseAsync();

                    if (existingDebtId == debtId && existingAmount == request.TutarKurus)
                    {
                        await using var remCmd = conn.CreateSql("SELECT Kalan_Kurus FROM V_Kesin_Borc WHERE Borc_Id = @id;").Param("@id", debtId);
                        var rem = Convert.ToInt64(await remCmd.ExecuteScalarAsync(ct));
                        return (new DebtPaymentResultDto(existingId, debtId, belgeNo, existingAmount, rem, existingTime), true);
                    }

                    throw ApiException.Conflict(ErrorCodes.DuplicateValue, "Yinelenen belge numarası",
                        "Bu belge numarası farklı bir borç veya tutar için daha önce kullanılmış.");
                }
            }

            long remaining;
            await using (var chk = conn.CreateSql("SELECT Kalan_Kurus FROM V_Kesin_Borc WHERE Borc_Id = @id;").Param("@id", debtId))
            {
                var v = await chk.ExecuteScalarAsync(ct);
                if (v is null || v == DBNull.Value)
                    throw ApiException.NotFound($"Borç kaydı bulunamadı (#{debtId}).");
                remaining = Convert.ToInt64(v);
            }

            if (request.TutarKurus > remaining)
                throw ApiException.Conflict(ErrorCodes.PaymentExceedsDebt, "Ödeme kalan borcu aşıyor",
                    $"Kalan borç {remaining} kuruş; {request.TutarKurus} kuruş ödenemez.");

            await using var ins = conn.CreateSql("""
                INSERT INTO Borc_Odeme (Borc_Id, Personel_Id, Belge_No, Tutar_Kurus, Kayit_Zamani)
                VALUES (@bid, @pid, @bno, @t, @z);
                """)
                .Param("@bid", debtId)
                .Param("@pid", staffId)
                .Param("@bno", belgeNo)
                .Param("@t", request.TutarKurus)
                .Param("@z", nowUnix);
            await ins.ExecuteNonQueryAsync(ct);
            var paymentId = await conn.LastInsertRowIdAsync();

            var newRemaining = remaining - request.TutarKurus;
            await DatabaseBootstrapper.WriteAuditAsync(conn, staffAccountId, "Borc_Odeme", paymentId.ToString(), "Olustur", nowUnix,
                new { borcId = debtId, belgeNo, tutarKurus = request.TutarKurus, kalanKurus = newRemaining });

            return (new DebtPaymentResultDto(paymentId, debtId, belgeNo, request.TutarKurus, newRemaining, nowUnix), false);
        }, ct);
    }

    // ==================== WARNINGS (IHTAR) ====================

    public async Task<PagedResult<WarningDto>> GetWarningsAsync(long? memberId, string? tur, bool onlyActive, int page, int pageSize, CancellationToken ct, string? q = null, string? sort = null)
    {
        (page, pageSize) = CatalogService.NormalizePage(page, pageSize);
        return await _db.ExecuteReadAsync(async conn =>
        {
            var where = new List<string> { "1 = 1" };
            if (memberId.HasValue) where.Add("I.Uye_Id = @mid");
            if (!string.IsNullOrWhiteSpace(tur)) where.Add("I.Tur = @tur");
            if (onlyActive) where.Add("I.Aktif = 1");
            if (!string.IsNullOrWhiteSpace(q))
                where.Add("""
                    (instr(tr_norm(U.Ad_Soyad), tr_norm(@q)) > 0
                    OR instr(tr_norm(U.Kart_No), tr_norm(@q)) > 0
                    OR instr(tr_norm(I.Aciklama), tr_norm(@q)) > 0
                    OR instr(tr_norm(P.Ad_Soyad), tr_norm(@q)) > 0)
                    """);
            var order = sort switch
            {
                "oldest" => "I.Zaman ASC, I.Ihtar_Id ASC",
                "member" => "U.Ad_Soyad COLLATE TR_CI, I.Zaman DESC, I.Ihtar_Id DESC",
                "active" => "I.Aktif DESC, I.Zaman DESC, I.Ihtar_Id DESC",
                _ => "I.Zaman DESC, I.Ihtar_Id DESC"
            };
            var source = $"""
                FROM Ihtar I
                JOIN Uye U ON U.Uye_Id = I.Uye_Id
                JOIN Personel P ON P.Personel_Id = I.Personel_Id
                WHERE {string.Join(" AND ", where)}
                """;

            await using var cnt = conn.CreateSql($"SELECT COUNT(1) {source};");
            if (!string.IsNullOrWhiteSpace(q)) cnt.Param("@q", q.Trim());
            if (memberId.HasValue) cnt.Param("@mid", memberId.Value);
            if (!string.IsNullOrWhiteSpace(tur)) cnt.Param("@tur", tur);
            var total = Convert.ToInt32(await cnt.ExecuteScalarAsync(ct));

            var items = new List<WarningDto>();
            await using var cmd = conn.CreateSql($"""
                SELECT I.Ihtar_Id, I.Uye_Id, U.Kart_No, U.Ad_Soyad, I.Odunc_Id, I.Personel_Id, P.Ad_Soyad,
                       I.Tur, I.Aciklama, I.Zaman, I.Aktif
                {source}
                ORDER BY {order}
                LIMIT @limit OFFSET @offset;
                """)
                .Param("@limit", pageSize)
                .Param("@offset", (page - 1) * pageSize);
            if (memberId.HasValue) cmd.Param("@mid", memberId.Value);
            if (!string.IsNullOrWhiteSpace(tur)) cmd.Param("@tur", tur);
            if (!string.IsNullOrWhiteSpace(q)) cmd.Param("@q", q.Trim());

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                items.Add(ReadWarning(r));
            }
            return CatalogService.BuildPage(items, page, pageSize, total);
        }, ct);
    }

    public Task<WarningDto> GetWarningAsync(long warningId, CancellationToken ct) =>
        _db.ExecuteReadAsync(conn => ReadWarningByIdAsync(conn, warningId, ct), ct);

    public async Task<WarningCreatedDto> CreateWarningAsync(string staffAccountId, CreateWarningRequest request, CancellationToken ct)
    {
        var tur = request.Tur?.Trim() ?? string.Empty;
        var aciklama = request.Aciklama?.Trim() ?? string.Empty;

        var errors = new Dictionary<string, string[]>();
        if (!WarningTypes.IsValid(tur)) errors["tur"] = ["İhtar türü hasar, gecikme, kayip veya diger olmalıdır."];
        if (aciklama.Length is < 1 or > 500) errors["aciklama"] = ["Açıklama 1..500 karakter arasında olmalıdır."];
        if (errors.Count > 0) throw ApiException.Validation("İhtar isteği geçersiz.", errors);

        var nowUnix = _clock.UtcNowUnix;

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            var staffId = await CirculationService.RequireActiveStaffIdAsync(conn, staffAccountId, ct);

            long uyeTuruId;
            string uyeDurum;
            await using (var mCmd = conn.CreateSql("SELECT Uye_Turu_Id, Durum FROM Uye WHERE Uye_Id = @id;").Param("@id", request.UyeId))
            await using (var r = await mCmd.ExecuteReaderAsync(ct))
            {
                if (!await r.ReadAsync(ct))
                    throw ApiException.NotFound($"Üye bulunamadı (#{request.UyeId}).");
                uyeTuruId = r.GetInt64(0);
                uyeDurum = r.GetString(1);
            }

            if (request.OduncId is long loanId)
            {
                await using var match = conn.CreateSql("SELECT 1 FROM Odunc WHERE Odunc_Id = @loan AND Uye_Id = @member;")
                    .Param("@loan", loanId).Param("@member", request.UyeId);
                if (await match.ExecuteScalarAsync(ct) is null)
                    throw ApiException.Validation("Seçilen ödünç bu üyeye ait değil.",
                        new Dictionary<string, string[]> { ["oduncId"] = ["Üyenin ödünçlerinden birini seçin."] });
            }

            await using var ins = conn.CreateSql("""
                INSERT INTO Ihtar (Uye_Id, Odunc_Id, Personel_Id, Tur, Aciklama, Zaman, Aktif)
                VALUES (@uid, @oid, @pid, @tur, @acik, @z, 1);
                """)
                .Param("@uid", request.UyeId)
                .Param("@oid", request.OduncId)
                .Param("@pid", staffId)
                .Param("@tur", tur)
                .Param("@acik", aciklama)
                .Param("@z", nowUnix);
            await ins.ExecuteNonQueryAsync(ct);
            var warningId = await conn.LastInsertRowIdAsync();

            var (autoBanned, activeCount) = await CirculationService.EvaluateWarningAutoBanAsync(
                conn, staffAccountId, request.UyeId, uyeTuruId, tur, uyeDurum, nowUnix, ct);

            var finalStatus = autoBanned ? MemberStatuses.Yasakli : uyeDurum;
            if (request.UyeyiYasakla && finalStatus != MemberStatuses.Yasakli)
            {
                await using var ban = conn.CreateSql("UPDATE Uye SET Durum = 'yasakli' WHERE Uye_Id = @uid;").Param("@uid", request.UyeId);
                await ban.ExecuteNonQueryAsync(ct);
                finalStatus = MemberStatuses.Yasakli;
                await DatabaseBootstrapper.WriteAuditAsync(conn, staffAccountId, "Uye", request.UyeId.ToString(), "Yasakla", nowUnix,
                    new { ihtarId = warningId, neden = "GorevliKarari" });
            }

            await DatabaseBootstrapper.WriteAuditAsync(conn, staffAccountId, "Ihtar", warningId.ToString(), "Olustur", nowUnix,
                new { uyeId = request.UyeId, oduncId = request.OduncId, tur, aciklama, otomatikYasaklandi = autoBanned });

            var dto = await ReadWarningByIdAsync(conn, warningId, ct);
            return new WarningCreatedDto(dto, finalStatus, activeCount, autoBanned)
            {
                YeniYasakUygulandi = uyeDurum != MemberStatuses.Yasakli && finalStatus == MemberStatuses.Yasakli
            };
        }, ct);
    }

    public async Task<WarningDto> DeactivateWarningAsync(string staffAccountId, long warningId, DeactivateWarningRequest? request, CancellationToken ct)
    {
        var nowUnix = _clock.UtcNowUnix;
        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await CirculationService.RequireActiveStaffIdAsync(conn, staffAccountId, ct);
            await using var upd = conn.CreateSql("UPDATE Ihtar SET Aktif = 0 WHERE Ihtar_Id = @id;").Param("@id", warningId);
            if (await upd.ExecuteNonQueryAsync(ct) == 0)
                throw ApiException.NotFound($"İhtar bulunamadı (#{warningId}).");

            await DatabaseBootstrapper.WriteAuditAsync(conn, staffAccountId, "Ihtar", warningId.ToString(), "PasifEt", nowUnix,
                new { aciklama = request?.Aciklama?.Trim() });

            return await ReadWarningByIdAsync(conn, warningId, ct);
        }, ct);
    }

    // ==================== STAFF MANAGEMENT ====================

    public async Task<IReadOnlyList<StaffDto>> GetStaffAsync(bool? aktif, CancellationToken ct)
    {
        var rows = await _db.ExecuteReadAsync(async conn =>
        {
            var filter = aktif.HasValue ? "WHERE P.Aktif = @a" : string.Empty;
            var list = new List<(long Id, string HesapId, string AdSoyad, string UserName, string? Email, bool Aktif)>();
            await using var cmd = conn.CreateSql($"""
                SELECT P.Personel_Id, P.Hesap_Id, P.Ad_Soyad, AU.UserName, AU.Email, P.Aktif
                FROM Personel P
                JOIN AspNetUsers AU ON AU.Id = P.Hesap_Id
                {filter}
                ORDER BY P.Ad_Soyad COLLATE TR_CI ASC;
                """);
            if (aktif.HasValue) cmd.Param("@a", aktif.Value ? 1 : 0);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add((r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3),
                    r.IsDBNull(4) ? null : r.GetString(4), r.GetInt64(5) == 1));
            }
            return list;
        }, ct);

        var result = new List<StaffDto>(rows.Count);
        foreach (var row in rows)
        {
            var user = await _userManager.FindByIdAsync(row.HesapId);
            var roles = user is not null ? await _userManager.GetRolesAsync(user) : [];
            var rol = roles.Contains(Roles.Yonetici) ? Roles.Yonetici : Roles.Gorevli;
            result.Add(new StaffDto(row.Id, row.HesapId, row.AdSoyad, row.UserName, row.Email, rol, row.Aktif));
        }
        return result;
    }

    public async Task<StaffDto> CreateStaffAsync(string adminAccountId, CreateStaffRequest request, CancellationToken ct)
    {
        var adSoyad = request.AdSoyad?.Trim() ?? string.Empty;
        var userName = request.UserName?.Trim() ?? string.Empty;
        var email = request.Email?.Trim() ?? string.Empty;
        var rol = request.Rol?.Trim() ?? string.Empty;

        var errors = new Dictionary<string, string[]>();
        if (adSoyad.Length is < 1 or > 120) errors["adSoyad"] = ["Ad soyad 1..120 karakter olmalıdır."];
        if (string.IsNullOrEmpty(userName)) errors["userName"] = ["Kullanıcı adı zorunludur."];
        if (string.IsNullOrEmpty(email)) errors["email"] = ["E-posta zorunludur."];
        if (string.IsNullOrWhiteSpace(request.Password)) errors["password"] = ["Parola zorunludur."];
        if (rol is not (Roles.Gorevli or Roles.Yonetici)) errors["rol"] = ["Rol 'Gorevli' veya 'Yonetici' olmalıdır."];
        if (errors.Count > 0) throw ApiException.Validation("Personel alanları geçersiz.", errors);

        if (await _userManager.FindByNameAsync(userName) is not null)
            throw ApiException.Conflict(ErrorCodes.DuplicateValue, "Yinelenen kullanıcı adı", "Bu kullanıcı adı zaten kullanılıyor.");

        var user = new IdentityUser { UserName = userName, Email = email, EmailConfirmed = true };
        var createRes = await _userManager.CreateAsync(user, request.Password);
        if (!createRes.Succeeded)
            throw ApiException.Validation("Personel hesabı oluşturulamadı.",
                new Dictionary<string, string[]> { ["account"] = createRes.Errors.Select(e => e.Description).ToArray() });

        await _userManager.AddToRoleAsync(user, rol);

        try
        {
            var staffId = await _db.ExecuteWriteAsync(async (conn, _) =>
            {
                await using var ins = conn.CreateSql("INSERT INTO Personel (Hesap_Id, Ad_Soyad, Aktif) VALUES (@h, @ad, 1);")
                    .Param("@h", user.Id)
                    .Param("@ad", adSoyad);
                await ins.ExecuteNonQueryAsync(ct);
                var pid = await conn.LastInsertRowIdAsync();

                await DatabaseBootstrapper.WriteAuditAsync(conn, adminAccountId, "Personel", pid.ToString(), "Olustur", _clock.UtcNowUnix,
                    new { adSoyad, userName, email, rol });
                return pid;
            }, ct);

            return new StaffDto(staffId, user.Id, adSoyad, userName, email, rol, true);
        }
        catch
        {
            await _userManager.DeleteAsync(user);
            throw;
        }
    }

    public async Task<StaffDto> UpdateStaffAsync(string adminAccountId, long staffId, UpdateStaffRequest request, CancellationToken ct)
    {
        var adSoyad = request.AdSoyad?.Trim() ?? string.Empty;
        var rol = request.Rol?.Trim() ?? string.Empty;

        var errors = new Dictionary<string, string[]>();
        if (adSoyad.Length is < 1 or > 120) errors["adSoyad"] = ["Ad soyad 1..120 karakter olmalıdır."];
        if (rol is not (Roles.Gorevli or Roles.Yonetici)) errors["rol"] = ["Rol 'Gorevli' veya 'Yonetici' olmalıdır."];
        if (errors.Count > 0) throw ApiException.Validation("Personel alanları geçersiz.", errors);

        var (hesapId, wasActive) = await _db.ExecuteReadAsync(async conn =>
        {
            await using var cmd = conn.CreateSql("SELECT Hesap_Id, Aktif FROM Personel WHERE Personel_Id = @id;").Param("@id", staffId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw ApiException.NotFound($"Personel bulunamadı (#{staffId}).");
            return (r.GetString(0), r.GetInt64(1) == 1);
        }, ct);

        var user = await _userManager.FindByIdAsync(hesapId) ?? throw ApiException.NotFound("Personel hesabı bulunamadı.");
        var currentRoles = await _userManager.GetRolesAsync(user);
        var wasAdmin = currentRoles.Contains(Roles.Yonetici);
        var willRemainActiveAdmin = request.Aktif && rol == Roles.Yonetici;

        // Guard: Never deactivate or demote the last active Yonetici!
        if (wasAdmin && wasActive && !willRemainActiveAdmin)
        {
            var otherActiveAdmins = await CountOtherActiveAdminsAsync(hesapId, ct);
            if (otherActiveAdmins == 0)
                throw ApiException.Conflict(ErrorCodes.LastAdminRequired,
                    "Son yönetici korunuyor",
                    "Sistemde en az bir aktif yönetici kalmalıdır.");
        }

        var roleChanged = (wasAdmin && rol != Roles.Yonetici) || (!wasAdmin && rol == Roles.Yonetici);
        if (roleChanged)
        {
            if (currentRoles.Count > 0)
                await _userManager.RemoveFromRolesAsync(user, currentRoles);
            await _userManager.AddToRoleAsync(user, rol);
        }

        await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using var upd = conn.CreateSql("UPDATE Personel SET Ad_Soyad = @ad, Aktif = @a WHERE Personel_Id = @id;")
                .Param("@ad", adSoyad)
                .Param("@a", request.Aktif ? 1 : 0)
                .Param("@id", staffId);
            await upd.ExecuteNonQueryAsync(ct);

            await DatabaseBootstrapper.WriteAuditAsync(conn, adminAccountId, "Personel", staffId.ToString(), "Guncelle", _clock.UtcNowUnix,
                new { adSoyad, aktif = request.Aktif, rol });
        }, ct);

        // Immediately invalidate old tokens whenever role changes or staff is deactivated.
        if (roleChanged || (wasActive && !request.Aktif))
            await _userManager.UpdateSecurityStampAsync(user);

        return new StaffDto(staffId, hesapId, adSoyad, user.UserName ?? string.Empty, user.Email, rol, request.Aktif);
    }

    public async Task ResetStaffPasswordAsync(string adminAccountId, long staffId, ResetPasswordRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword))
            throw ApiException.ValidationField("newPassword", "Yeni parola boş olamaz.");

        var hesapId = await _db.ExecuteReadAsync(async conn =>
        {
            await using var cmd = conn.CreateSql("SELECT Hesap_Id FROM Personel WHERE Personel_Id = @id;").Param("@id", staffId);
            var v = await cmd.ExecuteScalarAsync(ct) as string;
            return v ?? throw ApiException.NotFound($"Personel bulunamadı (#{staffId}).");
        }, ct);

        var user = await _userManager.FindByIdAsync(hesapId) ?? throw ApiException.NotFound("Personel hesabı bulunamadı.");
        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var res = await _userManager.ResetPasswordAsync(user, token, request.NewPassword);
        if (!res.Succeeded)
            throw ApiException.Validation("Parola sıfırlanamadı.",
                new Dictionary<string, string[]> { ["newPassword"] = res.Errors.Select(e => e.Description).ToArray() });

        await _userManager.UpdateSecurityStampAsync(user);

        await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await DatabaseBootstrapper.WriteAuditAsync(conn, adminAccountId, "Personel", staffId.ToString(), "ParolaSifirla", _clock.UtcNowUnix,
                new { hesapId });
        }, ct);
    }

    // ==================== AUDIT LOGS, DASHBOARD, BACKUP ====================

    public async Task<PagedResult<AuditLogDto>> GetAuditLogsAsync(
        string? varlik, string? varlikId, string? islem, long? fromUnix, long? toUnix, int page, int pageSize, CancellationToken ct, string? search = null)
    {
        (page, pageSize) = CatalogService.NormalizePage(page, pageSize);
        return await _db.ExecuteReadAsync(async conn =>
        {
            var where = new List<string> { "1 = 1" };
            if (!string.IsNullOrWhiteSpace(varlik)) where.Add("IK.Varlik = @v");
            if (!string.IsNullOrWhiteSpace(varlikId)) where.Add("IK.Varlik_Id = @vid");
            if (!string.IsNullOrWhiteSpace(islem)) where.Add("IK.Islem = @i");
            if (fromUnix.HasValue) where.Add("IK.Zaman >= @from");
            if (toUnix.HasValue) where.Add("IK.Zaman <= @to");
            if (!string.IsNullOrWhiteSpace(search))
                where.Add("""
                    (instr(tr_norm(IK.Varlik_Id), tr_norm(@search)) > 0
                     OR instr(tr_norm(COALESCE(AU.UserName, '')), tr_norm(@search)) > 0
                     OR instr(tr_norm(COALESCE(P.Ad_Soyad, '')), tr_norm(@search)) > 0
                     OR instr(tr_norm(COALESCE(N.Barkod, json_extract(IK.Ayrinti, '$.barkod'), json_extract(IK.Ayrinti, '$.returnResult.Barkod'), '')), tr_norm(@search)) > 0
                     OR instr(tr_norm(COALESCE(json_extract(IK.Ayrinti, '$.kartNo'), '')), tr_norm(@search)) > 0
                     OR instr(tr_norm(COALESCE(U.Kart_No, '')), tr_norm(@search)) > 0
                     OR instr(tr_norm(COALESCE(U.Ad_Soyad, '')), tr_norm(@search)) > 0)
                    """);
            var whereSql = string.Join(" AND ", where);
            const string sources = """
                FROM Islem_Kaydi IK
                LEFT JOIN AspNetUsers AU ON AU.Id = IK.Hesap_Id
                LEFT JOIN Personel P ON P.Hesap_Id = IK.Hesap_Id
                LEFT JOIN Odunc O ON IK.Varlik = 'Odunc' AND O.Odunc_Id = CAST(IK.Varlik_Id AS INTEGER)
                LEFT JOIN Nusha N ON N.Nusha_Id = O.Nusha_Id
                LEFT JOIN Uye U ON U.Uye_Id = COALESCE(O.Uye_Id,
                    CASE WHEN IK.Varlik = 'Uye' THEN CAST(IK.Varlik_Id AS INTEGER) END,
                    json_extract(IK.Ayrinti, '$.uyeId'), json_extract(IK.Ayrinti, '$.returnResult.UyeId'))
                """;


            await using var cnt = conn.CreateSql($"SELECT COUNT(1) {sources} WHERE {whereSql};");
            BindAuditFilters(cnt, varlik, varlikId, islem, fromUnix, toUnix, search);
            var total = Convert.ToInt32(await cnt.ExecuteScalarAsync(ct));

            var items = new List<AuditLogDto>();
            await using var cmd = conn.CreateSql($"""
                SELECT IK.Islem_Kaydi_Id, IK.Hesap_Id, AU.UserName, IK.Varlik, IK.Varlik_Id, IK.Islem, IK.Zaman, IK.Ayrinti
                {sources}
                WHERE {whereSql}
                ORDER BY IK.Zaman DESC, IK.Islem_Kaydi_Id DESC
                LIMIT @limit OFFSET @offset;
                """)
                .Param("@limit", pageSize)
                .Param("@offset", (page - 1) * pageSize);
            BindAuditFilters(cmd, varlik, varlikId, islem, fromUnix, toUnix, search);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                items.Add(new AuditLogDto(
                    r.GetInt64(0),
                    r.IsDBNull(1) ? null : r.GetString(1),
                    r.IsDBNull(2) ? null : r.GetString(2),
                    r.GetString(3),
                    r.GetString(4),
                    r.GetString(5),
                    r.GetInt64(6),
                    r.GetString(7)));
            }
            return CatalogService.BuildPage(items, page, pageSize, total);
        }, ct);
    }

    public async Task<DashboardSummaryDto> GetDashboardSummaryAsync(CancellationToken ct)
    {
        var todayIso = _clock.TodayIstanbulIso;
        return await _db.ExecuteReadAsync(async conn =>
        {
            await using var cmd = conn.CreateSql("""
                SELECT
                    (SELECT COUNT(1) FROM Kitap),
                    (SELECT COUNT(1) FROM Kitap WHERE Aktif = 1),
                    (SELECT COUNT(1) FROM Nusha),
                    (SELECT COUNT(1) FROM V_Nusha_Durumu WHERE Durum = 'rafta'),
                    (SELECT COUNT(1) FROM Odunc WHERE Iade_Zamani IS NULL),
                    (SELECT COUNT(1) FROM Odunc WHERE Iade_Zamani IS NULL AND Son_Teslim < @today),
                    (SELECT COUNT(1) FROM Nusha WHERE Fiziksel_Durum = 'kayip'),
                    (SELECT COUNT(1) FROM Uye WHERE Durum = 'aktif'),
                    (SELECT COUNT(1) FROM Uye WHERE Durum = 'yasakli'),
                    (SELECT COALESCE(SUM(Kalan_Kurus), 0) FROM V_Kesin_Borc),
                    (SELECT COUNT(1) FROM Ihtar WHERE Aktif = 1);
                """).Param("@today", todayIso);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            return new DashboardSummaryDto(
                r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3),
                r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7),
                r.GetInt32(8), r.GetInt64(9), r.GetInt32(10));
        }, ct);
    }

    public async Task<BackupResultDto> CreateBackupAsync(string adminAccountId, CancellationToken ct)
    {
        var nowUnix = _clock.UtcNowUnix;
        var (fileName, sizeBytes, createdAt) = await _db.CreateOnlineBackupAsync(nowUnix, ct);
        await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await DatabaseBootstrapper.WriteAuditAsync(conn, adminAccountId, "Sistem", fileName, "Yedekle", nowUnix,
                new { fileName, sizeBytes });
        }, ct);
        return new BackupResultDto(fileName, sizeBytes, createdAt);
    }

    public IReadOnlyList<BackupResultDto> ListBackups() =>
        _db.ListBackups().Select(b => new BackupResultDto(b.FileName, b.SizeBytes, b.CreatedAtUnix)).ToList();

    public string GetBackupFilePath(string fileName) => _db.ResolveBackupFilePath(fileName);

    public async Task<BackupRestoreResultDto> RestoreBackupAsync(string adminAccountId, string fileName, CancellationToken ct)
    {
        var nowUnix = _clock.UtcNowUnix;
        var (restored, safety, restoredAt) = await _db.RestoreFromBackupAsync(fileName, nowUnix, ct);
        await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await DatabaseBootstrapper.WriteAuditAsync(conn, adminAccountId, "Sistem", restored, "YedekGeriYukle", nowUnix,
                new { fileName = restored, guvenlikYedegi = safety });
        }, ct);
        return new BackupRestoreResultDto(restored, safety, restoredAt);
    }

    // ==================== HELPERS ====================

    private async Task<int> CountOtherActiveAdminsAsync(string excludeAccountId, CancellationToken ct)
    {
        var admins = await _userManager.GetUsersInRoleAsync(Roles.Yonetici);
        var otherIds = admins.Where(a => a.Id != excludeAccountId).Select(a => a.Id).ToList();
        if (otherIds.Count == 0)
            return 0;

        return await _db.ExecuteReadAsync(async conn =>
        {
            var count = 0;
            foreach (var id in otherIds)
            {
                await using var cmd = conn.CreateSql("SELECT Aktif FROM Personel WHERE Hesap_Id = @id;").Param("@id", id);
                var val = await cmd.ExecuteScalarAsync(ct);
                if (val is not null && Convert.ToInt64(val) == 1)
                    count++;
            }
            return count;
        }, ct);
    }

    public static async Task<IReadOnlyList<DebtDetailDto>> ReadDebtsForMemberAsync(SqliteConnection conn, long uyeId, bool onlyUnpaid, CancellationToken ct)
    {
        var unpaidSql = onlyUnpaid ? "AND VB.Kalan_Kurus > 0" : string.Empty;
        var raw = new List<(long BorcId, long UyeId, string KartNo, string UyeAd, long OduncId, string Barkod, string Baslik, long Tutar, long Odenen, long Kalan, long Kesinlesme)>();
        await using (var cmd = conn.CreateSql($"""
            SELECT VB.Borc_Id, VB.Uye_Id, U.Kart_No, U.Ad_Soyad, VB.Odunc_Id, N.Barkod, K.Baslik,
                   VB.Tutar_Kurus, VB.Odenen_Kurus, VB.Kalan_Kurus, B.Kesinlesme_Zamani
            FROM V_Kesin_Borc VB
            JOIN Borc B ON B.Borc_Id = VB.Borc_Id
            JOIN Odunc O ON O.Odunc_Id = VB.Odunc_Id
            JOIN Uye U ON U.Uye_Id = VB.Uye_Id
            JOIN Nusha N ON N.Nusha_Id = O.Nusha_Id
            JOIN Kitap K ON K.Kitap_Id = N.Kitap_Id
            WHERE VB.Uye_Id = @uid {unpaidSql}
            ORDER BY B.Kesinlesme_Zamani DESC;
            """).Param("@uid", uyeId))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                raw.Add((
                    r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3),
                    r.GetInt64(4), r.GetString(5), r.GetString(6),
                    r.GetInt64(7), r.GetInt64(8), r.GetInt64(9), r.GetInt64(10)));
            }
        }

        var result = new List<DebtDetailDto>(raw.Count);
        foreach (var d in raw)
        {
            var payments = await ReadPaymentsForDebtAsync(conn, d.BorcId, ct);
            result.Add(new DebtDetailDto(d.BorcId, d.UyeId, d.KartNo, d.UyeAd, d.OduncId, d.Barkod, d.Baslik,
                d.Tutar, d.Odenen, d.Kalan, d.Kesinlesme, payments));
        }
        return result;
    }

    private static async Task<IReadOnlyList<DebtPaymentItemDto>> ReadPaymentsForDebtAsync(SqliteConnection conn, long borcId, CancellationToken ct)
    {
        var list = new List<DebtPaymentItemDto>();
        await using var cmd = conn.CreateSql("""
            SELECT P.Borc_Odeme_Id, P.Personel_Id, PE.Ad_Soyad, P.Belge_No, P.Tutar_Kurus, P.Kayit_Zamani
            FROM Borc_Odeme P
            JOIN Personel PE ON PE.Personel_Id = P.Personel_Id
            WHERE P.Borc_Id = @bid
            ORDER BY P.Kayit_Zamani ASC;
            """).Param("@bid", borcId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            list.Add(new DebtPaymentItemDto(r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3), r.GetInt64(4), r.GetInt64(5)));
        return list;
    }

    private static async Task<WarningDto> ReadWarningByIdAsync(SqliteConnection conn, long warningId, CancellationToken ct)
    {
        await using var cmd = conn.CreateSql("""
            SELECT I.Ihtar_Id, I.Uye_Id, U.Kart_No, U.Ad_Soyad, I.Odunc_Id, I.Personel_Id, P.Ad_Soyad,
                   I.Tur, I.Aciklama, I.Zaman, I.Aktif
            FROM Ihtar I
            JOIN Uye U ON U.Uye_Id = I.Uye_Id
            JOIN Personel P ON P.Personel_Id = I.Personel_Id
            WHERE I.Ihtar_Id = @id;
            """).Param("@id", warningId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw ApiException.NotFound($"İhtar bulunamadı (#{warningId}).");
        return ReadWarning(r);
    }

    private static WarningDto ReadWarning(SqliteDataReader r) =>
        new(
            r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3),
            r.IsDBNull(4) ? null : r.GetInt64(4),
            r.GetInt64(5), r.GetString(6),
            r.GetString(7), r.GetString(8), r.GetInt64(9), r.GetInt64(10) == 1);

    private static void BindAuditFilters(SqliteCommand cmd, string? varlik, string? varlikId, string? islem, long? fromUnix, long? toUnix, string? search)
    {
        if (!string.IsNullOrWhiteSpace(varlik)) cmd.Param("@v", varlik);
        if (!string.IsNullOrWhiteSpace(varlikId)) cmd.Param("@vid", varlikId);
        if (!string.IsNullOrWhiteSpace(islem)) cmd.Param("@i", islem);
        if (fromUnix.HasValue) cmd.Param("@from", fromUnix.Value);
        if (toUnix.HasValue) cmd.Param("@to", toUnix.Value);
        if (!string.IsNullOrWhiteSpace(search)) cmd.Param("@search", search.Trim());
    }
}
