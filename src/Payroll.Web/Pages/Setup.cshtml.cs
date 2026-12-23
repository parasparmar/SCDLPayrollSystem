using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Payroll.Data;

namespace Payroll.Web.Pages;

/// <summary>Sets the first password for the seeded logins. Works only on this computer, and only once per login.</summary>
[AllowAnonymous]
public class SetupModel(OfficeRepository office, IPasswordHasher<string> hasher) : PageModel
{
    public List<UserRow> Pending { get; private set; } = [];
    public string? Error { get; private set; }
    private bool IsLocal => HttpContext.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);

    public IActionResult OnGet()
    {
        if (!IsLocal) return NotFound();
        Pending = office.Users().Where(u => u.NeedsPassword).ToList();
        return Pending.Count == 0 ? RedirectToPage("/Login") : Page();
    }

    public IActionResult OnPost(long id, string? password, string? again)
    {
        if (!IsLocal) return NotFound();
        var user = office.Users().SingleOrDefault(u => u.Id == id && u.NeedsPassword);
        if (user is null) return RedirectToPage();
        if ((password ?? "").Length < 10) Error = "Use at least 10 characters.";
        else if (password != again) Error = "The two passwords do not match.";
        else { office.SetFirstPassword(id, hasher.HashPassword(user.Login, password!)); return RedirectToPage(); }
        return OnGet();
    }
}
