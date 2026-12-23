using Microsoft.AspNetCore.Mvc;
using Payroll.Core;
using Payroll.Data;

namespace Payroll.Web.Pages.Months;

public class IndexModel(OfficeRepository office, PayrollRepository payroll) : MonthPage
{
    public RunRow? Run { get; private set; }
    public IReadOnlyList<string> Missing { get; private set; } = [];
    public IReadOnlyList<AttendanceExceptionRow> Exceptions { get; private set; } = [];
    public IReadOnlyList<ReconciliationRow> Totals { get; private set; } = [];
    public Dictionary<long, string> Logins { get; private set; } = [];

    public bool IsLocked => Run?.Status == "Locked";
    public bool IsPreparer => Run?.PreparedBy == UserId;
    /// <summary>A review counts only when it was not made by the preparer.</summary>
    public bool IsOpen(AttendanceExceptionRow x) => x.ReviewedBy is null || x.ReviewedBy == Run?.PreparedBy;
    public int OpenCount => Exceptions.Count(IsOpen);
    public bool Balanced => Totals.Count > 0 && Totals.All(t => t.Difference == 0);
    public bool Ready => Run is not null && Missing.Count == 0 && OpenCount == 0 && Balanced;

    public void OnGet()
    {
        Run = office.Runs().SingleOrDefault(r => r.Month == Month);
        Missing = payroll.LoadMissing(Month);
        Exceptions = payroll.LoadExceptions(Month);
        Logins = office.Users().ToDictionary(u => u.Id, u => u.Login);
        if (Run is not null) Totals = payroll.LoadReconciliation(Run.Id);
    }

    public IActionResult OnPostCalculate()
    {
        Try(() =>
        {
            var calculator = new PayrollCalculator(payroll.LoadRules());
            var slips = payroll.LoadInputs(Month).Select(calculator.Calculate).ToList();
            if (slips.Count == 0) throw new PayrollException("No attendance has been entered for this month.");
            payroll.SaveDraft(Month, UserId, slips);
        }, "Draft calculated. You are the preparer, so another officer must review and approve it.");
        return Back();
    }

    public IActionResult OnPostReview(long attendance, string type, string? note)
    {
        var item = payroll.LoadExceptions(Month).SingleOrDefault(x => x.AttendanceId == attendance && x.ExceptionType == type);
        if (item is null) Refused = "That exception no longer exists. The attendance may have changed.";
        else if (office.Runs().SingleOrDefault(r => r.Month == Month)?.PreparedBy == UserId) Refused = "You prepared this payroll, so someone else must review its exceptions.";
        else Try(() => payroll.Review(item, UserId, (note ?? "").Trim()), $"{item.EmployeeCode}: {Show.Exception(type).ToLowerInvariant()} accepted, with your reason.");
        return Back();
    }

    public IActionResult OnPostLock(long run) { Try(() => payroll.Lock(run, UserId), $"{Show.Month(Month)} is approved and locked."); return Back(); }
}
