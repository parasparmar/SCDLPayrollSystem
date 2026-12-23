using Microsoft.AspNetCore.Mvc;
using Payroll.Data;

namespace Payroll.Web.Pages;

public class RulesModel(OfficeRepository office) : OfficerPage
{
    public List<RateRow> Rates { get; private set; } = [];
    public List<SlabRow> Slabs { get; private set; } = [];
    public void OnGet() { Rates = office.Rates(); Slabs = office.Slabs(); }
    public IActionResult OnPost(string code, decimal value, DateOnly from)
    {
        if (!ModelState.IsValid) Refused = "Enter a number and a start date.";
        else Try(() => office.AddRate(code, value, from, UserId), $"{Name(code)} changes to {Show.Number(value)} from {Show.Date(from)}.");
        return RedirectToPage();
    }
    public static string Name(string code) => code switch
    {
        "PF_EMPLOYEE_RATE" => "PF, employee %", "PF_EMPLOYER_RATE" => "PF, employer %", "PENSION_RATE" => "Pension %", "EDLI_RATE" => "PF insurance %",
        "PF_ADMIN_RATE" => "PF administration %", "PF_CEILING" => "PF wage ceiling ₹", "ESI_EMPLOYEE_RATE" => "ESI, employee %", "ESI_EMPLOYER_RATE" => "ESI, employer %",
        "ESI_CEILING" => "ESI wage limit ₹", "WAGE_EXCLUSION_LIMIT" => "Excluded allowance limit %", "STANDARD_DEDUCTION" => "Standard deduction ₹",
        "REBATE_INCOME_LIMIT" => "Rebate income limit ₹", "REBATE_MAXIMUM" => "Maximum rebate ₹", "CESS_RATE" => "Cess %",
        "INCOME_TAX" => "Income tax", "PROFESSIONAL_TAX" => "Professional tax", _ => code
    };
}
