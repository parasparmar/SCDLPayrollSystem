using Microsoft.AspNetCore.Mvc;
using Payroll.Data;

namespace Payroll.Web.Pages;

public class AttendanceModel(OfficeRepository office) : MonthPage
{
    public List<AttendanceRow> Rows { get; private set; } = [];
    public AttendanceRow? Editing { get; private set; }
    public void OnGet(long? edit) { Rows = office.Attendance(Month); Editing = Rows.SingleOrDefault(r => r.EmployeeId == edit); }
    public IActionResult OnPost(long employee, decimal paid, decimal unpaid, decimal off, decimal? access, decimal? login)
    {
        if (!ModelState.IsValid) Refused = "Enter every value as a number of days.";
        else if (Try(() => office.SaveAttendance(Month, employee, paid, unpaid, off, access, login, UserId), "Attendance saved. Recalculate the payroll if a draft exists.")) return Back();
        return RedirectToPage(new { month = MonthValue, edit = employee });
    }
}
