using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Payroll.Data;

namespace Payroll.Web.Pages;

[Authorize(Roles = "Employee")]
public class MyPayslipsModel(OfficeRepository office) : PageBase
{
    public List<PayslipView> Slips { get; private set; } = [];
    public void OnGet() => Slips = office.LockedPayslips(long.Parse(User.FindFirst("EmployeeId")!.Value, CultureInfo.InvariantCulture));
}
