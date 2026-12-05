// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using RafDefteri.Contracts;
using RafDefteri.TestGui.Models;

namespace RafDefteri.TestGui.Services;

public sealed partial class RequestRunnerService : IDisposable
{
    private static readonly JsonSerializerOptions PrettyJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly Dictionary<string, (string Access, string Refresh)> _roleTokenCache = new(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"\{\{([a-zA-Z0-9_.-]+)\}\}")]
    private static partial Regex VarPattern();

    public void ClearRoleTokenCache() => _roleTokenCache.Clear();

    public async Task<(bool Ok, string Message)> ResetTestingDatabaseAsync(string baseUrl, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.PostAsync($"{baseUrl.TrimEnd('/')}/api/v1/testing/reset", null, ct);
            if (resp.IsSuccessStatusCode)
            {
                _roleTokenCache.Clear();
                return (true, "Veritabanı sıfırlandı (temiz demo verisi).");
            }

            var txt = await resp.Content.ReadAsStringAsync(ct);
            return (false, $"Sıfırlanamadı (HTTP {(int)resp.StatusCode}): {txt}");
        }
        catch (Exception ex)
        {
            return (false, $"Sıfırlama hatası: {ex.Message}");
        }
    }

    public async Task<ExecutionResult> ExecuteAsync(
        ApiRequestItem request,
        IDictionary<string, string> variables,
        bool sdkAutoRefreshMode,
        CancellationToken ct = default)
    {
        var modeLabel = sdkAutoRefreshMode ? "SDK" : "Raw HTTP";
        var baseUrl = variables.TryGetValue("baseUrl", out var bu) ? bu.TrimEnd('/') : string.Empty;
        var perRequestUuid = Guid.NewGuid().ToString("D");

        // Resolve role-based automatic authentication BEFORE resolving variables
        string? resolvedToken = null;
        var usedRole = request.AutoAuthRole;

        if (request.AutoAuthRole is "Uye" or "Gorevli" or "Yonetici")
        {
            var tokenPair = await EnsureRoleTokenAsync(baseUrl, request.AutoAuthRole, forceRefresh: false, ct);
            if (tokenPair is not null)
            {
                resolvedToken = tokenPair.Value.Access;
                variables["accessToken"] = tokenPair.Value.Access;
                variables["refreshToken"] = tokenPair.Value.Refresh;
            }
        }
        else if (string.Equals(request.AutoAuthRole, "Manual", StringComparison.OrdinalIgnoreCase))
        {
            resolvedToken = ResolveText(request.BearerToken, variables, perRequestUuid).Trim();
        }
        // "None" => resolvedToken stays null

        var resolvedUrl = ResolveText(request.Url, variables, perRequestUuid).Trim();
        if (!Uri.TryCreate(resolvedUrl, UriKind.Absolute, out _))
        {
            return BuildErrorResult(request, baseUrl, resolvedUrl, modeLabel, usedRole, 0, "Geçersiz URL", $"Geçersiz URL: {resolvedUrl}");
        }

        var resolvedBody = ResolveText(request.BodyJson, variables, perRequestUuid);
        var resolvedHeaders = request.Headers
            .Where(h => h.Enabled && !string.IsNullOrWhiteSpace(h.Name))
            .Select(h => (Name: h.Name.Trim(), Value: ResolveText(h.Value, variables, perRequestUuid)))
            .ToList();

        var sw = Stopwatch.StartNew();
        try
        {
            using var resp = await SendOnceAsync(request.Method, resolvedUrl, resolvedBody, resolvedToken, resolvedHeaders, ct);
            var activeResp = resp;

            // If auto-role token was invalidated (e.g. after password change/reset), re-login once automatically!
            if (activeResp.StatusCode == HttpStatusCode.Unauthorized && request.AutoAuthRole is "Uye" or "Gorevli" or "Yonetici")
            {
                var fresh = await EnsureRoleTokenAsync(baseUrl, request.AutoAuthRole, forceRefresh: true, ct);
                if (fresh is not null)
                {
                    variables["accessToken"] = fresh.Value.Access;
                    variables["refreshToken"] = fresh.Value.Refresh;
                    activeResp.Dispose();
                    activeResp = await SendOnceAsync(request.Method, resolvedUrl, resolvedBody, fresh.Value.Access, resolvedHeaders, ct);
                }
            }
            else if (sdkAutoRefreshMode &&
                     activeResp.StatusCode == HttpStatusCode.Unauthorized &&
                     string.Equals(request.AutoAuthRole, "Manual", StringComparison.OrdinalIgnoreCase) &&
                     variables.TryGetValue("refreshToken", out var rt) && !string.IsNullOrWhiteSpace(rt) &&
                     !string.IsNullOrWhiteSpace(baseUrl))
            {
                if (await TryRefreshAsync(baseUrl, rt, variables, ct))
                {
                    var freshToken = variables.TryGetValue("accessToken", out var at) ? at : null;
                    activeResp.Dispose();
                    activeResp = await SendOnceAsync(request.Method, resolvedUrl, resolvedBody, freshToken, resolvedHeaders, ct);
                }
            }

            sw.Stop();
            var rawBytes = await activeResp.Content.ReadAsByteArrayAsync(ct);
            var rawText = Encoding.UTF8.GetString(rawBytes);

            var headers = new List<ResponseHeaderRow>();
            foreach (var h in activeResp.Headers)
                headers.Add(new ResponseHeaderRow(h.Key, string.Join(", ", h.Value)));
            foreach (var h in activeResp.Content.Headers)
                headers.Add(new ResponseHeaderRow(h.Key, string.Join(", ", h.Value)));

            var isReplay = activeResp.Headers.TryGetValues(ApiHeaders.IdempotentReplay, out var rv) &&
                           rv.Any(v => string.Equals(v, "true", StringComparison.OrdinalIgnoreCase));

            var formatted = FormatJsonOrRaw(rawText);
            var numbered = AddLineNumbers(formatted);
            var captured = CaptureVariablesFromJson(rawText, variables);

            var statusCode = (int)activeResp.StatusCode;
            var statusText = $"{statusCode} {activeResp.ReasonPhrase}";
            if (!ReferenceEquals(activeResp, resp))
                activeResp.Dispose();

            var passed = request.ExpectedStatus.HasValue
                ? statusCode == request.ExpectedStatus.Value
                : statusCode is >= 200 and < 300;

            request.LastStatusCode = statusCode;
            request.LastPassed = passed;
            request.LastStatusBadge = passed ? $"{statusCode} ✓" : $"{statusCode} ✗";
            request.LastDurationMs = sw.ElapsedMilliseconds;

            return new ExecutionResult(
                DateTimeOffset.Now,
                baseUrl,
                request.Name,
                request.Method,
                resolvedUrl,
                modeLabel,
                usedRole,
                statusCode,
                statusText,
                request.ExpectedStatus,
                passed,
                sw.ElapsedMilliseconds,
                rawBytes.Length,
                isReplay,
                formatted,
                numbered,
                headers,
                captured);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return BuildErrorResult(request, baseUrl, resolvedUrl, modeLabel, usedRole, sw.ElapsedMilliseconds, "Bağlantı Hatası", ex.Message);
        }
    }

    private async Task<(string Access, string Refresh)?> EnsureRoleTokenAsync(string baseUrl, string role, bool forceRefresh, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
            return null;

        var cacheKey = $"{baseUrl}|{role}";
        if (!forceRefresh && _roleTokenCache.TryGetValue(cacheKey, out var cached))
            return cached;

        var (user, pass) = role switch
        {
            "Yonetici" => ("admin", "Admin123!"),
            "Gorevli" => ("gorevli", "Gorevli123!"),
            "Uye" => ("uye1", "Uye123!"),
            _ => ("", "")
        };

        if (string.IsNullOrEmpty(user))
            return null;

        try
        {
            using var resp = await _http.PostAsJsonAsync($"{baseUrl}/api/v1/auth/login", new LoginRequest(user, pass), ct);
            if (!resp.IsSuccessStatusCode)
                return null;
            var login = await resp.Content.ReadFromJsonAsync<LoginResponse>(PrettyJson, ct);
            if (login is null)
                return null;

            var pair = (login.AccessToken, login.RefreshToken);
            _roleTokenCache[cacheKey] = pair;
            return pair;
        }
        catch
        {
            return null;
        }
    }

    private static ExecutionResult BuildErrorResult(
        ApiRequestItem request, string baseUrl, string url, string mode, string role, long ms, string statusText, string error)
    {
        request.LastStatusCode = 0;
        request.LastPassed = false;
        request.LastStatusBadge = "ERR ✗";
        request.LastDurationMs = ms;

        var msg = $"Hata:\n{error}";
        return new ExecutionResult(
            DateTimeOffset.Now, baseUrl, request.Name, request.Method, url, mode, role,
            0, statusText, request.ExpectedStatus, false, ms, 0, false,
            msg, AddLineNumbers(msg), [], [], error);
    }

    private static string ResolveText(string? input, IDictionary<string, string> variables, string perRequestUuid)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        return VarPattern().Replace(input, match =>
        {
            var key = match.Groups[1].Value;
            if (string.Equals(key, "uuid", StringComparison.OrdinalIgnoreCase))
                return perRequestUuid;
            return variables.TryGetValue(key, out var val) ? val : match.Value;
        });
    }

    private async Task<HttpResponseMessage> SendOnceAsync(
        string method, string url, string bodyJson, string? bearerToken,
        IReadOnlyList<(string Name, string Value)> headers, CancellationToken ct)
    {
        using var msg = new HttpRequestMessage(new HttpMethod(method), url);
        if (!string.IsNullOrWhiteSpace(bearerToken))
            msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);

        foreach (var (name, value) in headers)
            msg.Headers.TryAddWithoutValidation(name, value);

        if (!string.IsNullOrWhiteSpace(bodyJson) && !string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase))
            msg.Content = new StringContent(bodyJson, Encoding.UTF8, "application/json");

        return await _http.SendAsync(msg, ct);
    }

    private async Task<bool> TryRefreshAsync(string baseUrl, string refreshToken, IDictionary<string, string> vars, CancellationToken ct)
    {
        try
        {
            using var resp = await _http.PostAsJsonAsync($"{baseUrl}/api/v1/auth/refresh", new RefreshRequest(refreshToken), ct);
            if (!resp.IsSuccessStatusCode) return false;
            var data = await resp.Content.ReadFromJsonAsync<RefreshResponse>(PrettyJson, ct);
            if (data is null) return false;
            vars["accessToken"] = data.AccessToken;
            vars["refreshToken"] = data.RefreshToken;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string FormatJsonOrRaw(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "(Boş yanıt)";
        try
        {
            using var doc = JsonDocument.Parse(text);
            return JsonSerializer.Serialize(doc.RootElement, PrettyJson);
        }
        catch
        {
            return text;
        }
    }

    public static string AddLineNumbers(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var width = Math.Max(2, lines.Length.ToString().Length);
        var sb = new StringBuilder(text.Length + lines.Length * (width + 4));
        for (var i = 0; i < lines.Length; i++)
        {
            sb.Append((i + 1).ToString().PadLeft(width));
            sb.Append(" │ ");
            sb.AppendLine(lines[i]);
        }
        return sb.ToString().TrimEnd('\r', '\n');
    }

    private static IReadOnlyList<string> CaptureVariablesFromJson(string rawJson, IDictionary<string, string> vars)
    {
        var captured = new List<string>();
        if (string.IsNullOrWhiteSpace(rawJson)) return captured;

        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return captured;

            var root = doc.RootElement;
            TryCaptureString(root, "accessToken", "accessToken", vars, captured);
            TryCaptureString(root, "refreshToken", "refreshToken", vars, captured);
            TryCaptureScalar(root, "oduncId", "lastLoanId", vars, captured);
            TryCaptureScalar(root, "borcId", "lastDebtId", vars, captured);
            TryCaptureScalar(root, "kitapId", "lastBookId", vars, captured);
            TryCaptureScalar(root, "yazarId", "lastAuthorId", vars, captured);
            TryCaptureScalar(root, "uyeId", "lastMemberId", vars, captured);
            TryCaptureScalar(root, "nushaId", "lastCopyId", vars, captured);
            TryCaptureScalar(root, "personelId", "lastStaffId", vars, captured);
            TryCaptureScalar(root, "ihtarId", "lastWarningId", vars, captured);
            if (root.TryGetProperty("ihtar", out var nestedWarn) && nestedWarn.ValueKind == JsonValueKind.Object)
                TryCaptureScalar(nestedWarn, "ihtarId", "lastWarningId", vars, captured);
        }
        catch
        {
            // Ignore non-JSON.
        }

        return captured;
    }

    private static void TryCaptureString(JsonElement root, string prop, string varName, IDictionary<string, string> vars, List<string> captured)
    {
        if (root.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String)
        {
            var val = el.GetString();
            if (!string.IsNullOrWhiteSpace(val))
            {
                vars[varName] = val;
                captured.Add(varName);
            }
        }
    }

    private static void TryCaptureScalar(JsonElement root, string prop, string varName, IDictionary<string, string> vars, List<string> captured)
    {
        if (root.TryGetProperty(prop, out var el) && el.ValueKind is JsonValueKind.Number or JsonValueKind.String)
        {
            var val = el.ToString();
            if (!string.IsNullOrWhiteSpace(val))
            {
                vars[varName] = val;
                captured.Add(varName);
            }
        }
    }

    public void Dispose() => _http.Dispose();
}
