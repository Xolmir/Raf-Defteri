// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

using Microsoft.AspNetCore.Mvc;
using RafDefteri.ClientSdk;
using RafDefteri.Contracts;

namespace RafDefteri.Web.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public abstract class WorkController(LibrarySessions sessions) : Controller
{
    protected RafDefteriClient Api => sessions.Require(User);
    protected IActionResult Screen(Screen model) => View("~/Views/Shared/Screen.cshtml", model);
    protected IActionResult Editor(string title, string action, string back, params Field[] fields) =>
        View("~/Views/Shared/Editor.cshtml", new Editor(title, action, back, fields));
    protected IActionResult EditWithContext(string title, string action, string back, Table context,
        IReadOnlyList<Field> fields, string? note = null, string? submitLabel = null, string? error = null) =>
        View("~/Views/Shared/Editor.cshtml", new Editor(title, action, back, fields, context, note, submitLabel, error));

    protected IActionResult Receipt(string title, string back, string[] columns, Row row, params UiLink[] links) =>
        View("~/Views/Shared/Result.cshtml", new ResultPage(title, back, new Table(columns, [row]), links));

    protected IActionResult Result(string title, string back, string[] columns, params object?[] values) =>
        View("~/Views/Shared/Result.cshtml", new ResultPage(title, back, new Table(columns, [Table.Line(values)])));
    protected IActionResult Saved(string path)
    {
        TempData["Notice"] = "Saved";
        return LocalRedirect(path);
    }
    protected IActionResult Invalid()
    {
        Response.StatusCode = 400;
        return View("~/Views/Shared/Problem.cshtml", new ProblemPage(400, ErrorCodes.ValidationError, null));
    }
    protected static UiLink Link(string label, string path, long id) => new(label, path + id);
    protected static Row Line(params object?[] cells) => Table.Line(cells);
    protected static Row With(UiLink link, params object?[] cells) => Table.With(link, cells);
    protected static Field Lira(string name, string? value = null) =>
        new(name, name, value, Required: true, Placeholder: "LiraExample", InputMode: "decimal");
    protected static Field Number(string name, object? value = null, bool required = true) => new(name, name, value, "number", required);
    protected static Field Text(string name, object? value = null, bool required = true) => new(name, name, value, "text", required);
    protected static Field Password(string name) => new(name, name, Type: "password");
    protected static Field Hidden(string name, string value) => new(name, name, value, "hidden");
    protected static Field Toggle(string name, bool value = false) => new(name, name, value, Choices: [new("true", "Yes"), new("false", "No")]);
    protected static Field Select(string name, string? value, params string[] options) =>
        new(name, name, value, Choices: options.Select(option => new Choice(option, option)).ToArray());
}

