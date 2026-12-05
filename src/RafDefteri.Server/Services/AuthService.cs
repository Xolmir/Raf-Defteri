// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using RafDefteri.Contracts;
using RafDefteri.Server.Data;
using RafDefteri.Server.Infrastructure;

namespace RafDefteri.Server.Services;

public sealed class AuthService
{
    private readonly UserManager<IdentityUser> _userManager;
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly IOptionsMonitor<BearerTokenOptions> _bearerOptions;
    private readonly SqliteDb _db;
    private readonly ILibraryClock _clock;

    public AuthService(
        UserManager<IdentityUser> userManager,
        SignInManager<IdentityUser> signInManager,
        IOptionsMonitor<BearerTokenOptions> bearerOptions,
        SqliteDb db,
        ILibraryClock clock)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _bearerOptions = bearerOptions;
        _db = db;
        _clock = clock;
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.UserNameOrEmail) || string.IsNullOrWhiteSpace(request.Password))
            throw ApiException.Validation("Kullanıcı adı/e-posta ve parola zorunludur.");

        var identifier = request.UserNameOrEmail.Trim();
        var user = await _userManager.FindByNameAsync(identifier)
                   ?? await _userManager.FindByEmailAsync(identifier);

        if (user is null || !await _userManager.CheckPasswordAsync(user, request.Password))
            throw ApiException.Unauthorized("Kullanıcı adı veya parola hatalı.");

        var roles = (await _userManager.GetRolesAsync(user)).ToList();
        await EnsureStaffActiveIfApplicableAsync(user.Id, roles, ct);

        var twoFactorUsed = false;
        if (await _userManager.GetTwoFactorEnabledAsync(user))
        {
            var totp = NormalizeCode(request.TwoFactorCode);
            var recovery = request.RecoveryCode?.Trim();

            if (string.IsNullOrEmpty(totp) && string.IsNullOrEmpty(recovery))
            {
                throw new ApiException(
                    StatusCodes.Status401Unauthorized,
                    ErrorCodes.TwoFactorRequired,
                    "İki adımlı doğrulama gerekli",
                    "Bu hesapta iki adımlı doğrulama etkin. Doğrulama kodu veya kurtarma kodu girin.");
            }

            if (!string.IsNullOrEmpty(totp))
            {
                var ok = await _userManager.VerifyTwoFactorTokenAsync(
                    user, _userManager.Options.Tokens.AuthenticatorTokenProvider, totp);
                if (!ok)
                {
                    throw new ApiException(
                        StatusCodes.Status401Unauthorized,
                        ErrorCodes.InvalidTwoFactorCode,
                        "Doğrulama kodu geçersiz",
                        "Girilen 6 haneli doğrulama kodu geçersiz veya süresi dolmuş.");
                }
                twoFactorUsed = true;
            }
            else if (!string.IsNullOrEmpty(recovery))
            {
                var cleanRecovery = recovery.Replace(" ", string.Empty, StringComparison.Ordinal);
                var redeem = await _userManager.RedeemTwoFactorRecoveryCodeAsync(user, cleanRecovery);
                if (!redeem.Succeeded)
                {
                    throw new ApiException(
                        StatusCodes.Status401Unauthorized,
                        ErrorCodes.InvalidTwoFactorCode,
                        "Kurtarma kodu geçersiz",
                        "Girilen kurtarma kodu geçersiz veya daha önce kullanılmış.");
                }
                twoFactorUsed = true;
            }
        }

        var (accessToken, refreshToken, expiresIn) = await IssueTokensAsync(user);
        var userDto = await BuildAuthUserDtoAsync(user, roles, ct);

        await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await DatabaseBootstrapper.WriteAuditAsync(conn, user.Id, "Auth", user.Id, "Giris", _clock.UtcNowUnix,
                new { userName = user.UserName, roles, twoFactorUsed });
        }, ct);

        return new LoginResponse("Bearer", accessToken, expiresIn, refreshToken, userDto);
    }

    public async Task<RefreshResponse> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            throw ApiException.ValidationField("refreshToken", "Yenileme token'ı zorunludur.");

        var opts = _bearerOptions.Get(IdentityConstants.BearerScheme);
        var ticket = opts.RefreshTokenProtector.Unprotect(request.RefreshToken);
        if (ticket is null ||
            ticket.Properties.ExpiresUtc is not { } expiresUtc ||
            DateTimeOffset.UtcNow >= expiresUtc)
        {
            throw ApiException.Unauthorized("Yenileme token'ı geçersiz veya süresi dolmuş.");
        }

        var user = await _signInManager.ValidateSecurityStampAsync(ticket.Principal);
        if (user is null)
            throw ApiException.Unauthorized("Oturum geçersiz kılınmış. Lütfen tekrar giriş yapın.");

        var roles = (await _userManager.GetRolesAsync(user)).ToList();
        await EnsureStaffActiveIfApplicableAsync(user.Id, roles, ct);

        var (accessToken, refreshToken, expiresIn) = await IssueTokensAsync(user);
        return new RefreshResponse("Bearer", accessToken, expiresIn, refreshToken);
    }

    public async Task LogoutAsync(string accountId, CancellationToken ct)
    {
        var user = await _userManager.FindByIdAsync(accountId) ?? throw ApiException.Unauthorized();
        await _userManager.UpdateSecurityStampAsync(user);

        await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Auth", accountId, "Cikis", _clock.UtcNowUnix, new { });
        }, ct);
    }

    public async Task ChangePasswordAsync(string accountId, ChangePasswordRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.CurrentPassword) || string.IsNullOrWhiteSpace(request.NewPassword))
            throw ApiException.Validation("Mevcut parola ve yeni parola zorunludur.");

        var user = await _userManager.FindByIdAsync(accountId) ?? throw ApiException.Unauthorized();
        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            var errors = result.Errors.Select(e => e.Description).ToArray();
            throw ApiException.Validation("Parola değiştirilemedi.", new Dictionary<string, string[]> { ["password"] = errors });
        }

        await _userManager.UpdateSecurityStampAsync(user);

        await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Auth", accountId, "ParolaDegistir", _clock.UtcNowUnix, new { });
        }, ct);
    }

    public async Task<AuthUserDto> GetMeAsync(string accountId, CancellationToken ct)
    {
        var user = await _userManager.FindByIdAsync(accountId) ?? throw ApiException.Unauthorized();
        var roles = (await _userManager.GetRolesAsync(user)).ToList();
        return await BuildAuthUserDtoAsync(user, roles, ct);
    }

    public async Task<TwoFactorStatusDto> GetTwoFactorStatusAsync(string accountId, CancellationToken ct)
    {
        var user = await _userManager.FindByIdAsync(accountId) ?? throw ApiException.Unauthorized();
        var enabled = await _userManager.GetTwoFactorEnabledAsync(user);
        var codesLeft = enabled ? await _userManager.CountRecoveryCodesAsync(user) : 0;
        return new TwoFactorStatusDto(enabled, codesLeft);
    }

    public async Task<TwoFactorSetupDto> SetupTwoFactorAsync(string accountId, CancellationToken ct)
    {
        var user = await _userManager.FindByIdAsync(accountId) ?? throw ApiException.Unauthorized();
        var key = await _userManager.GetAuthenticatorKeyAsync(user);
        string? newAccess = null;
        string? newRefresh = null;
        if (string.IsNullOrWhiteSpace(key))
        {
            await _userManager.ResetAuthenticatorKeyAsync(user);
            key = await _userManager.GetAuthenticatorKeyAsync(user);
            (newAccess, newRefresh, _) = await IssueTokensAsync(user);
        }

        var enabled = await _userManager.GetTwoFactorEnabledAsync(user);
        var label = Uri.EscapeDataString($"Raf Defteri:{user.UserName ?? user.Email ?? user.Id}");
        var issuer = Uri.EscapeDataString("Raf Defteri");
        var uri = $"otpauth://totp/{label}?secret={key}&issuer={issuer}&digits=6";
        return new TwoFactorSetupDto(enabled, key!, FormatAuthenticatorKey(key!), uri, newAccess, newRefresh);
    }

    public async Task<RecoveryCodesResponse> EnableTwoFactorAsync(string accountId, EnableTwoFactorRequest request, CancellationToken ct)
    {
        var user = await _userManager.FindByIdAsync(accountId) ?? throw ApiException.Unauthorized();
        var code = NormalizeCode(request.Code);
        if (string.IsNullOrEmpty(code))
            throw ApiException.ValidationField("code", "6 haneli doğrulama kodu zorunludur.");

        var valid = await _userManager.VerifyTwoFactorTokenAsync(
            user, _userManager.Options.Tokens.AuthenticatorTokenProvider, code);
        if (!valid)
        {
            throw new ApiException(
                StatusCodes.Status400BadRequest,
                ErrorCodes.InvalidTwoFactorCode,
                "Doğrulama kodu geçersiz",
                "Girilen 6 haneli doğrulama kodu doğrulanamadı.");
        }

        await _userManager.SetTwoFactorEnabledAsync(user, true);
        var codes = (await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 8))?.ToList() ?? [];
        var (newAccess, newRefresh, _) = await IssueTokensAsync(user);

        await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Auth", accountId, "IkiAdimliAc", _clock.UtcNowUnix,
                new { userName = user.UserName, kurtarmaKoduSayisi = codes.Count });
        }, ct);

        return new RecoveryCodesResponse(codes, newAccess, newRefresh);
    }

    public async Task<RefreshResponse> DisableTwoFactorAsync(string accountId, DisableTwoFactorRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.CurrentPassword))
            throw ApiException.ValidationField("currentPassword", "Mevcut parola zorunludur.");

        var user = await _userManager.FindByIdAsync(accountId) ?? throw ApiException.Unauthorized();
        if (!await _userManager.CheckPasswordAsync(user, request.CurrentPassword))
            throw ApiException.ValidationField("currentPassword", "Mevcut parola hatalı.");

        await _userManager.SetTwoFactorEnabledAsync(user, false);
        await _userManager.ResetAuthenticatorKeyAsync(user);
        var (newAccess, newRefresh, expiresIn) = await IssueTokensAsync(user);

        await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Auth", accountId, "IkiAdimliKapat", _clock.UtcNowUnix,
                new { userName = user.UserName });
        }, ct);

        return new RefreshResponse("Bearer", newAccess, expiresIn, newRefresh);
    }

    public async Task<RecoveryCodesResponse> RegenerateRecoveryCodesAsync(string accountId, CancellationToken ct)
    {
        var user = await _userManager.FindByIdAsync(accountId) ?? throw ApiException.Unauthorized();
        if (!await _userManager.GetTwoFactorEnabledAsync(user))
            throw ApiException.Validation("Kurtarma kodu üretmek için önce iki adımlı doğrulama açılmalıdır.");

        var codes = (await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 8))?.ToList() ?? [];
        var (newAccess, newRefresh, _) = await IssueTokensAsync(user);

        await _db.ExecuteWriteAsync(async (conn, _) =>
        {
            await DatabaseBootstrapper.WriteAuditAsync(conn, accountId, "Auth", accountId, "KurtarmaKoduYenile", _clock.UtcNowUnix,
                new { userName = user.UserName, kurtarmaKoduSayisi = codes.Count });
        }, ct);

        return new RecoveryCodesResponse(codes, newAccess, newRefresh);
    }

    private static string NormalizeCode(string? raw) =>
        string.IsNullOrWhiteSpace(raw)
            ? string.Empty
            : raw.Replace(" ", string.Empty, StringComparison.Ordinal)
                 .Replace("-", string.Empty, StringComparison.Ordinal)
                 .Trim();

    private static string FormatAuthenticatorKey(string unformattedKey)
    {
        var chunks = new List<string>();
        for (var i = 0; i < unformattedKey.Length; i += 4)
        {
            var len = Math.Min(4, unformattedKey.Length - i);
            chunks.Add(unformattedKey.Substring(i, len).ToLowerInvariant());
        }
        return string.Join(' ', chunks);
    }

    private async Task EnsureStaffActiveIfApplicableAsync(string accountId, IReadOnlyList<string> roles, CancellationToken ct)
    {
        if (!roles.Contains(Roles.Gorevli) && !roles.Contains(Roles.Yonetici))
            return;

        var active = await _db.ExecuteReadAsync(async conn =>
        {
            await using var cmd = conn.CreateSql("SELECT Aktif FROM Personel WHERE Hesap_Id = @hid;")
                .Param("@hid", accountId);
            var val = await cmd.ExecuteScalarAsync(ct);
            return val is not null && Convert.ToInt64(val) == 1;
        }, ct);

        if (!active)
            throw ApiException.Forbidden("Personel hesabınız pasif durumda.");
    }

    private async Task<(string AccessToken, string RefreshToken, long ExpiresIn)> IssueTokensAsync(IdentityUser user)
    {
        var principal = await _signInManager.CreateUserPrincipalAsync(user);
        var opts = _bearerOptions.Get(IdentityConstants.BearerScheme);
        var now = DateTimeOffset.UtcNow;

        var accessProps = new AuthenticationProperties
        {
            IssuedUtc = now,
            ExpiresUtc = now.Add(opts.BearerTokenExpiration)
        };
        var refreshProps = new AuthenticationProperties
        {
            IssuedUtc = now,
            ExpiresUtc = now.Add(opts.RefreshTokenExpiration)
        };

        var accessTicket = new AuthenticationTicket(principal, accessProps, $"{IdentityConstants.BearerScheme}:AccessToken");
        var refreshTicket = new AuthenticationTicket(principal, refreshProps, $"{IdentityConstants.BearerScheme}:RefreshToken");

        var accessToken = opts.BearerTokenProtector.Protect(accessTicket);
        var refreshToken = opts.RefreshTokenProtector.Protect(refreshTicket);

        return (accessToken, refreshToken, (long)opts.BearerTokenExpiration.TotalSeconds);
    }

    private async Task<AuthUserDto> BuildAuthUserDtoAsync(IdentityUser user, IReadOnlyList<string> roles, CancellationToken ct)
    {
        return await _db.ExecuteReadAsync(async conn =>
        {
            long? memberId = null;
            long? staffId = null;
            string? fullName = null;

            await using (var p = conn.CreateSql("SELECT Personel_Id, Ad_Soyad FROM Personel WHERE Hesap_Id = @hid;")
                             .Param("@hid", user.Id))
            await using (var r = await p.ExecuteReaderAsync(ct))
            {
                if (await r.ReadAsync(ct))
                {
                    staffId = r.GetInt64(0);
                    fullName = r.GetString(1);
                }
            }

            await using (var u = conn.CreateSql("SELECT Uye_Id, Ad_Soyad FROM Uye WHERE Hesap_Id = @hid;")
                             .Param("@hid", user.Id))
            await using (var r = await u.ExecuteReaderAsync(ct))
            {
                if (await r.ReadAsync(ct))
                {
                    memberId = r.GetInt64(0);
                    fullName ??= r.GetString(1);
                }
            }

            return new AuthUserDto(user.Id, user.UserName ?? string.Empty, user.Email, roles, memberId, staffId, fullName);
        }, ct);
    }
}
