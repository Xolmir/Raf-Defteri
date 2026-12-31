// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using System.Net.Mail;
using Microsoft.AspNetCore.Mvc;

namespace RafDefteri.Web.Controllers;

public sealed class SupportController(IConfiguration configuration) : Controller
{
    [HttpGet("/help")]
    public IActionResult Help() => View();

    [HttpGet("/contact")]
    public IActionResult Contact()
    {
        var email = configuration["Library:Email"]?.Trim();
        if (MailAddress.TryCreate(email, out var address) && address.Address == email)
            ViewData["LibraryEmail"] = email;
        return View();
    }
}
