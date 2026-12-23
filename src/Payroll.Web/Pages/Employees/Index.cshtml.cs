using Microsoft.AspNetCore.Mvc;
using Payroll.Data;

namespace Payroll.Web.Pages.Employees;

public class IndexModel(OfficeRepository office) : OfficerPage
{
    public List<EmployeeRecord> Employees { get; private set; } = [];
    public List<Department> Departments { get; private set; } = [];
    public void OnGet() { Employees = office.Employees(); Departments = office.Departments(); }
    public IActionResult OnPostDepartment(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) Refused = "Enter a department name.";
        else Try(() => office.AddDepartment(name, UserId), $"{name.Trim()} added.");
        return RedirectToPage();
    }
}
