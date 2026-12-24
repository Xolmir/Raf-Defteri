// SPDX-License-Identifier: MIT
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace RafDefteri.Web.Controllers;

[Authorize(Policy = "Staff")]
public sealed class StaffNotificationsController(LibrarySessions sessions, UiText text) : WorkController(sessions)
{
    [HttpGet("/staff/notifications")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var summary = await Api.GetDashboardSummaryAsync(ct);
        var notices = new List<object>();
        void Add(string key, long count, string title, string href, bool urgent = false)
        {
            if (count <= 0) return;
            notices.Add(new
            {
                Id = $"{key}-{count}", Title = title, Href = href, IsSuspension = urgent,
                Detail = key == "debt" ? Display.Money(count) : count.ToString(),
                Date = text.English ? "View report →" : "Raporu aç →"
            });
        }
        Add("late", summary.OverdueLoans, text.English ? "Overdue loans" : "Gecikmiş ödünçler", "/staff/loans?status=overdue", true);
        Add("warning", summary.ActiveWarnings, text["ActiveWarnings"], "/staff/warnings", true);
        Add("debt", summary.UnpaidDebtTotalKurus, text["Balance"], "/staff/debts?onlyUnpaid=true");
        Add("ban", summary.BannedMembers, text["BannedMembers"], "/staff/members?status=yasakli");
        return Json(notices);
    }
}
