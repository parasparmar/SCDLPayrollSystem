using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Payroll.Data;

namespace Payroll.Web.Pages;

[AllowAnonymous]
public class LoginModel(OfficeRepository office, IPasswordHasher<string> hasher) : PageModel
{
    [BindProperty] public string? Login { get; set; }
    [BindProperty] public string? Password { get; set; }
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    public string? Error { get; private set; }

    public IActionResult OnGet() => office.Users().Any(u => u.NeedsPassword) ? RedirectToPage("/Setup") : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        var user = office.Users().SingleOrDefault(u => string.Equals(u.Login, Login?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (user is null || user.NeedsPassword || hasher.VerifyHashedPassword(user.Login, user.PasswordHash, Password ?? "") == PasswordVerificationResult.Failed)
        {
            Error = "The login name or password is not correct."; // never says which one
            return Page();
        }
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)), new(ClaimTypes.Name, user.Login), new(ClaimTypes.Role, user.Role)
        };
        if (user.EmployeeId is { } employee) claims.Add(new("EmployeeId", employee.ToString(CultureInfo.InvariantCulture)));
        await HttpContext.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
        if (user.Role == "Employee") return RedirectToPage("/MyPayslips");
        return Url.IsLocalUrl(ReturnUrl) ? LocalRedirect(ReturnUrl!) : RedirectToPage("/Index");
    }
}
