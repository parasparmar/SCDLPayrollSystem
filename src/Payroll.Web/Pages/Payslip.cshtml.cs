using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Payroll.Data;

namespace Payroll.Web.Pages;

public class PayslipModel(OfficeRepository office) : PageBase
{
    public PayslipView Slip { get; private set; } = null!;
    public List<PayslipLineView> Lines { get; private set; } = [];
    public IActionResult OnGet(long id)
    {
        if (office.Payslip(id) is not { } slip) return NotFound();
        // An employee may open only their own payslip, and only once it is final. "Not found" gives nothing away.
        var own = User.FindFirst("EmployeeId")?.Value == slip.EmployeeId.ToString(CultureInfo.InvariantCulture) && slip.Status == "Locked";
        if (!User.IsInRole("PayrollOfficer") && !own) return NotFound();
        (Slip, Lines) = (slip, office.PayslipLines(id));
        return Page();
    }
}
