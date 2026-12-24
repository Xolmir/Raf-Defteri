// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QRCoder;
using RafDefteri.ClientSdk;
using RafDefteri.Contracts;

namespace RafDefteri.Web.Controllers;

public sealed class AccountController(LibraryApi library, LibrarySessions sessions, IDataProtectionProvider protection) : Controller
{
    private sealed record PendingTwoFactorChallenge(string UserName, string Password, DateTimeOffset ExpiresUtc);

    private IDataProtector TwoFactorProtector => protection.CreateProtector("RafDefteri.Web.Pending2FA.v1");

    [HttpGet("/login")]
    public IActionResult Login(bool expired = false, string? returnUrl = null)
    {
        ViewBag.ReturnUrl = returnUrl;
        ViewBag.Expired = expired;
        return View();
    }

    [EnableRateLimiting("login")]
    [HttpPost("/login")]
    public async Task<IActionResult> Login(string? userName, string? password, string? pendingChallenge, string? twoFactorCode, string? recoveryCode, string? returnUrl, CancellationToken ct)
    {
        string effectiveUser = userName ?? string.Empty;
        string effectivePass = password ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(pendingChallenge) && string.IsNullOrEmpty(effectivePass))
        {
            var unpacked = UnpackChallenge(pendingChallenge);
            if (unpacked is null)
            {
                ViewBag.Error = "SessionExpired";
                return Login(false, returnUrl);
            }
            effectiveUser = unpacked.UserName;
            effectivePass = unpacked.Password;
        }

        if (string.IsNullOrWhiteSpace(effectiveUser) || string.IsNullOrWhiteSpace(effectivePass))
        {
            ViewBag.Error = "LoginFailed";
            return Login(false, returnUrl);
        }

        var client = library.Open();
        LoginResponse login;
        try
        {
            login = await client.LoginAsync(effectiveUser, effectivePass, twoFactorCode, recoveryCode, ct);
        }
        catch (RafDefteriApiException ex) when (ex.ErrorCode == ErrorCodes.TwoFactorRequired)
        {
            client.Dispose();
            ViewBag.RequireTwoFactor = true;
            ViewBag.UserName = effectiveUser;
            ViewBag.PendingChallenge = PackChallenge(effectiveUser, effectivePass);
            ViewBag.Notice = "TwoFactorRequired";
            return Login(false, returnUrl);
        }
        catch (RafDefteriApiException ex) when (ex.ErrorCode == ErrorCodes.InvalidTwoFactorCode)
        {
            client.Dispose();
            ViewBag.RequireTwoFactor = true;
            ViewBag.UserName = effectiveUser;
            ViewBag.PendingChallenge = PackChallenge(effectiveUser, effectivePass);
            ViewBag.Error = "InvalidTwoFactorCode";
            Response.StatusCode = ex.StatusCode;
            return Login(false, returnUrl);
        }
        catch (RafDefteriApiException ex) when (ex.StatusCode is 400 or 401 or 403)
        {
            client.Dispose();
            ViewBag.Error = "LoginFailed";
            ViewBag.UserName = effectiveUser;
            Response.StatusCode = ex.StatusCode;
            return Login(false, returnUrl);
        }
        catch
        {
            client.Dispose();
            throw;
        }

        sessions.Remove(User);
        await HttpContext.SignInAsync(sessions.Create(login.User, client));
        if (Url.IsLocalUrl(returnUrl))
            return LocalRedirect(returnUrl);
        if (login.User.Roles.Contains(Roles.Yonetici))
            return Redirect("/admin");
        if (login.User.Roles.Contains(Roles.Gorevli))
            return Redirect("/staff");
        return Redirect("/member");
    }

    private string PackChallenge(string userName, string password)
    {
        var json = JsonSerializer.Serialize(new PendingTwoFactorChallenge(userName, password, DateTimeOffset.UtcNow.AddMinutes(3)));
        return TwoFactorProtector.Protect(json);
    }

    private PendingTwoFactorChallenge? UnpackChallenge(string token)
    {
        try
        {
            var json = TwoFactorProtector.Unprotect(token);
            var item = JsonSerializer.Deserialize<PendingTwoFactorChallenge>(json);
            return item is not null && item.ExpiresUtc > DateTimeOffset.UtcNow ? item : null;
        }
        catch
        {
            return null;
        }
    }

    [Authorize, HttpPost("/logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        try
        {
            if (sessions.Find(User) is { } client)
                await client.LogoutAsync(ct);
        }
        catch (RafDefteriApiException ex) when (ex.StatusCode == 401) { }
        finally
        {
            sessions.Remove(User);
            await HttpContext.SignOutAsync();
        }
        return Redirect("/");
    }

    [Authorize, HttpGet("/account")]
    public async Task<IActionResult> Settings(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var api = sessions.Require(User);
        return View(new AccountSettingsPage(
            await api.GetMeAuthAsync(ct),
            await api.GetTwoFactorStatusAsync(ct),
            Notice: TempData["AccountNotice"] as string));
    }

    [Authorize, HttpGet("/account/2fa")]
    public async Task<IActionResult> TwoFactor(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var api = sessions.Require(User);
        return View(new TwoFactorPage(
            await api.GetTwoFactorStatusAsync(ct),
            Notice: TempData["TwoFactorNotice"] as string));
    }

    [Authorize, HttpPost("/account/2fa/setup")]
    public async Task<IActionResult> SetupTwoFactor(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var api = sessions.Require(User);
        var setup = await api.SetupTwoFactorAsync(ct);
        return View("TwoFactor", new TwoFactorPage(
            await api.GetTwoFactorStatusAsync(ct),
            Setup: setup,
            QrSvg: RenderQrSvg(setup.AuthenticatorUri)));
    }

    [Authorize, HttpPost("/account/2fa/enable")]
    public async Task<IActionResult> EnableTwoFactor(string code, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var api = sessions.Require(User);
        try
        {
            var res = await api.EnableTwoFactorAsync(code, ct);
            return View("TwoFactor", new TwoFactorPage(
                await api.GetTwoFactorStatusAsync(ct),
                RecoveryCodes: res.RecoveryCodes,
                Notice: "TwoFactorEnabledNotice"));
        }
        catch (RafDefteriApiException ex) when (ex.StatusCode == 400)
        {
            var setup = await api.SetupTwoFactorAsync(ct);
            Response.StatusCode = 400;
            return View("TwoFactor", new TwoFactorPage(
                await api.GetTwoFactorStatusAsync(ct),
                Setup: setup,
                QrSvg: RenderQrSvg(setup.AuthenticatorUri),
                Error: "InvalidTwoFactorCode"));
        }
    }

    [Authorize, HttpPost("/account/2fa/recovery-codes")]
    public async Task<IActionResult> RegenerateRecoveryCodes(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var api = sessions.Require(User);
        var res = await api.RegenerateRecoveryCodesAsync(ct);
        return View("TwoFactor", new TwoFactorPage(
            await api.GetTwoFactorStatusAsync(ct),
            RecoveryCodes: res.RecoveryCodes,
            Notice: "RecoveryCodesGenerated"));
    }

    [Authorize, HttpPost("/account/2fa/disable")]
    public async Task<IActionResult> DisableTwoFactor(string currentPassword, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        var api = sessions.Require(User);
        try
        {
            await api.DisableTwoFactorAsync(currentPassword, ct);
            TempData["TwoFactorNotice"] = "TwoFactorDisabledNotice";
            return Redirect("/account/2fa");
        }
        catch (RafDefteriApiException ex) when (ex.StatusCode == 400)
        {
            Response.StatusCode = 400;
            return View("TwoFactor", new TwoFactorPage(
                await api.GetTwoFactorStatusAsync(ct),
                Error: "VALIDATION_ERROR"));
        }
    }

    private static string RenderQrSvg(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(6, "#000000", "#FFFFFF", true, SvgQRCode.SizingMode.ViewBoxAttribute);
    }

    [Authorize, HttpPost("/account/password")]
    public async Task<IActionResult> Password(ChangePasswordRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Redirect("/account");
        await sessions.Require(User).ChangePasswordAsync(request.CurrentPassword, request.NewPassword, ct);
        sessions.Remove(User);
        await HttpContext.SignOutAsync();
        TempData["Notice"] = "PasswordChanged";
        return Redirect("/login");
    }

    [HttpPost("/language")]
    public IActionResult Language(string culture, string? returnUrl)
    {
        if (culture is "tr-TR" or "en-US")
            Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName,
                CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
                new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps, MaxAge = TimeSpan.FromDays(365) });
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/");
    }

    [HttpGet("/forbidden")]
    [Route("/error/{status:int}")]
    public IActionResult ProblemPage(int status = 403)
    {
        Response.StatusCode = status;
        return View("~/Views/Shared/Problem.cshtml", new ProblemPage(status, $"HTTP_{status}", null));
    }
}

