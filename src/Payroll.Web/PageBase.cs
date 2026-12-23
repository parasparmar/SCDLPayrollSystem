using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Payroll.Core;
using Payroll.Data;

namespace Payroll.Web;

/// <summary>Shared by every page: who is signed in, and how success and refusal are shown.</summary>
public abstract class PageBase : PageModel
{
    [TempData] public string? Done { get; set; }
    [TempData] public string? Refused { get; set; }

    public long UserId => long.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!, CultureInfo.InvariantCulture);

    /// <summary>Runs a change and reports the outcome. A refusal by the database becomes a plain message.</summary>
    protected bool Try(Action change, string success)
    {
        try { change(); Done = success; return true; }
        catch (PayrollException e) { Refused = e.Message; }
        catch (DbException e) { Refused = DatabaseMessages.Explain(e); }
        return false;
    }
}

/// <summary>A page only payroll officers can open. Checked on the server for every request.</summary>
[Authorize(Roles = "PayrollOfficer")]
public abstract class OfficerPage : PageBase;

/// <summary>An officer page about one pay month, chosen with ?month=2026-11.</summary>
public abstract class MonthPage : OfficerPage
{
    [BindProperty(SupportsGet = true, Name = "month")] public string? MonthText { get; set; }

    public DateOnly Month => DateOnly.TryParseExact(MonthText + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month)
        ? month : new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
    public string MonthValue => Month.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    public int DaysInMonth => DateTime.DaysInMonth(Month.Year, Month.Month);
    protected IActionResult Back() => RedirectToPage(new { month = MonthValue });
}

public static class Show
{
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
    public static string Money(decimal value) => value.ToString("N2", India);
    public static string Days(decimal? value) => value?.ToString("0.#", CultureInfo.InvariantCulture) ?? "–";
    public static string Date(DateOnly? value) => value?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture) ?? "–";
    public static string Month(DateOnly value) => value.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
    public static string Iso(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
    public static string Number(decimal? value) => value?.ToString("0.####", CultureInfo.InvariantCulture) ?? "";
    /// <summary>Database times are UTC.</summary>
    public static string Time(DateTime? utc) => utc is { } t ? DateTime.SpecifyKind(t, DateTimeKind.Utc).ToLocalTime().ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture) : "–";
    public static string Exception(string type) => type switch
    {
        "NO_ACTIVITY" => "No activity",
        "ACCESS_WITHOUT_WORK" => "Access without work",
        "UNSUPPORTED_DAYS" => "Unsupported days",
        "LEAVE_NOT_DEBITED" => "Leave not debited",
        "OVER_LEAVE_BALANCE" => "Over leave balance",
        "ON_NOTICE" => "On notice",
        "PAID_AFTER_EXIT" => "Paid after exit",
        _ => type
    };
}
