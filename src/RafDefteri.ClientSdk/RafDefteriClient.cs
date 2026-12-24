// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using RafDefteri.Contracts;

namespace RafDefteri.ClientSdk;

public sealed class RafDefteriClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private string? _accessToken;
    private string? _refreshToken;

    public AuthUserDto? CurrentUser { get; private set; }
    public bool IsAuthenticated => !string.IsNullOrEmpty(_accessToken);
    public event Action<string?, string?>? TokensUpdated;

    public (string? AccessToken, string? RefreshToken) GetTokens() => (_accessToken, _refreshToken);

    public RafDefteriClient(string baseUrl)
        : this(new HttpClient { BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/") }, ownsHttpClient: true)
    {
    }

    public RafDefteriClient(HttpClient httpClient, bool ownsHttpClient = false)
    {
        _http = httpClient;
        _ownsHttpClient = ownsHttpClient;
    }

    public void SetTokens(string? accessToken, string? refreshToken)
    {
        _accessToken = accessToken;
        _refreshToken = refreshToken;
        TokensUpdated?.Invoke(_accessToken, _refreshToken);
    }

    public void ClearSession()
    {
        _accessToken = null;
        _refreshToken = null;
        CurrentUser = null;
    }

    // ==================== SYSTEM & HEALTH ====================

    public Task<HealthDto> GetHealthAsync(CancellationToken ct = default) =>
        SendAsync<HealthDto>(HttpMethod.Get, "api/v1/health", null, null, allowRefresh: false, ct);

    public Task<DashboardSummaryDto> GetDashboardSummaryAsync(CancellationToken ct = default) =>
        SendAsync<DashboardSummaryDto>(HttpMethod.Get, "api/v1/dashboard/summary", null, null, true, ct);

    public Task<BackupResultDto> CreateBackupAsync(CancellationToken ct = default) =>
        SendAsync<BackupResultDto>(HttpMethod.Post, "api/v1/admin/backup", null, null, true, ct);

    public Task<IReadOnlyList<BackupResultDto>> GetBackupsAsync(CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<BackupResultDto>>(HttpMethod.Get, "api/v1/admin/backups", null, null, true, ct);

    public Task<BackupRestoreResultDto> RestoreBackupAsync(string fileName, CancellationToken ct = default) =>
        SendAsync<BackupRestoreResultDto>(HttpMethod.Post, $"api/v1/admin/backups/{Uri.EscapeDataString(fileName)}/restore", null, null, true, ct);

    public async Task<byte[]> DownloadBackupAsync(string fileName, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"api/v1/admin/backups/{Uri.EscapeDataString(fileName)}");
        if (!string.IsNullOrEmpty(_accessToken))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        using var res = await _http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
            throw new RafDefteriApiException((int)res.StatusCode, ErrorCodes.NotFound, "Yedek dosyası indirilemedi.");
        return await res.Content.ReadAsByteArrayAsync(ct);
    }

    // ==================== AUTH ====================

    public Task<LoginResponse> LoginAsync(string userNameOrEmail, string password, CancellationToken ct = default) =>
        LoginAsync(userNameOrEmail, password, null, null, ct);

    public async Task<LoginResponse> LoginAsync(
        string userNameOrEmail,
        string password,
        string? twoFactorCode,
        string? recoveryCode = null,
        CancellationToken ct = default)
    {
        var res = await SendAsync<LoginResponse>(
            HttpMethod.Post, "api/v1/auth/login",
            new LoginRequest(userNameOrEmail, password, twoFactorCode, recoveryCode), null, allowRefresh: false, ct);
        _accessToken = res.AccessToken;
        _refreshToken = res.RefreshToken;
        CurrentUser = res.User;
        TokensUpdated?.Invoke(_accessToken, _refreshToken);
        return res;
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        try
        {
            await SendNoContentAsync(HttpMethod.Post, "api/v1/auth/logout", null, null, allowRefresh: false, ct);
        }
        finally
        {
            ClearSession();
        }
    }

    public Task ChangePasswordAsync(string currentPassword, string newPassword, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, "api/v1/auth/change-password", new ChangePasswordRequest(currentPassword, newPassword), null, true, ct);

    public async Task<AuthUserDto> GetMeAuthAsync(CancellationToken ct = default)
    {
        var me = await SendAsync<AuthUserDto>(HttpMethod.Get, "api/v1/auth/me", null, null, true, ct);
        CurrentUser = me;
        return me;
    }

    public Task<TwoFactorStatusDto> GetTwoFactorStatusAsync(CancellationToken ct = default) =>
        SendAsync<TwoFactorStatusDto>(HttpMethod.Get, "api/v1/auth/2fa/status", null, null, true, ct);

    public async Task<TwoFactorSetupDto> SetupTwoFactorAsync(CancellationToken ct = default)
    {
        var res = await SendAsync<TwoFactorSetupDto>(HttpMethod.Post, "api/v1/auth/2fa/setup", null, null, true, ct);
        if (!string.IsNullOrEmpty(res.AccessToken) && !string.IsNullOrEmpty(res.RefreshToken))
            SetTokens(res.AccessToken, res.RefreshToken);
        return res;
    }

    public async Task<RecoveryCodesResponse> EnableTwoFactorAsync(string code, CancellationToken ct = default)
    {
        var res = await SendAsync<RecoveryCodesResponse>(HttpMethod.Post, "api/v1/auth/2fa/enable", new EnableTwoFactorRequest(code), null, true, ct);
        if (!string.IsNullOrEmpty(res.AccessToken) && !string.IsNullOrEmpty(res.RefreshToken))
            SetTokens(res.AccessToken, res.RefreshToken);
        return res;
    }

    public async Task DisableTwoFactorAsync(string currentPassword, CancellationToken ct = default)
    {
        var res = await SendAsync<RefreshResponse>(HttpMethod.Post, "api/v1/auth/2fa/disable", new DisableTwoFactorRequest(currentPassword), null, true, ct);
        SetTokens(res.AccessToken, res.RefreshToken);
    }

    public async Task<RecoveryCodesResponse> RegenerateRecoveryCodesAsync(CancellationToken ct = default)
    {
        var res = await SendAsync<RecoveryCodesResponse>(HttpMethod.Post, "api/v1/auth/2fa/recovery-codes", null, null, true, ct);
        if (!string.IsNullOrEmpty(res.AccessToken) && !string.IsNullOrEmpty(res.RefreshToken))
            SetTokens(res.AccessToken, res.RefreshToken);
        return res;
    }

    // ==================== CATALOG ====================

    public Task<PagedResult<BookSummaryDto>> GetBooksAsync(
        string? q = null, string? konu = null, long? authorId = null, bool? aktif = null, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        var url = BuildQuery("api/v1/books",
            ("q", q), ("konu", konu), ("authorId", authorId?.ToString()), ("aktif", aktif?.ToString()),
            ("page", page.ToString()), ("pageSize", pageSize.ToString()));
        return SendAsync<PagedResult<BookSummaryDto>>(HttpMethod.Get, url, null, null, true, ct);
    }

    public Task<BookDetailDto> GetBookAsync(long bookId, CancellationToken ct = default) =>
        SendAsync<BookDetailDto>(HttpMethod.Get, $"api/v1/books/{bookId}", null, null, true, ct);

    public Task<BookDetailDto> CreateBookAsync(CreateBookRequest req, CancellationToken ct = default) =>
        SendAsync<BookDetailDto>(HttpMethod.Post, "api/v1/books", req, null, true, ct);

    public Task<BookDetailDto> UpdateBookAsync(long bookId, UpdateBookRequest req, CancellationToken ct = default) =>
        SendAsync<BookDetailDto>(HttpMethod.Put, $"api/v1/books/{bookId}", req, null, true, ct);

    public Task<BookDetailDto> SetBookSummaryAsync(long bookId, SetBookSummaryRequest req, CancellationToken ct = default) =>
        SendAsync<BookDetailDto>(HttpMethod.Put, $"api/v1/books/{bookId}/summary", req, null, true, ct);

    public Task SetBookAvailabilityAsync(long bookId, SetBookAvailabilityRequest req, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Put, $"api/v1/books/{bookId}/availability", req, null, true, ct);

    public Task<IReadOnlyList<CopyStatusDto>> GetBookCopiesAsync(long bookId, CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<CopyStatusDto>>(HttpMethod.Get, $"api/v1/books/{bookId}/copies", null, null, true, ct);

    public Task<CopyStatusDto> CreateCopyAsync(long bookId, CreateCopyRequest req, CancellationToken ct = default) =>
        SendAsync<CopyStatusDto>(HttpMethod.Post, $"api/v1/books/{bookId}/copies", req, null, true, ct);

    public Task<CopyStatusDto> UpdateCopyAsync(long copyId, UpdateCopyRequest req, CancellationToken ct = default) =>
        SendAsync<CopyStatusDto>(HttpMethod.Put, $"api/v1/copies/{copyId}", req, null, true, ct);

    public Task<CopyLookupDto> LookupCopyByBarcodeAsync(string barkod, CancellationToken ct = default) =>
        SendAsync<CopyLookupDto>(HttpMethod.Get, $"api/v1/copies/by-barcode/{Uri.EscapeDataString(barkod)}", null, null, true, ct);

    public Task<PagedResult<AuthorDto>> GetAuthorsAsync(string? q = null, bool? aktif = null, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        var url = BuildQuery("api/v1/authors", ("q", q), ("aktif", aktif?.ToString()), ("page", page.ToString()), ("pageSize", pageSize.ToString()));
        return SendAsync<PagedResult<AuthorDto>>(HttpMethod.Get, url, null, null, true, ct);
    }

    public Task<AuthorDetailDto> GetAuthorAsync(long authorId, CancellationToken ct = default) =>
        SendAsync<AuthorDetailDto>(HttpMethod.Get, $"api/v1/authors/{authorId}", null, null, true, ct);

    public Task<AuthorDto> CreateAuthorAsync(CreateAuthorRequest req, CancellationToken ct = default) =>
        SendAsync<AuthorDto>(HttpMethod.Post, "api/v1/authors", req, null, true, ct);

    public Task<AuthorDto> UpdateAuthorAsync(long authorId, UpdateAuthorRequest req, CancellationToken ct = default) =>
        SendAsync<AuthorDto>(HttpMethod.Put, $"api/v1/authors/{authorId}", req, null, true, ct);

    // ==================== MEMBER SELF-SERVICE ====================

    public Task<MyProfileDto> GetMyProfileAsync(CancellationToken ct = default) =>
        SendAsync<MyProfileDto>(HttpMethod.Get, "api/v1/me", null, null, true, ct);

    public Task<PagedResult<MemberLoanDto>> GetMyLoansAsync(string? status = null, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        var url = BuildQuery("api/v1/me/loans", ("status", status), ("page", page.ToString()), ("pageSize", pageSize.ToString()));
        return SendAsync<PagedResult<MemberLoanDto>>(HttpMethod.Get, url, null, null, true, ct);
    }

    public Task<MyDebtsDto> GetMyDebtsAsync(bool onlyUnpaid = false, CancellationToken ct = default) =>
        SendAsync<MyDebtsDto>(HttpMethod.Get, $"api/v1/me/debts?onlyUnpaid={onlyUnpaid.ToString().ToLowerInvariant()}", null, null, true, ct);

    public Task<IReadOnlyList<WarningDto>> GetMyWarningsAsync(bool onlyActive = true, CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<WarningDto>>(HttpMethod.Get, $"api/v1/me/warnings?onlyActive={onlyActive.ToString().ToLowerInvariant()}", null, null, true, ct);

    public Task<IReadOnlyList<MemberNotificationDto>> GetMyNotificationsAsync(CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<MemberNotificationDto>>(HttpMethod.Get, "api/v1/me/notifications", null, null, true, ct);

    // ==================== MEMBERS ====================

    public Task<PagedResult<MemberSummaryDto>> GetMembersAsync(
        string? q = null, string? durum = null, long? uyeTuruId = null, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        var url = BuildQuery("api/v1/members",
            ("q", q), ("durum", durum), ("uyeTuruId", uyeTuruId?.ToString()), ("page", page.ToString()), ("pageSize", pageSize.ToString()));
        return SendAsync<PagedResult<MemberSummaryDto>>(HttpMethod.Get, url, null, null, true, ct);
    }

    public Task<MemberDetailDto> GetMemberAsync(long memberId, CancellationToken ct = default) =>
        SendAsync<MemberDetailDto>(HttpMethod.Get, $"api/v1/members/{memberId}", null, null, true, ct);

    public Task<MemberDetailDto> GetMemberByCardAsync(string cardNumber, CancellationToken ct = default) =>
        SendAsync<MemberDetailDto>(HttpMethod.Get, $"api/v1/members/by-card/{Uri.EscapeDataString(cardNumber)}", null, null, true, ct);

    public Task<MemberDetailDto> CreateMemberAsync(CreateMemberRequest req, CancellationToken ct = default) =>
        SendAsync<MemberDetailDto>(HttpMethod.Post, "api/v1/members", req, null, true, ct);

    public Task<MemberDetailDto> UpdateMemberAsync(long memberId, UpdateMemberRequest req, CancellationToken ct = default) =>
        SendAsync<MemberDetailDto>(HttpMethod.Put, $"api/v1/members/{memberId}", req, null, true, ct);

    public Task<LinkMemberAccountResponse> LinkMemberAccountAsync(long memberId, LinkMemberAccountRequest req, CancellationToken ct = default) =>
        SendAsync<LinkMemberAccountResponse>(HttpMethod.Post, $"api/v1/members/{memberId}/account", req, null, true, ct);

    public Task ResetMemberPasswordAsync(long memberId, string newPassword, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, $"api/v1/members/{memberId}/reset-password", new ResetPasswordRequest(newPassword), null, true, ct);

    // ==================== LOANS ====================

    public Task<PagedResult<LoanListItemDto>> GetLoansAsync(
        string? status = null, string? cardNumber = null, string? barcode = null, long? memberId = null, int page = 1, int pageSize = 20, CancellationToken ct = default, string? q = null, string? konu = null)
    {
        var url = BuildQuery("api/v1/loans",
            ("status", status), ("cardNumber", cardNumber), ("barcode", barcode), ("memberId", memberId?.ToString()), ("q", q), ("konu", konu),
            ("page", page.ToString()), ("pageSize", pageSize.ToString()));
        return SendAsync<PagedResult<LoanListItemDto>>(HttpMethod.Get, url, null, null, true, ct);
    }

    public Task<LoanListItemDto> GetLoanAsync(long loanId, CancellationToken ct = default) =>
        SendAsync<LoanListItemDto>(HttpMethod.Get, $"api/v1/loans/{loanId}", null, null, true, ct);

    public Task<IReadOnlyList<LostLoanDto>> GetLostCandidatesAsync(CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<LostLoanDto>>(HttpMethod.Get, "api/v1/loans/lost-candidates", null, null, true, ct);

    public Task<MarkOverdueLostResultDto> MarkLostAsync(MarkLostRequest req, CancellationToken ct = default) =>
        SendAsync<MarkOverdueLostResultDto>(HttpMethod.Post, "api/v1/loans/mark-lost", req, null, true, ct);

    public Task<IdempotentResponse<LoanCreatedDto>> CreateLoanAsync(CreateLoanRequest req, CancellationToken ct = default) =>
        SendIdempotentAsync<LoanCreatedDto>(HttpMethod.Post, "api/v1/loans", req, null, ct);

    public Task<IdempotentResponse<LoanReturnResultDto>> ReturnLoanAsync(
        long loanId, ReturnLoanRequest? req = null, string? idempotencyKey = null, CancellationToken ct = default) =>
        SendIdempotentAsync<LoanReturnResultDto>(HttpMethod.Put, $"api/v1/loans/{loanId}/return", req ?? new ReturnLoanRequest(), idempotencyKey, ct);

    public Task<IdempotentResponse<LoanReturnResultDto>> ReturnByBarcodeAsync(
        ReturnByBarcodeRequest req, string? idempotencyKey = null, CancellationToken ct = default) =>
        SendIdempotentAsync<LoanReturnResultDto>(HttpMethod.Post, "api/v1/loans/return-by-barcode", req, idempotencyKey, ct);

    public Task<MarkOverdueLostResultDto> MarkOverdueLostAsync(CancellationToken ct = default) =>
        SendAsync<MarkOverdueLostResultDto>(HttpMethod.Post, "api/v1/loans/mark-overdue-lost", null, null, true, ct);

    // ==================== DEBTS & WARNINGS ====================

    public Task<PagedResult<DebtDetailDto>> GetDebtsAsync(
        long? memberId = null, string? cardNumber = null, bool onlyUnpaid = true, int page = 1, int pageSize = 20, CancellationToken ct = default, string? q = null)
    {
        var url = BuildQuery("api/v1/debts",
            ("memberId", memberId?.ToString()), ("cardNumber", cardNumber), ("onlyUnpaid", onlyUnpaid.ToString().ToLowerInvariant()),
            ("q", q), ("page", page.ToString()), ("pageSize", pageSize.ToString()));
        return SendAsync<PagedResult<DebtDetailDto>>(HttpMethod.Get, url, null, null, true, ct);
    }

    public Task<DebtDetailDto> GetDebtAsync(long debtId, CancellationToken ct = default) =>
        SendAsync<DebtDetailDto>(HttpMethod.Get, $"api/v1/debts/{debtId}", null, null, true, ct);

    public Task<IdempotentResponse<DebtPaymentResultDto>> CreateDebtPaymentAsync(
        long debtId, CreateDebtPaymentRequest req, CancellationToken ct = default) =>
        SendIdempotentAsync<DebtPaymentResultDto>(HttpMethod.Post, $"api/v1/debts/{debtId}/payments", req, null, ct);

    public Task<PagedResult<WarningDto>> GetWarningsAsync(
        long? memberId = null, string? tur = null, bool onlyActive = true, int page = 1, int pageSize = 20, CancellationToken ct = default,
        string? q = null, string? sort = null)
    {
        var url = BuildQuery("api/v1/warnings", ("q", q), ("sort", sort),
            ("memberId", memberId?.ToString()), ("tur", tur), ("onlyActive", onlyActive.ToString().ToLowerInvariant()),
            ("page", page.ToString()), ("pageSize", pageSize.ToString()));
        return SendAsync<PagedResult<WarningDto>>(HttpMethod.Get, url, null, null, true, ct);
    }

    public Task<WarningDto> GetWarningAsync(long warningId, CancellationToken ct = default) =>
        SendAsync<WarningDto>(HttpMethod.Get, $"api/v1/warnings/{warningId}", null, null, true, ct);

    public Task<WarningCreatedDto> CreateWarningAsync(CreateWarningRequest req, CancellationToken ct = default) =>
        SendAsync<WarningCreatedDto>(HttpMethod.Post, "api/v1/warnings", req, null, true, ct);

    public Task<WarningDto> DeactivateWarningAsync(long warningId, DeactivateWarningRequest? req = null, CancellationToken ct = default) =>
        SendAsync<WarningDto>(HttpMethod.Put, $"api/v1/warnings/{warningId}/deactivate", req ?? new DeactivateWarningRequest(), null, true, ct);

    // ==================== ADMIN ====================

    public Task<IReadOnlyList<MemberTypeWithRuleDto>> GetMemberTypesAsync(CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<MemberTypeWithRuleDto>>(HttpMethod.Get, "api/v1/member-types", null, null, true, ct);

    public Task<MemberTypeWithRuleDto> CreateMemberTypeAsync(CreateMemberTypeRequest req, CancellationToken ct = default) =>
        SendAsync<MemberTypeWithRuleDto>(HttpMethod.Post, "api/v1/member-types", req, null, true, ct);

    public Task<RuleDto> UpdateRuleAsync(long memberTypeId, UpdateRuleRequest req, CancellationToken ct = default) =>
        SendAsync<RuleDto>(HttpMethod.Put, $"api/v1/member-types/{memberTypeId}/rule", req, null, true, ct);

    public Task<IReadOnlyList<StaffDto>> GetStaffAsync(bool? aktif = null, CancellationToken ct = default)
    {
        var url = BuildQuery("api/v1/staff", ("aktif", aktif?.ToString()));
        return SendAsync<IReadOnlyList<StaffDto>>(HttpMethod.Get, url, null, null, true, ct);
    }

    public Task<StaffDto> CreateStaffAsync(CreateStaffRequest req, CancellationToken ct = default) =>
        SendAsync<StaffDto>(HttpMethod.Post, "api/v1/staff", req, null, true, ct);

    public Task<StaffDto> UpdateStaffAsync(long staffId, UpdateStaffRequest req, CancellationToken ct = default) =>
        SendAsync<StaffDto>(HttpMethod.Put, $"api/v1/staff/{staffId}", req, null, true, ct);

    public Task ResetStaffPasswordAsync(long staffId, string newPassword, CancellationToken ct = default) =>
        SendNoContentAsync(HttpMethod.Post, $"api/v1/staff/{staffId}/reset-password", new ResetPasswordRequest(newPassword), null, true, ct);

    public Task<PagedResult<AuditLogDto>> GetAuditLogsAsync(
        string? varlik = null, string? varlikId = null, string? islem = null, long? fromUnix = null, long? toUnix = null,
        int page = 1, int pageSize = 20, CancellationToken ct = default, string? search = null)
    {
        var url = BuildQuery("api/v1/audit-logs",
            ("varlik", varlik), ("varlikId", varlikId), ("islem", islem),
            ("fromUnix", fromUnix?.ToString()), ("toUnix", toUnix?.ToString()), ("search", search),
            ("page", page.ToString()), ("pageSize", pageSize.ToString()));
        return SendAsync<PagedResult<AuditLogDto>>(HttpMethod.Get, url, null, null, true, ct);
    }

    // ==================== HTTP CORE WITH SINGLE-FLIGHT REFRESH ====================

    private async Task<T> SendAsync<T>(HttpMethod method, string relativeUrl, object? body, string? idempotencyKey, bool allowRefresh, CancellationToken ct)
    {
        using var response = await SendCoreAsync(method, relativeUrl, body, idempotencyKey, allowRefresh, ct);
        var data = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
        return data ?? throw new InvalidOperationException("Sunucudan boş yanıt döndü.");
    }

    private async Task<IdempotentResponse<T>> SendIdempotentAsync<T>(HttpMethod method, string relativeUrl, object? body, string? idempotencyKey, CancellationToken ct)
    {
        using var response = await SendCoreAsync(method, relativeUrl, body, idempotencyKey, allowRefresh: true, ct);
        var data = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct)
                   ?? throw new InvalidOperationException("Sunucudan boş yanıt döndü.");
        var isReplay = response.Headers.TryGetValues(ApiHeaders.IdempotentReplay, out var vals) &&
                       vals.Any(v => string.Equals(v, "true", StringComparison.OrdinalIgnoreCase));
        return new IdempotentResponse<T>(data, isReplay);
    }

    private async Task SendNoContentAsync(HttpMethod method, string relativeUrl, object? body, string? idempotencyKey, bool allowRefresh, CancellationToken ct)
    {
        using var _ = await SendCoreAsync(method, relativeUrl, body, idempotencyKey, allowRefresh, ct);
    }

    private async Task<HttpResponseMessage> SendCoreAsync(HttpMethod method, string relativeUrl, object? body, string? idempotencyKey, bool allowRefresh, CancellationToken ct)
    {
        var usedAccessToken = _accessToken;
        var response = await ExecuteHttpAsync(method, relativeUrl, body, idempotencyKey, usedAccessToken, ct);

        if (response.StatusCode == HttpStatusCode.Unauthorized && allowRefresh && !string.IsNullOrEmpty(_refreshToken))
        {
            if (await TryRefreshSingleFlightAsync(usedAccessToken, ct))
            {
                response.Dispose();
                response = await ExecuteHttpAsync(method, relativeUrl, body, idempotencyKey, _accessToken, ct);
            }
        }

        if (!response.IsSuccessStatusCode)
        {
            ApiProblemDetails? problem = null;
            try
            {
                problem = await response.Content.ReadFromJsonAsync<ApiProblemDetails>(JsonOptions, ct);
            }
            catch
            {
                // Non-ProblemDetails error response.
            }

            var status = (int)response.StatusCode;
            var code = problem?.ErrorCode ?? $"HTTP_{status}";
            var message = problem?.Detail ?? problem?.Title ?? $"İstek başarısız oldu (HTTP {status}).";
            response.Dispose();
            throw new RafDefteriApiException(status, code, message, problem);
        }

        return response;
    }

    private async Task<HttpResponseMessage> ExecuteHttpAsync(
        HttpMethod method, string relativeUrl, object? body, string? idempotencyKey, string? accessToken, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(method, relativeUrl);
        if (!string.IsNullOrEmpty(accessToken))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
            req.Headers.TryAddWithoutValidation(ApiHeaders.IdempotencyKey, idempotencyKey);
        if (body is not null)
            req.Content = JsonContent.Create(body, options: JsonOptions);

        try
        {
            return await _http.SendAsync(req, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new ServerUnreachableException("Sunucuya erişilemiyor. Bağlantıyı kontrol edin.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ServerUnreachableException("Sunucu isteği zaman aşımına uğradı.", ex);
        }
    }

    private async Task<bool> TryRefreshSingleFlightAsync(string? failedToken, CancellationToken ct)
    {
        await _refreshLock.WaitAsync(ct);
        try
        {
            // Another concurrent request may have already refreshed the token.
            if (!string.Equals(_accessToken, failedToken, StringComparison.Ordinal) && !string.IsNullOrEmpty(_accessToken))
                return true;

            if (string.IsNullOrEmpty(_refreshToken))
                return false;

            using var resp = await ExecuteHttpAsync(HttpMethod.Post, "api/v1/auth/refresh", new RefreshRequest(_refreshToken), null, null, ct);
            if (!resp.IsSuccessStatusCode)
            {
                ClearSession();
                return false;
            }

            var refreshed = await resp.Content.ReadFromJsonAsync<RefreshResponse>(JsonOptions, ct);
            if (refreshed is null)
                return false;

            _accessToken = refreshed.AccessToken;
            _refreshToken = refreshed.RefreshToken;
            TokensUpdated?.Invoke(_accessToken, _refreshToken);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private static string BuildQuery(string path, params (string Key, string? Value)[] query)
    {
        var pairs = query
            .Where(kv => !string.IsNullOrWhiteSpace(kv.Value))
            .Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value!)}")
            .ToList();
        return pairs.Count == 0 ? path : $"{path}?{string.Join("&", pairs)}";
    }

    public void Dispose()
    {
        _refreshLock.Dispose();
        if (_ownsHttpClient)
            _http.Dispose();
    }
}
