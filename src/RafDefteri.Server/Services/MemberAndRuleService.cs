// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using RafDefteri.Contracts;
using RafDefteri.Server.Data;
using RafDefteri.Server.Infrastructure;

namespace RafDefteri.Server.Services;

public sealed class MemberAndRuleService
{
    private readonly SqliteDb _db;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly ILibraryClock _clock;

    public MemberAndRuleService(SqliteDb db, UserManager<IdentityUser> userManager, ILibraryClock clock)
    {
        _db = db;
        _userManager = userManager;
        _clock = clock;
    }

    // ==================== MEMBER TYPES & RULES ====================

    public async Task<IReadOnlyList<MemberTypeWithRuleDto>> GetMemberTypesAsync(CancellationToken ct)
    {
        return await _db.ExecuteReadAsync(async conn =>
        {
            var list = new List<MemberTypeWithRuleDto>();
            await using var cmd = conn.CreateSql("""
                SELECT UT.Uye_Turu_Id, UT.Ad,
                       K.Kural_Id, K.Max_Kitap, K.Sure_Gun, K.Gunluk_Ceza_Kurus,
                       K.Borc_Siniri_Kurus, K.Kayip_Esik_Gun, K.Max_Ihtar,
                       K.Kayipta_Otomatik_Yasakla, K.Onayli
                FROM Uye_Turu UT
                LEFT JOIN Kural K ON K.Uye_Turu_Id = UT.Uye_Turu_Id
                ORDER BY UT.Ad COLLATE TR_CI ASC;
                """);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var utId = r.GetInt64(0);
                var ad = r.GetString(1);
                RuleDto? rule = r.IsDBNull(2)
                    ? null
                    : new RuleDto(
                        r.GetInt64(2),
                        utId,
                        r.GetInt32(3),
                        r.GetInt32(4),
                        r.GetInt64(5),
                        r.GetInt64(6),
                        r.GetInt32(7),
                        r.GetInt32(8),
                        r.GetInt64(9) == 1,
                        r.GetInt64(10) == 1);
                list.Add(new MemberTypeWithRuleDto(utId, ad, rule));
            }
            return list;
        }, ct);
    }

    public async Task<MemberTypeWithRuleDto> CreateMemberTypeAsync(string accountId, CreateMemberTypeRequest request, CancellationToken ct)
    {
        var ad = request.Ad?.Trim() ?? string.Empty;
        if (ad.Length is < 1 or > 40)
            throw ApiException.ValidationField("ad", "Üyelik türü adı 1 ile 40 karakter arasında olmalıdır.");

        var id = await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using var cmd = conn.CreateSql("INSERT INTO Uye_Turu (Ad) VALUES (@ad);").Param("@ad", ad);
            await cmd.ExecuteNonQueryAsync(ct);
            var newId = await conn.LastInsertRowIdAsync();
            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Uye_Turu", newId.ToString(), "Olustur", _clock.UtcNowUnix,
                new { ad });
            return newId;
        }, ct);

        return new MemberTypeWithRuleDto(id, ad, null);
    }

    public async Task<RuleDto> UpsertRuleAsync(string accountId, long memberTypeId, UpdateRuleRequest request, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.MaxKitap is < 1 or > 32767) errors["maxKitap"] = ["MaxKitap 1..32767 arasında olmalıdır."];
        if (request.SureGun is < 1 or > 32767) errors["sureGun"] = ["SureGun 1..32767 arasında olmalıdır."];
        if (request.GunlukCezaKurus is < 0 or > 9_999_999_999) errors["gunlukCezaKurus"] = ["GunlukCezaKurus geçersiz."];
        if (request.BorcSiniriKurus is < 0 or > 999_999_999_999) errors["borcSiniriKurus"] = ["BorcSiniriKurus geçersiz."];
        if (request.KayipEsikGun is < 1 or > 32767) errors["kayipEsikGun"] = ["KayipEsikGun 1..32767 arasında olmalıdır."];
        if (request.MaxIhtar is < 0 or > 32767) errors["maxIhtar"] = ["MaxIhtar 0..32767 arasında olmalıdır."];
        if (errors.Count > 0)
            throw ApiException.Validation("Kural değerleri geçersiz.", errors);

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using (var chk = conn.CreateSql("SELECT 1 FROM Uye_Turu WHERE Uye_Turu_Id = @id;").Param("@id", memberTypeId))
            {
                if (await chk.ExecuteScalarAsync(ct) is null)
                    throw ApiException.NotFound($"Üye türü bulunamadı (#{memberTypeId}).");
            }

            long kuralId;
            int? previousWarningLimit = null;
            await using (var existing = conn.CreateSql("SELECT Kural_Id, Max_Ihtar FROM Kural WHERE Uye_Turu_Id = @id;").Param("@id", memberTypeId))
            {
                long? found = null;
                await using (var reader = await existing.ExecuteReaderAsync(ct))
                {
                    if (await reader.ReadAsync(ct))
                    {
                        found = reader.GetInt64(0);
                        previousWarningLimit = reader.GetInt32(1);
                    }
                }
                if (!found.HasValue)
                {
                    await using var ins = conn.CreateSql("""
                        INSERT INTO Kural (Uye_Turu_Id, Max_Kitap, Sure_Gun, Gunluk_Ceza_Kurus, Borc_Siniri_Kurus, Kayip_Esik_Gun, Max_Ihtar, Kayipta_Otomatik_Yasakla, Onayli)
                        VALUES (@ut, @mk, @sg, @gc, @bs, @ke, @mi, @ky, @on);
                        """)
                        .Param("@ut", memberTypeId)
                        .Param("@mk", request.MaxKitap)
                        .Param("@sg", request.SureGun)
                        .Param("@gc", request.GunlukCezaKurus)
                        .Param("@bs", request.BorcSiniriKurus)
                        .Param("@ke", request.KayipEsikGun)
                        .Param("@mi", request.MaxIhtar)
                        .Param("@ky", request.KayiptaOtomatikYasakla ? 1 : 0)
                        .Param("@on", request.Onayli ? 1 : 0);
                    await ins.ExecuteNonQueryAsync(ct);
                    kuralId = await conn.LastInsertRowIdAsync();
                }
                else
                {
                    kuralId = found.Value;
                    await using var upd = conn.CreateSql("""
                        UPDATE Kural
                        SET Max_Kitap = @mk, Sure_Gun = @sg, Gunluk_Ceza_Kurus = @gc, Borc_Siniri_Kurus = @bs,
                            Kayip_Esik_Gun = @ke, Max_Ihtar = @mi, Kayipta_Otomatik_Yasakla = @ky, Onayli = @on
                        WHERE Kural_Id = @kid;
                        """)
                        .Param("@mk", request.MaxKitap)
                        .Param("@sg", request.SureGun)
                        .Param("@gc", request.GunlukCezaKurus)
                        .Param("@bs", request.BorcSiniriKurus)
                        .Param("@ke", request.KayipEsikGun)
                        .Param("@mi", request.MaxIhtar)
                        .Param("@ky", request.KayiptaOtomatikYasakla ? 1 : 0)
                        .Param("@on", request.Onayli ? 1 : 0)
                        .Param("@kid", kuralId);
                    await upd.ExecuteNonQueryAsync(ct);
                }
            }

            // Dynamically re-evaluate affected active members when Max_Ihtar > 0.
            var autoBanned = new List<AffectedMemberDto>();
            if (request.MaxIhtar > 0)
            {
                await using (var find = conn.CreateSql("""
                    SELECT U.Uye_Id, U.Kart_No, U.Ad_Soyad
                    FROM Uye U
                    WHERE U.Uye_Turu_Id = @ut
                      AND U.Durum = 'aktif'
                      AND (SELECT COUNT(1) FROM Ihtar I WHERE I.Uye_Id = U.Uye_Id AND I.Aktif = 1) >= @mi;
                    """)
                    .Param("@ut", memberTypeId)
                    .Param("@mi", request.MaxIhtar))
                await using (var r = await find.ExecuteReaderAsync(ct))
                {
                    while (await r.ReadAsync(ct))
                        autoBanned.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2)));
                }

                foreach (var member in autoBanned)
                {
                    var uyeId = member.UyeId;
                    await using var ban = conn.CreateSql("UPDATE Uye SET Durum = 'yasakli' WHERE Uye_Id = @uid;").Param("@uid", uyeId);
                    await ban.ExecuteNonQueryAsync(ct);
                    await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Uye", uyeId.ToString(), "OtomatikYasakla", _clock.UtcNowUnix,
                        new { neden = "KuralMaxIhtarDusuruldu", yeniMaxIhtar = request.MaxIhtar, kuralId });
                }
            }

            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Kural", kuralId.ToString(), "Guncelle", _clock.UtcNowUnix,
                new
                {
                    uyeTuruId = memberTypeId,
                    request.MaxKitap,
                    request.SureGun,
                    request.GunlukCezaKurus,
                    request.BorcSiniriKurus,
                    request.KayipEsikGun,
                    oncekiMaxIhtar = previousWarningLimit,
                    request.MaxIhtar,
                    request.KayiptaOtomatikYasakla,
                    request.Onayli,
                    otomatikYasaklananUyeler = autoBanned.Select(member => member.UyeId)
                });

            return new RuleDto(
                kuralId,
                memberTypeId,
                request.MaxKitap,
                request.SureGun,
                request.GunlukCezaKurus,
                request.BorcSiniriKurus,
                request.KayipEsikGun,
                request.MaxIhtar,
                request.KayiptaOtomatikYasakla,
                request.Onayli) { YeniYasaklananUyeler = autoBanned };
        }, ct);
    }

    // ==================== MEMBERS ====================

    public async Task<PagedResult<MemberSummaryDto>> GetMembersAsync(string? q, string? durum, long? uyeTuruId, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = CatalogService.NormalizePage(page, pageSize);
        return await _db.ExecuteReadAsync(async conn =>
        {
            var where = new List<string> { "1 = 1" };
            if (!string.IsNullOrWhiteSpace(q))
                where.Add("(instr(tr_norm(U.Ad_Soyad), tr_norm(@q)) > 0 OR instr(tr_norm(U.Kart_No), tr_norm(@q)) > 0)");
            if (!string.IsNullOrWhiteSpace(durum))
                where.Add("U.Durum = @durum");
            if (uyeTuruId.HasValue)
                where.Add("U.Uye_Turu_Id = @ut");

            var whereSql = string.Join(" AND ", where);

            await using var cnt = conn.CreateSql($"SELECT COUNT(1) FROM Uye U WHERE {whereSql};");
            if (!string.IsNullOrWhiteSpace(q)) cnt.Param("@q", q);
            if (!string.IsNullOrWhiteSpace(durum)) cnt.Param("@durum", durum);
            if (uyeTuruId.HasValue) cnt.Param("@ut", uyeTuruId.Value);
            var total = Convert.ToInt32(await cnt.ExecuteScalarAsync(ct));

            var items = new List<MemberSummaryDto>();
            await using var cmd = conn.CreateSql($"""
                SELECT U.Uye_Id, U.Kart_No, U.Ad_Soyad, U.Durum, U.Uye_Turu_Id, UT.Ad,
                       CASE WHEN U.Hesap_Id IS NOT NULL THEN 1 ELSE 0 END AS HesapBagli,
                       (SELECT COUNT(1) FROM Odunc O WHERE O.Uye_Id = U.Uye_Id AND O.Iade_Zamani IS NULL) AS AktifOdunc,
                       COALESCE((SELECT SUM(VB.Kalan_Kurus) FROM V_Kesin_Borc VB WHERE VB.Uye_Id = U.Uye_Id), 0) AS KalanBorc,
                       (SELECT COUNT(1) FROM Ihtar I WHERE I.Uye_Id = U.Uye_Id AND I.Aktif = 1) AS AktifIhtar
                FROM Uye U
                JOIN Uye_Turu UT ON UT.Uye_Turu_Id = U.Uye_Turu_Id
                WHERE {whereSql}
                ORDER BY U.Ad_Soyad COLLATE TR_CI ASC
                LIMIT @limit OFFSET @offset;
                """)
                .Param("@limit", pageSize)
                .Param("@offset", (page - 1) * pageSize);
            if (!string.IsNullOrWhiteSpace(q)) cmd.Param("@q", q);
            if (!string.IsNullOrWhiteSpace(durum)) cmd.Param("@durum", durum);
            if (uyeTuruId.HasValue) cmd.Param("@ut", uyeTuruId.Value);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                items.Add(new MemberSummaryDto(
                    r.GetInt64(0),
                    r.GetString(1),
                    r.GetString(2),
                    r.GetString(3),
                    r.GetInt64(4),
                    r.GetString(5),
                    r.GetInt64(6) == 1,
                    r.GetInt32(7),
                    r.GetInt64(8),
                    r.GetInt32(9)));
            }

            return CatalogService.BuildPage(items, page, pageSize, total);
        }, ct);
    }

    public async Task<MemberDetailDto> GetMemberByIdAsync(long memberId, CancellationToken ct) =>
        await _db.ExecuteReadAsync(conn => ReadMemberDetailAsync(conn, "U.Uye_Id = @p", memberId, ct), ct);

    public async Task<MemberDetailDto> GetMemberByCardAsync(string cardNumber, CancellationToken ct)
    {
        var clean = cardNumber?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(clean))
            throw ApiException.ValidationField("cardNumber", "Kart numarası boş olamaz.");
        return await _db.ExecuteReadAsync(conn => ReadMemberDetailAsync(conn, "U.Kart_No = @p", clean, ct), ct);
    }

    public async Task<MemberDetailDto> CreateMemberAsync(string accountId, CreateMemberRequest request, CancellationToken ct)
    {
        var kartNo = request.KartNo?.Trim() ?? string.Empty;
        var adSoyad = request.AdSoyad?.Trim() ?? string.Empty;
        var durum = string.IsNullOrWhiteSpace(request.Durum) ? MemberStatuses.Aktif : request.Durum.Trim();

        var errors = new Dictionary<string, string[]>();
        if (kartNo.Length is < 1 or > 20) errors["kartNo"] = ["Kart numarası 1..20 karakter olmalıdır."];
        if (adSoyad.Length is < 1 or > 120) errors["adSoyad"] = ["Ad soyad 1..120 karakter olmalıdır."];
        if (!MemberStatuses.IsValid(durum)) errors["durum"] = ["Durum aktif, pasif veya yasakli olmalıdır."];
        if (errors.Count > 0) throw ApiException.Validation("Üye alanları geçersiz.", errors);

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using (var utChk = conn.CreateSql("SELECT 1 FROM Uye_Turu WHERE Uye_Turu_Id = @id;").Param("@id", request.UyeTuruId))
            {
                if (await utChk.ExecuteScalarAsync(ct) is null)
                    throw ApiException.NotFound($"Üye türü bulunamadı (#{request.UyeTuruId}).");
            }

            await using var ins = conn.CreateSql("""
                INSERT INTO Uye (Hesap_Id, Uye_Turu_Id, Kart_No, Ad_Soyad, Durum)
                VALUES (NULL, @ut, @k, @ad, @d);
                """)
                .Param("@ut", request.UyeTuruId)
                .Param("@k", kartNo)
                .Param("@ad", adSoyad)
                .Param("@d", durum);
            await ins.ExecuteNonQueryAsync(ct);
            var id = await conn.LastInsertRowIdAsync();

            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Uye", id.ToString(), "Olustur", _clock.UtcNowUnix,
                new { kartNo, adSoyad, uyeTuruId = request.UyeTuruId, durum });

            return await ReadMemberDetailAsync(conn, "U.Uye_Id = @p", id, ct);
        }, ct);
    }

    public async Task<MemberDetailDto> UpdateMemberAsync(string accountId, long memberId, UpdateMemberRequest request, CancellationToken ct)
    {
        var adSoyad = request.AdSoyad?.Trim() ?? string.Empty;
        var durum = request.Durum?.Trim() ?? string.Empty;

        var errors = new Dictionary<string, string[]>();
        if (adSoyad.Length is < 1 or > 120) errors["adSoyad"] = ["Ad soyad 1..120 karakter olmalıdır."];
        if (!MemberStatuses.IsValid(durum)) errors["durum"] = ["Durum aktif, pasif veya yasakli olmalıdır."];
        if (errors.Count > 0) throw ApiException.Validation("Üye alanları geçersiz.", errors);

        return await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await using (var utChk = conn.CreateSql("SELECT 1 FROM Uye_Turu WHERE Uye_Turu_Id = @id;").Param("@id", request.UyeTuruId))
            {
                if (await utChk.ExecuteScalarAsync(ct) is null)
                    throw ApiException.NotFound($"Üye türü bulunamadı (#{request.UyeTuruId}).");
            }

            string previousStatus;
            long previousTypeId;
            await using (var current = conn.CreateSql("SELECT Durum, Uye_Turu_Id FROM Uye WHERE Uye_Id = @id;").Param("@id", memberId))
            await using (var reader = await current.ExecuteReaderAsync(ct))
            {
                if (!await reader.ReadAsync(ct))
                    throw ApiException.NotFound($"Üye bulunamadı (#{memberId}).");
                previousStatus = reader.GetString(0);
                previousTypeId = reader.GetInt64(1);
            }

            await using var upd = conn.CreateSql("UPDATE Uye SET Ad_Soyad = @ad, Uye_Turu_Id = @ut, Durum = @d WHERE Uye_Id = @id;")
                .Param("@ad", adSoyad)
                .Param("@ut", request.UyeTuruId)
                .Param("@d", durum)
                .Param("@id", memberId);
            await upd.ExecuteNonQueryAsync(ct);

            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Uye", memberId.ToString(), "Guncelle", _clock.UtcNowUnix,
                new { adSoyad, uyeTuruId = request.UyeTuruId, oncekiDurum = previousStatus, durum });

            if (durum == MemberStatuses.Aktif && previousTypeId != request.UyeTuruId)
                await CirculationService.EvaluateWarningAutoBanAsync(conn, accountId, memberId, request.UyeTuruId,
                    warningType: null, durum, _clock.UtcNowUnix, ct);

            return await ReadMemberDetailAsync(conn, "U.Uye_Id = @p", memberId, ct);
        }, ct);
    }

    public async Task<LinkMemberAccountResponse> LinkMemberAccountAsync(string staffAccountId, long memberId, LinkMemberAccountRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            throw ApiException.Validation("Kullanıcı adı, e-posta ve parola zorunludur.");

        var existingHesapId = await _db.ExecuteReadAsync(async conn =>
        {
            await using var cmd = conn.CreateSql("SELECT Hesap_Id FROM Uye WHERE Uye_Id = @id;").Param("@id", memberId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw ApiException.NotFound($"Üye bulunamadı (#{memberId}).");
            return r.IsDBNull(0) ? null : r.GetString(0);
        }, ct);

        if (!string.IsNullOrEmpty(existingHesapId))
            throw ApiException.Conflict(ErrorCodes.AccountAlreadyLinked, "Hesap zaten bağlı", "Bu üyeye zaten bir giriş hesabı bağlı.");

        var userName = request.UserName.Trim();
        var email = request.Email.Trim();

        if (await _userManager.FindByNameAsync(userName) is not null)
            throw ApiException.Conflict(ErrorCodes.DuplicateValue, "Yinelenen kullanıcı adı", "Bu kullanıcı adı zaten kullanılıyor.");

        var identityUser = new IdentityUser { UserName = userName, Email = email, EmailConfirmed = true };
        var createResult = await _userManager.CreateAsync(identityUser, request.Password);
        if (!createResult.Succeeded)
        {
            var errs = createResult.Errors.Select(e => e.Description).ToArray();
            throw ApiException.Validation("Giriş hesabı oluşturulamadı.", new Dictionary<string, string[]> { ["account"] = errs });
        }

        await _userManager.AddToRoleAsync(identityUser, Roles.Uye);

        try
        {
            await _db.ExecuteWriteAsync(async (conn, _) =>
            {
                await using var upd = conn.CreateSql("UPDATE Uye SET Hesap_Id = @hid WHERE Uye_Id = @id AND Hesap_Id IS NULL;")
                    .Param("@hid", identityUser.Id)
                    .Param("@id", memberId);
                if (await upd.ExecuteNonQueryAsync(ct) == 0)
                    throw ApiException.Conflict(ErrorCodes.AccountAlreadyLinked, "Hesap zaten bağlı", "Bu üyeye zaten bir giriş hesabı bağlı.");

                await DatabaseBootstrapper.WriteAuditAsync(conn, staffAccountId, "Uye", memberId.ToString(), "HesapBagla", _clock.UtcNowUnix,
                    new { hesapId = identityUser.Id, userName, email });
            }, ct);
        }
        catch
        {
            await _userManager.DeleteAsync(identityUser);
            throw;
        }

        return new LinkMemberAccountResponse(memberId, identityUser.Id, userName, email);
    }

    public async Task ResetMemberPasswordAsync(string staffAccountId, long memberId, ResetPasswordRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword))
            throw ApiException.ValidationField("newPassword", "Yeni parola boş olamaz.");

        var hesapId = await _db.ExecuteReadAsync(async conn =>
        {
            await using var cmd = conn.CreateSql("SELECT Hesap_Id FROM Uye WHERE Uye_Id = @id;").Param("@id", memberId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct))
                throw ApiException.NotFound($"Üye bulunamadı (#{memberId}).");
            return r.IsDBNull(0) ? null : r.GetString(0);
        }, ct);

        if (string.IsNullOrEmpty(hesapId))
            throw ApiException.NotFound("Bu üyeye bağlı bir giriş hesabı bulunmuyor.");

        var user = await _userManager.FindByIdAsync(hesapId) ?? throw ApiException.NotFound("Kullanıcı hesabı bulunamadı.");
        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var res = await _userManager.ResetPasswordAsync(user, token, request.NewPassword);
        if (!res.Succeeded)
            throw ApiException.Validation("Parola sıfırlanamadı.",
                new Dictionary<string, string[]> { ["newPassword"] = res.Errors.Select(e => e.Description).ToArray() });

        await _userManager.UpdateSecurityStampAsync(user);

        await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await DatabaseBootstrapper.WriteAuditAsync(conn, staffAccountId, "Uye", memberId.ToString(), "ParolaSifirla", _clock.UtcNowUnix,
                new { hesapId });
        }, ct);
    }

    // ==================== SELF SERVICE (/api/v1/me) ====================

    public async Task<MyProfileDto> GetMyProfileAsync(string accountId, CancellationToken ct)
    {
        var detail = await _db.ExecuteReadAsync(conn => ReadMemberDetailAsync(conn, "U.Hesap_Id = @p", accountId, ct), ct);
        return new MyProfileDto(
            detail.UyeId,
            detail.KartNo,
            detail.AdSoyad,
            detail.Durum,
            detail.UyeTuruAd,
            detail.Kural,
            detail.AktifOduncSayisi,
            detail.KesinKalanBorcKurus,
            detail.AcikGecikmeTahminiKurus,
            detail.AktifIhtarSayisi,
            detail.KayitZamani);
    }

    public async Task<PagedResult<MemberLoanDto>> GetMyLoansAsync(string accountId, string? status, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = CatalogService.NormalizePage(page, pageSize);
        var today = _clock.TodayIstanbul;

        return await _db.ExecuteReadAsync(async conn =>
        {
            var uyeId = await RequireMemberIdByAccountAsync(conn, accountId, ct);
            var filter = status?.Trim().ToLowerInvariant() switch
            {
                "open" => "O.Iade_Zamani IS NULL",
                "returned" => "O.Iade_Zamani IS NOT NULL",
                _ => "1 = 1"
            };

            await using var cnt = conn.CreateSql($"SELECT COUNT(1) FROM Odunc O WHERE O.Uye_Id = @uid AND {filter};").Param("@uid", uyeId);
            var total = Convert.ToInt32(await cnt.ExecuteScalarAsync(ct));

            var items = new List<MemberLoanDto>();
            await using var cmd = conn.CreateSql($"""
                SELECT O.Odunc_Id, N.Kitap_Id, K.Baslik, N.Barkod, O.Verilis_Tarihi, O.Son_Teslim,
                       O.Iade_Zamani, O.Gunluk_Ceza_Kurus, B.Tutar_Kurus
                FROM Odunc O
                JOIN Nusha N ON N.Nusha_Id = O.Nusha_Id
                JOIN Kitap K ON K.Kitap_Id = N.Kitap_Id
                LEFT JOIN Borc B ON B.Odunc_Id = O.Odunc_Id
                WHERE O.Uye_Id = @uid AND {filter}
                ORDER BY O.Verilis_Zamani DESC
                LIMIT @limit OFFSET @offset;
                """)
                .Param("@uid", uyeId)
                .Param("@limit", pageSize)
                .Param("@offset", (page - 1) * pageSize);

            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var sonTeslim = r.GetString(5);
                var iadeZamani = r.IsDBNull(6) ? (long?)null : r.GetInt64(6);
                var daily = r.GetInt64(7);
                var settledFine = r.IsDBNull(8) ? (long?)null : r.GetInt64(8);

                int overdueDays;
                long fine;
                if (iadeZamani is null)
                {
                    overdueDays = LibraryClock.CalculateOverdueDays(sonTeslim, today);
                    fine = overdueDays * daily;
                }
                else
                {
                    fine = settledFine ?? 0;
                    overdueDays = daily > 0 ? (int)(fine / daily) : 0;
                }

                items.Add(new MemberLoanDto(
                    r.GetInt64(0),
                    r.GetInt64(1),
                    r.GetString(2),
                    r.GetString(3),
                    r.GetString(4),
                    sonTeslim,
                    iadeZamani,
                    daily,
                    overdueDays,
                    fine,
                    iadeZamani is null && overdueDays > 0));
            }

            return CatalogService.BuildPage(items, page, pageSize, total);
        }, ct);
    }

    public async Task<MyDebtsDto> GetMyDebtsAsync(string accountId, bool onlyUnpaid, CancellationToken ct)
    {
        var today = _clock.TodayIstanbul;
        return await _db.ExecuteReadAsync(async conn =>
        {
            var uyeId = await RequireMemberIdByAccountAsync(conn, accountId, ct);
            var openEstimate = await ComputeOpenOverdueEstimateAsync(conn, uyeId, today, ct);

            long? limit = null;
            await using (var lCmd = conn.CreateSql("""
                SELECT K.Borc_Siniri_Kurus FROM Uye U
                LEFT JOIN Kural K ON K.Uye_Turu_Id = U.Uye_Turu_Id
                WHERE U.Uye_Id = @uid;
                """).Param("@uid", uyeId))
            {
                var v = await lCmd.ExecuteScalarAsync(ct);
                if (v is not null && v != DBNull.Value) limit = Convert.ToInt64(v);
            }

            var debts = await DebtWarningAdminService.ReadDebtsForMemberAsync(conn, uyeId, onlyUnpaid, ct);
            var totalRemaining = debts.Sum(d => d.KalanKurus);

            return new MyDebtsDto(totalRemaining, openEstimate, limit, debts);
        }, ct);
    }

    public async Task<IReadOnlyList<WarningDto>> GetMyWarningsAsync(string accountId, bool onlyActive, CancellationToken ct)
    {
        return await _db.ExecuteReadAsync(async conn =>
        {
            var uyeId = await RequireMemberIdByAccountAsync(conn, accountId, ct);
            var activeFilter = onlyActive ? "AND I.Aktif = 1" : string.Empty;
            var list = new List<WarningDto>();
            await using var cmd = conn.CreateSql($"""
                SELECT I.Ihtar_Id, I.Uye_Id, U.Kart_No, U.Ad_Soyad, I.Odunc_Id, I.Personel_Id, P.Ad_Soyad,
                       I.Tur, I.Aciklama, I.Zaman, I.Aktif
                FROM Ihtar I
                JOIN Uye U ON U.Uye_Id = I.Uye_Id
                JOIN Personel P ON P.Personel_Id = I.Personel_Id
                WHERE I.Uye_Id = @uid {activeFilter}
                ORDER BY I.Zaman DESC;
                """).Param("@uid", uyeId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new WarningDto(
                    r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3),
                    r.IsDBNull(4) ? null : r.GetInt64(4),
                    r.GetInt64(5), r.GetString(6),
                    r.GetString(7), r.GetString(8), r.GetInt64(9), r.GetInt64(10) == 1));
            }
            return list;
        }, ct);
    }

    public async Task<IReadOnlyList<MemberNotificationDto>> GetMyNotificationsAsync(string accountId, CancellationToken ct)
    {
        return await _db.ExecuteReadAsync(async conn =>
        {
            var memberId = await RequireMemberIdByAccountAsync(conn, accountId, ct);
            await using var command = conn.CreateSql($"""
                SELECT I.Ihtar_Id AS Id, 'ihtar' AS Tur, I.Aciklama AS Aciklama, I.Zaman AS Zaman
                FROM Ihtar I WHERE I.Uye_Id = @memberId
                UNION ALL
                SELECT IK.Islem_Kaydi_Id, 'yasak', COALESCE(json_extract(IK.Ayrinti, '$.neden'), 'GorevliKarari'), IK.Zaman
                FROM Islem_Kaydi IK
                WHERE IK.Varlik = 'Uye' AND IK.Varlik_Id = @entityId AND {MemberBanAuditFilter}
                ORDER BY Zaman DESC, Tur DESC, Id DESC LIMIT 30;
                """).Param("@memberId", memberId)
                .Param("@entityId", memberId.ToString(System.Globalization.CultureInfo.InvariantCulture));

            var notifications = new List<MemberNotificationDto>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                notifications.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3)));

            return notifications;
        }, ct);
    }

    // ==================== HELPERS ====================

    private const string MemberBanAuditFilter = """
        (IK.Islem IN ('Yasakla', 'OtomatikYasakla') OR
         json_extract(IK.Ayrinti, '$.durum') = 'yasakli' AND
         (IK.Islem = 'Olustur' OR IK.Islem = 'Guncelle' AND json_extract(IK.Ayrinti, '$.oncekiDurum') <> 'yasakli'))
        """;

    private async Task<MemberDetailDto> ReadMemberDetailAsync(SqliteConnection conn, string whereClause, object paramValue, CancellationToken ct)
    {
        var today = _clock.TodayIstanbul;
        await using var cmd = conn.CreateSql($"""
            SELECT U.Uye_Id, U.Hesap_Id, AU.UserName, AU.Email, U.Kart_No, U.Ad_Soyad, U.Durum,
                   U.Uye_Turu_Id, UT.Ad,
                   K.Kural_Id, K.Max_Kitap, K.Sure_Gun, K.Gunluk_Ceza_Kurus, K.Borc_Siniri_Kurus,
                   K.Kayip_Esik_Gun, K.Max_Ihtar, K.Kayipta_Otomatik_Yasakla, K.Onayli,
                   (SELECT COUNT(1) FROM Odunc O WHERE O.Uye_Id = U.Uye_Id AND O.Iade_Zamani IS NULL) AS AktifOdunc,
                   COALESCE((SELECT SUM(VB.Kalan_Kurus) FROM V_Kesin_Borc VB WHERE VB.Uye_Id = U.Uye_Id), 0) AS KalanBorc,
                   (SELECT COUNT(1) FROM Ihtar I WHERE I.Uye_Id = U.Uye_Id AND I.Aktif = 1) AS AktifIhtar,
                   (SELECT MIN(IK.Zaman) FROM Islem_Kaydi IK WHERE IK.Varlik = 'Uye' AND IK.Varlik_Id = CAST(U.Uye_Id AS TEXT) AND IK.Islem = 'Olustur') AS KayitZamani
            FROM Uye U
            JOIN Uye_Turu UT ON UT.Uye_Turu_Id = U.Uye_Turu_Id
            LEFT JOIN AspNetUsers AU ON AU.Id = U.Hesap_Id
            LEFT JOIN Kural K ON K.Uye_Turu_Id = U.Uye_Turu_Id
            WHERE {whereClause};
            """).Param("@p", paramValue);

        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            throw ApiException.NotFound("Üye kaydı bulunamadı.");

        var uyeId = r.GetInt64(0);
        var hesapId = r.IsDBNull(1) ? null : r.GetString(1);
        var userName = r.IsDBNull(2) ? null : r.GetString(2);
        var email = r.IsDBNull(3) ? null : r.GetString(3);
        var kartNo = r.GetString(4);
        var adSoyad = r.GetString(5);
        var durum = r.GetString(6);
        var utId = r.GetInt64(7);
        var utAd = r.GetString(8);

        RuleDto? rule = r.IsDBNull(9)
            ? null
            : new RuleDto(
                r.GetInt64(9), utId, r.GetInt32(10), r.GetInt32(11), r.GetInt64(12),
                r.GetInt64(13), r.GetInt32(14), r.GetInt32(15), r.GetInt64(16) == 1, r.GetInt64(17) == 1);

        var aktifOdunc = r.GetInt32(18);
        var kalanBorc = r.GetInt64(19);
        var aktifIhtar = r.GetInt32(20);
        var kayitZamani = r.IsDBNull(21) ? (long?)null : r.GetInt64(21);
        await r.CloseAsync();

        var openEstimate = await ComputeOpenOverdueEstimateAsync(conn, uyeId, today, ct);

        return new MemberDetailDto(
            uyeId, hesapId, userName, email, kartNo, adSoyad, durum, utId, utAd, rule,
            aktifOdunc, kalanBorc, openEstimate, aktifIhtar, kayitZamani)
        {
            YasakBilgisi = durum == MemberStatuses.Yasakli ? await ReadCurrentBanAsync(conn, uyeId, ct) : null
        };
    }

    private static async Task<MemberBanDto?> ReadCurrentBanAsync(SqliteConnection conn, long memberId, CancellationToken ct)
    {
        await using var command = conn.CreateSql($"""
            SELECT IK.Zaman, COALESCE(P.Ad_Soyad, AU.UserName),
                   COALESCE(json_extract(IK.Ayrinti, '$.neden'), 'GorevliKarari'),
                   json_extract(IK.Ayrinti, '$.oduncId')
            FROM Islem_Kaydi IK
            LEFT JOIN Personel P ON P.Hesap_Id = IK.Hesap_Id
            LEFT JOIN AspNetUsers AU ON AU.Id = IK.Hesap_Id
            WHERE IK.Varlik = 'Uye' AND IK.Varlik_Id = @member AND {MemberBanAuditFilter}
            AND IK.Islem_Kaydi_Id > COALESCE((
                SELECT MAX(Clear.Islem_Kaydi_Id) FROM Islem_Kaydi Clear
                WHERE Clear.Varlik = 'Uye' AND Clear.Varlik_Id = @member AND Clear.Islem = 'Guncelle'
                  AND json_extract(Clear.Ayrinti, '$.durum') <> 'yasakli'
            ), 0)
            ORDER BY IK.Islem_Kaydi_Id DESC LIMIT 1;
            """).Param("@member", memberId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return new(reader.GetString(2), reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.IsDBNull(3) ? null : reader.GetInt64(3));
    }

    public static async Task<long> RequireMemberIdByAccountAsync(SqliteConnection conn, string accountId, CancellationToken ct)
    {
        await using var cmd = conn.CreateSql("SELECT Uye_Id FROM Uye WHERE Hesap_Id = @hid;").Param("@hid", accountId);
        var val = await cmd.ExecuteScalarAsync(ct);
        if (val is null || val == DBNull.Value)
            throw ApiException.NotFound("Hesabınıza bağlı bir üye profili bulunamadı.");
        return Convert.ToInt64(val);
    }

    public static async Task<long> ComputeOpenOverdueEstimateAsync(SqliteConnection conn, long uyeId, DateOnly todayIstanbul, CancellationToken ct)
    {
        long sum = 0;
        await using var cmd = conn.CreateSql("""
            SELECT Son_Teslim, Gunluk_Ceza_Kurus
            FROM Odunc
            WHERE Uye_Id = @uid AND Iade_Zamani IS NULL AND Son_Teslim < @today;
            """)
            .Param("@uid", uyeId)
            .Param("@today", todayIstanbul.ToString("yyyy-MM-dd"));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var days = LibraryClock.CalculateOverdueDays(r.GetString(0), todayIstanbul);
            sum += days * r.GetInt64(1);
        }
        return sum;
    }
}
