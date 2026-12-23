using Microsoft.AspNetCore.Mvc;
using Payroll.Data;

namespace Payroll.Web.Pages.Months;

public class RegisterModel(OfficeRepository office) : MonthPage
{
    public RunRow Run { get; private set; } = null!;
    public List<RegisterRow> Rows { get; private set; } = [];
    public List<(string Name, string Type, decimal Amount)> Summary { get; private set; } = [];
    public IActionResult OnGet()
    {
        if (office.Runs().SingleOrDefault(r => r.Month == Month) is not { } run) return RedirectToPage("/Months/Index", new { month = MonthValue });
        (Run, Rows, Summary) = (run, office.Register(run.Id), office.StatutorySummary(run.Id));
        return Page();
    }
}
