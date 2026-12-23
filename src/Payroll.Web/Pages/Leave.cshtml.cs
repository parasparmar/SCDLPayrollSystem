using Microsoft.AspNetCore.Mvc;
using Payroll.Data;

namespace Payroll.Web.Pages;

public class LeaveModel(OfficeRepository office) : MonthPage
{
    public List<LeaveRow> Rows { get; private set; } = [];
    public List<AttendanceRow> Employees { get; private set; } = [];
    public void OnGet() { Rows = office.Leave(Month); Employees = office.Attendance(Month); }
    public IActionResult OnPostRecord(long employee, string type, decimal days, string? reason)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(reason)) Refused = "Enter the days and a reason.";
        else Try(() => office.RecordLeave(Month, employee, type, days, reason, UserId), "Leave recorded. Another officer must approve it before it counts.");
        return Back();
    }
    public IActionResult OnPostApprove(long id) { Try(() => office.ApproveLeave(id, UserId), "Leave approved."); return Back(); }
}
