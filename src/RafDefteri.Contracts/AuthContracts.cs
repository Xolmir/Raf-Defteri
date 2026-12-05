// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

namespace RafDefteri.Contracts;

public sealed record LoginRequest(
    string UserNameOrEmail,
    string Password,
    string? TwoFactorCode = null,
    string? RecoveryCode = null);

public sealed record RefreshRequest(
    string RefreshToken);

public sealed record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword);

public sealed record ResetPasswordRequest(
    string NewPassword);

public sealed record AuthUserDto(
    string AccountId,
    string UserName,
    string? Email,
    IReadOnlyList<string> Roles,
    long? MemberId,
    long? StaffId,
    string? FullName);

public sealed record LoginResponse(
    string TokenType,
    string AccessToken,
    long ExpiresIn,
    string RefreshToken,
    AuthUserDto User);

public sealed record RefreshResponse(
    string TokenType,
    string AccessToken,
    long ExpiresIn,
    string RefreshToken);

public sealed record TwoFactorStatusDto(
    bool Enabled,
    int RecoveryCodesLeft);

public sealed record TwoFactorSetupDto(
    bool Enabled,
    string SharedKey,
    string FormattedSharedKey,
    string AuthenticatorUri,
    string? AccessToken = null,
    string? RefreshToken = null);

public sealed record EnableTwoFactorRequest(
    string Code);

public sealed record DisableTwoFactorRequest(
    string CurrentPassword);

public sealed record RecoveryCodesResponse(
    IReadOnlyList<string> RecoveryCodes,
    string? AccessToken = null,
    string? RefreshToken = null);
