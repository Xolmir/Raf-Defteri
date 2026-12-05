// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using RafDefteri.Contracts;
using RafDefteri.Server.Data;
using RafDefteri.Server.Infrastructure;

namespace RafDefteri.Server.Security;

public sealed class LiveSecurityValidationMiddleware
{
    private readonly RequestDelegate _next;

    public LiveSecurityValidationMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, UserManager<IdentityUser> userManager, SqliteDb db)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            var tokenStamp = context.User.FindFirstValue("AspNet.Identity.SecurityStamp");

            if (string.IsNullOrEmpty(userId))
            {
                await ProblemDetailsHelper.WriteProblemAsync(context,
                    ProblemDetailsHelper.Create(401, ErrorCodes.Unauthorized, "Yetkisiz erişim", "Geçersiz oturum kimliği."));
                return;
            }

            var user = await userManager.FindByIdAsync(userId);
            if (user is null)
            {
                await ProblemDetailsHelper.WriteProblemAsync(context,
                    ProblemDetailsHelper.Create(401, ErrorCodes.Unauthorized, "Yetkisiz erişim", "Hesap bulunamadı."));
                return;
            }

            // Immediately revoke tokens on logout, password change, role change, or staff deactivation.
            if (!string.IsNullOrEmpty(tokenStamp) && !string.Equals(user.SecurityStamp, tokenStamp, StringComparison.Ordinal))
            {
                await ProblemDetailsHelper.WriteProblemAsync(context,
                    ProblemDetailsHelper.Create(401, ErrorCodes.Unauthorized, "Oturum geçersiz",
                        "Oturumunuz sonlandırıldı veya yetkileriniz değişti. Lütfen tekrar giriş yapın."));
                return;
            }

            // Refresh live roles & verify active staff status on every protected request.
            var liveRoles = await userManager.GetRolesAsync(user);
            var isStaffRole = liveRoles.Contains(Roles.Gorevli) || liveRoles.Contains(Roles.Yonetici);
            if (isStaffRole)
            {
                var staffActive = await db.ExecuteReadAsync(async conn =>
                {
                    await using var cmd = conn.CreateSql("SELECT Aktif FROM Personel WHERE Hesap_Id = @hid;")
                        .Param("@hid", userId);
                    var val = await cmd.ExecuteScalarAsync();
                    return val is not null && Convert.ToInt64(val) == 1;
                }, context.RequestAborted);

                if (!staffActive)
                {
                    await ProblemDetailsHelper.WriteProblemAsync(context,
                        ProblemDetailsHelper.Create(403, ErrorCodes.Forbidden, "Erişim reddedildi", "Personel hesabınız pasif durumda."));
                    return;
                }
            }
        }

        await _next(context);
    }
}

public static class ClaimsPrincipalExtensions
{
    public static string RequireAccountId(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw ApiException.Unauthorized();
}
