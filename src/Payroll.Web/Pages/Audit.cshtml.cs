using Payroll.Data;

namespace Payroll.Web.Pages;

public class AuditModel(OfficeRepository office) : OfficerPage
{
    public List<AuditRow> Rows { get; private set; } = [];
    public void OnGet() => Rows = office.AuditTrail();
}
