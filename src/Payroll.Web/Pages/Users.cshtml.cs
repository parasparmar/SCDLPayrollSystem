using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Payroll.Data;

namespace Payroll.Web.Pages;

public class UsersModel(OfficeRepository office, IPasswordHasher<string> hasher) : OfficerPage
{
    public List<UserRow> Users { get; private set; } = [];
    public List<EmployeeRecord> WithoutLogin { get; private set; } = [];
    public void OnGet() { Users = office.Users(); WithoutLogin = office.Employees().Where(e => Users.All(u => u.EmployeeId != e.Id)).ToList(); }
    public IActionResult OnPost(string? login, string? password, long employee)
    {
        if (string.IsNullOrWhiteSpace(login) || (password ?? "").Length < 10) Refused = "Enter a login name and a password of at least 10 characters.";
        else Try(() => office.AddEmployeeLogin(login, hasher.HashPassword(login.Trim(), password!), employee, UserId), $"Login {login.Trim()} created.");
        return RedirectToPage();
    }
}
