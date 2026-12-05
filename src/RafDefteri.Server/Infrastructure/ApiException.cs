// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RafDefteri.Contracts;

namespace RafDefteri.Server.Infrastructure;

public sealed class ApiException : Exception
{
    public int StatusCode { get; }
    public string ErrorCode { get; }
    public string Title { get; }
    public IReadOnlyDictionary<string, string[]>? Errors { get; }

    public ApiException(
        int statusCode,
        string errorCode,
        string title,
        string detail,
        IReadOnlyDictionary<string, string[]>? errors = null)
        : base(detail)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        Title = title;
        Errors = errors;
    }

    public static ApiException Validation(string detail, IReadOnlyDictionary<string, string[]>? errors = null) =>
        new(StatusCodes.Status400BadRequest, ErrorCodes.ValidationError, "Geçersiz istek", detail, errors);

    public static ApiException ValidationField(string field, string message) =>
        Validation("Bir veya daha fazla alan geçersiz.", new Dictionary<string, string[]> { [field] = [message] });

    public static ApiException Unauthorized(string detail = "Kimlik doğrulama gerekli veya geçersiz.") =>
        new(StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized, "Yetkisiz erişim", detail);

    public static ApiException Forbidden(string detail = "Bu işlem için yetkiniz bulunmuyor.") =>
        new(StatusCodes.Status403Forbidden, ErrorCodes.Forbidden, "Erişim reddedildi", detail);

    public static ApiException NotFound(string detail) =>
        new(StatusCodes.Status404NotFound, ErrorCodes.NotFound, "Kayıt bulunamadı", detail);

    public static ApiException Conflict(string errorCode, string title, string detail) =>
        new(StatusCodes.Status409Conflict, errorCode, title, detail);

    public static ApiException DatabaseBusy() =>
        new(StatusCodes.Status503ServiceUnavailable, ErrorCodes.DatabaseBusy, "Veritabanı meşgul",
            "Veritabanı yazma kilidi zaman aşımına uğradı. Lütfen isteği tekrar deneyin.");
}

public static class ProblemDetailsHelper
{
    public static ApiProblemDetails Create(
        int status,
        string errorCode,
        string title,
        string detail,
        IReadOnlyDictionary<string, string[]>? errors = null) =>
        new(
            Type: $"https://rafdefteri.local/errors/{errorCode}",
            Title: title,
            Status: status,
            Detail: detail,
            ErrorCode: errorCode,
            Errors: status == StatusCodes.Status400BadRequest ? errors : null);

    private static readonly JsonSerializerOptions ProblemJsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static async Task WriteProblemAsync(HttpContext ctx, ApiProblemDetails problem)
    {
        ctx.Response.StatusCode = problem.Status;
        ctx.Response.ContentType = "application/problem+json; charset=utf-8";
        await ctx.Response.WriteAsJsonAsync(problem, ProblemJsonOptions);
    }

    public static ApiException TranslateSqliteException(SqliteException ex)
    {
        if (ex.SqliteErrorCode is 5 or 6) // SQLITE_BUSY / SQLITE_LOCKED
            return ApiException.DatabaseBusy();

        if (ex.SqliteErrorCode == 19) // SQLITE_CONSTRAINT
        {
            var msg = ex.Message ?? string.Empty;
            if (msg.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase))
            {
                if (msg.Contains("Odunc.Nusha_Id", StringComparison.OrdinalIgnoreCase) ||
                    msg.Contains("Uq_Odunc_Acik_Nusha", StringComparison.OrdinalIgnoreCase))
                    return ApiException.Conflict(ErrorCodes.CopyUnavailable, "Nüsha uygun değil", "Bu nüsha zaten ödünçte.");
                if (msg.Contains("Odunc.Istek_Id", StringComparison.OrdinalIgnoreCase))
                    return ApiException.Conflict(ErrorCodes.RequestIdConflict, "İstek kimliği çakışması", "Bu istek kimliği zaten kullanılmış.");
                return ApiException.Conflict(ErrorCodes.DuplicateValue, "Yinelenen kayıt", "Benzersiz olması gereken bir değer zaten mevcut.");
            }

            if (msg.Contains("Ödeme kalan borcu aşamaz", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("Güncellenen ödeme kalan borcu aşamaz", StringComparison.OrdinalIgnoreCase))
                return ApiException.Conflict(ErrorCodes.PaymentExceedsDebt, "Ödeme reddedildi", "Ödeme tutarı kalan borcu aşamaz.");

            if (msg.Contains("CHECK", StringComparison.OrdinalIgnoreCase))
                return ApiException.Validation("Veri doğrulama kısıtı ihlal edildi: " + msg);

            if (msg.Contains("FOREIGN KEY", StringComparison.OrdinalIgnoreCase))
                return ApiException.NotFound("İlişkili kayıt bulunamadı.");

            return ApiException.Conflict(ErrorCodes.DuplicateValue, "Veri kısıtı hatası", msg);
        }

        return new ApiException(StatusCodes.Status500InternalServerError, "INTERNAL_ERROR", "Sunucu hatası", ex.Message);
    }
}
