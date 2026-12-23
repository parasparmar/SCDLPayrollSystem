using Microsoft.AspNetCore.Mvc;
using Payroll.Data;

namespace Payroll.Web.Pages;

public class IndexModel(OfficeRepository office) : PageBase
{
    public List<RunRow> Runs { get; private set; } = [];
    public IActionResult OnGet()
    {
        if (!User.IsInRole("PayrollOfficer")) return RedirectToPage("/MyPayslips");
        Runs = office.Runs();
        return Page();
    }
}
