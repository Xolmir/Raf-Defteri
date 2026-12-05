// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

namespace RafDefteri.Contracts;

public static class Roles
{
    public const string Uye = "Uye";
    public const string Gorevli = "Gorevli";
    public const string Yonetici = "Yonetici";
}

public static class MemberStatuses
{
    public const string Aktif = "aktif";
    public const string Pasif = "pasif";
    public const string Yasakli = "yasakli";

    public static bool IsValid(string? value) =>
        value is Aktif or Pasif or Yasakli;
}

public static class PhysicalStates
{
    public const string Kullanilabilir = "kullanilabilir";
    public const string Kayip = "kayip";
    public const string Hasarli = "hasarli";
    public const string Pasif = "pasif";

    public static bool IsValid(string? value) =>
        value is Kullanilabilir or Kayip or Hasarli or Pasif;

    public static bool IsValidForReturn(string? value) =>
        value is Kullanilabilir or Hasarli;
}

public static class CopyStatuses
{
    public const string Rafta = "rafta";
    public const string Oduncte = "oduncte";
    public const string Kayip = "kayip";
    public const string Hasarli = "hasarli";
    public const string Pasif = "pasif";
}

public static class WarningTypes
{
    public const string Hasar = "hasar";
    public const string Gecikme = "gecikme";
    public const string Kayip = "kayip";
    public const string Diger = "diger";

    public static bool IsValid(string? value) =>
        value is Hasar or Gecikme or Kayip or Diger;
}

public static class ErrorCodes
{
    public const string ValidationError = "VALIDATION_ERROR";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string NotFound = "NOT_FOUND";
    public const string CopyUnavailable = "COPY_UNAVAILABLE";
    public const string BookInactive = "BOOK_INACTIVE";
    public const string MemberNotActive = "MEMBER_NOT_ACTIVE";
    public const string RuleNotApproved = "RULE_NOT_APPROVED";
    public const string MaxLoansReached = "MAX_LOANS_REACHED";
    public const string MaxWarningsReached = "MAX_WARNINGS_REACHED";
    public const string DebtLimitExceeded = "DEBT_LIMIT_EXCEEDED";
    public const string RequestIdConflict = "REQUEST_ID_CONFLICT";
    public const string LoanAlreadyReturned = "LOAN_ALREADY_RETURNED";
    public const string PaymentExceedsDebt = "PAYMENT_EXCEEDS_DEBT";
    public const string AccountAlreadyLinked = "ACCOUNT_ALREADY_LINKED";
    public const string LastAdminRequired = "LAST_ADMIN_REQUIRED";
    public const string DuplicateValue = "DUPLICATE_VALUE";
    public const string DatabaseBusy = "DATABASE_BUSY";
    public const string TwoFactorRequired = "TWO_FACTOR_REQUIRED";
    public const string InvalidTwoFactorCode = "INVALID_TWO_FACTOR_CODE";
}

public static class ApiHeaders
{
    public const string IdempotencyKey = "Idempotency-Key";
    public const string IdempotentReplay = "X-Idempotent-Replay";
}

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record ApiProblemDetails(
    string Type,
    string Title,
    int Status,
    string Detail,
    string ErrorCode,
    IReadOnlyDictionary<string, string[]>? Errors = null);

public sealed record HealthDto(
    string Status,
    string ApiVersion,
    string Instance,
    string Environment,
    string TimeZone,
    DateTimeOffset ServerTimeUtc,
    string TodayIstanbul);

public sealed record DashboardSummaryDto(
    int TotalBooks,
    int ActiveBooks,
    int TotalCopies,
    int AvailableCopies,
    int ActiveLoans,
    int OverdueLoans,
    int LostCopies,
    int ActiveMembers,
    int BannedMembers,
    long UnpaidDebtTotalKurus,
    int ActiveWarnings);

public sealed record BackupResultDto(
    string FileName,
    long SizeBytes,
    long CreatedAtUnix);

public sealed record BackupRestoreResultDto(
    string RestoredFileName,
    string SafetyBackupFileName,
    long RestoredAtUnix);
