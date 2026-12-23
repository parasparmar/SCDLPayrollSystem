using Microsoft.AspNetCore.Mvc;
using Payroll.Data;

namespace Payroll.Web.Pages.Employees;

public class EditModel(OfficeRepository office) : OfficerPage
{
    [BindProperty] public EmployeeRecord Employee { get; set; } = new() { JoinDate = DateOnly.FromDateTime(DateTime.Today) };
    public List<Department> Departments { get; private set; } = [];
    public List<SalaryRow> Salaries { get; private set; } = [];
    public string? Problem { get; private set; }

    public IActionResult OnGet(long? id)
    {
        if (id is { } known)
        {
            if (office.Employee(known) is not { } found) return NotFound();
            Employee = found;
        }
        Load();
        return Page();
    }

    public IActionResult OnPost()
    {
        ModelState.Remove("Employee.DepartmentName");
        if (!ModelState.IsValid) Problem = "Fill in every required field with a valid value.";
        else if (Try(() => office.SaveEmployee(Employee, UserId), $"{Employee.Code} saved.")) return RedirectToPage(new { id = Employee.Id });
        else { Problem = Refused; Refused = null; }
        Load();
        return Page(); // keeps what was typed
    }

    public IActionResult OnPostSalary(long id, DateOnly from, decimal basic, decimal hra, decimal conveyance)
    {
        if (!ModelState.Where(m => !m.Key.StartsWith("Employee")).All(m => m.Value!.Errors.Count == 0)) Refused = "Enter the start date and amounts as numbers.";
        else Try(() => office.AddSalary(id, from, basic, hra, conveyance, UserId), $"New salary starts on {Show.Date(from)}.");
        return RedirectToPage(new { id });
    }

    private void Load() { Departments = office.Departments(); if (Employee.Id > 0) Salaries = office.Salaries(Employee.Id); }
}
