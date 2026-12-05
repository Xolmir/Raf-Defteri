namespace RafDefteri.Contracts;

public sealed record LoginRequest(
    string UserNameOrEmail,
    string Password);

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
