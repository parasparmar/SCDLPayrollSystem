using Microsoft.Data.SqlClient;
using Payroll.Core;
using Payroll.Data;
using Xunit;

namespace Payroll.IntegrationTests;

[Collection("LocalDB")]
public class PayrollDatabaseTests(LocalDbFixture database)
{
    [Fact] // IT-02: database -> calculator
    public void AugustAndOctober_UseTheCeilingStoredForEachMonth()
    {
        using var connection = database.Open();
        Assert.Equal(1800m, Calculate(connection, 8).Single(p => p.EmployeeCode == "E001").Amount("PF_EE"));
        Assert.Equal(2400m, Calculate(connection, 10).Single(p => p.EmployeeCode == "E001").Amount("PF_EE"));
    }

    [Fact] // IT-03: a pay rise applies only from its start date
    public void PayRise_AppliesFromItsStartDate()
    {
        using var connection = database.Open();
        Assert.Equal(55000m, Calculate(connection, 8).Single(p => p.EmployeeCode == "E004").GrossPay);
        Assert.Equal(63000m, Calculate(connection, 10).Single(p => p.EmployeeCode == "E004").GrossPay);
    }

    [Fact] // IT-04: a payroll is saved, read back as year-to-date, locked, and then protected
    public void SavedPayroll_FeedsTheNextMonth_AndCannotChangeOnceLocked()
    {
        using var connection = database.Open();
        var repository = new PayrollRepository(connection);
        var april = Calculate(connection, 4);
        var officer = AddUser(connection, "officer", "PayrollOfficer");
        var approver = AddUser(connection, "approver", "PayrollOfficer");
        var run = repository.SaveDraft(new DateOnly(2026, 4, 1), officer, april);

        Assert.Equal(8, Scalar<int>(connection, $"SELECT COUNT(*) FROM dbo.Payslip WHERE PayrollRunId = {run}")); // two joined in July
        var may = repository.LoadInputs(new DateOnly(2026, 5, 1)).Single(i => i.EmployeeCode == "E002");
        Assert.Equal(150000m, may.YearToDateGross);
        Assert.Equal(12567m, may.YearToDateTax);

        repository.Lock(run, approver);
        var error = Assert.Throws<SqlException>(() => LocalDbFixture.Run(connection, $"DELETE FROM dbo.PayslipLine WHERE PayslipId IN (SELECT PayslipId FROM dbo.Payslip WHERE PayrollRunId = {run})"));
        Assert.Equal(50004, error.Number);
    }

    [Fact] // IT-05: a failed save leaves nothing behind
    public void FailedSave_IsRolledBack()
    {
        using var connection = database.Open();
        var officer = AddUser(connection, "officer2", "PayrollOfficer");
        var slip = Calculate(connection, 7).First();
        Assert.Throws<SqlException>(() => new PayrollRepository(connection).SaveDraft(new DateOnly(2026, 7, 1), officer, [slip, slip]));
        Assert.Equal(0, Scalar<int>(connection, "SELECT COUNT(*) FROM dbo.PayrollRun WHERE PayMonth = '2026-07-01'"));
    }

    [Fact] // IT-06: the full November story, from open exceptions to a locked payroll
    public void November_LocksOnlyWhenCorrectedReviewedAndReconciled()
    {
        using var connection = database.Open();
        var repository = new PayrollRepository(connection);
        var november = new DateOnly(2026, 11, 1);
        var maker = AddUser(connection, "maker", "PayrollOfficer");
        var checker = AddUser(connection, "checker", "PayrollOfficer");
        var run = repository.SaveDraft(november, maker, Calculate(connection, 11));

        var exceptions = repository.LoadExceptions(november);
        Assert.Equal(7, exceptions.Count);
        foreach (var item in exceptions.Where(x => x.ExceptionType != "PAID_AFTER_EXIT"))
            repository.Review(item, checker, "Checked with the team's work records");
        Assert.Equal(50006, Assert.Throws<SqlException>(() => repository.Lock(run, checker)).Number); // pay after exit is still open

        LocalDbFixture.Run(connection, "UPDATE dbo.Attendance SET PaidDays = 15, UnpaidDays = 15 WHERE PayMonth = '2026-11-01' AND EmployeeId = (SELECT EmployeeId FROM dbo.Employee WHERE EmployeeCode = 'E003')");
        Assert.Equal(50009, Assert.Throws<SqlException>(() => repository.Lock(run, checker)).Number); // the draft is now out of date

        run = repository.SaveDraft(november, maker, Calculate(connection, 11));
        Assert.All(repository.LoadReconciliation(run), r => Assert.Equal(0m, r.Difference));
        repository.Lock(run, checker);
        Assert.Equal("Locked", Scalar<string>(connection, $"SELECT Status FROM dbo.PayrollRun WHERE PayrollRunId = {run}"));
    }

    [Fact] // IT-07: nobody is left out silently
    public void EmployeeWithoutAttendance_IsReported_AndBlocksTheLock()
    {
        using var connection = database.Open();
        var repository = new PayrollRepository(connection);
        var october = new DateOnly(2026, 10, 1);
        var maker = AddUser(connection, "maker7", "PayrollOfficer");
        var checker = AddUser(connection, "checker7", "PayrollOfficer");
        LocalDbFixture.Run(connection, "DELETE FROM dbo.Attendance WHERE PayMonth = '2026-10-01' AND EmployeeId = (SELECT EmployeeId FROM dbo.Employee WHERE EmployeeCode = 'E010')");

        Assert.Equal("E010", string.Join(",", repository.LoadMissing(october)));
        var run = repository.SaveDraft(october, maker, Calculate(connection, 10));
        Assert.Equal(50007, Assert.Throws<SqlException>(() => repository.Lock(run, checker)).Number);
    }

    [Fact] // IT-08: a new salary ends the old one, and never overwrites it
    public void NewSalary_KeepsTheOldOne()
    {
        using var connection = database.Open();
        var office = new OfficeRepository(connection);
        var user = AddUser(connection, "salary8", "PayrollOfficer");
        var id = office.Employees().Single(e => e.Code == "E010").Id;
        office.AddSalary(id, new DateOnly(2027, 1, 1), 25000, 11000, 4000, user);

        var history = office.Salaries(id);
        Assert.Equal(40000m, history[0].Gross);
        Assert.Equal(36000m, history[1].Gross);
        Assert.Equal(new DateOnly(2026, 12, 31), history[1].To!.Value);
    }

    [Fact] // IT-09: leave needs a second officer, and both steps are in the audit trail
    public void Leave_NeedsASecondOfficer_AndIsAudited()
    {
        using var connection = database.Open();
        var office = new OfficeRepository(connection);
        var december = new DateOnly(2026, 12, 1);
        var recorder = AddUser(connection, "recorder9", "PayrollOfficer");
        var approver = AddUser(connection, "approver9", "PayrollOfficer");
        office.RecordLeave(december, office.Employees().Single(e => e.Code == "E001").Id, "Paid", 2, "Family function", recorder);
        var leave = office.Leave(december).Single(l => l.RecordedBy == recorder);

        var refused = Assert.Throws<SqlException>(() => office.ApproveLeave(leave.Id, recorder));
        Assert.Equal("Leave must be approved by someone other than the person who recorded it.", DatabaseMessages.Explain(refused));
        office.ApproveLeave(leave.Id, approver);
        Assert.Equal("Approve,Record", string.Join(",", office.AuditTrail().Where(a => a.Login is "recorder9" or "approver9").Select(a => a.Action)));
    }

    private static List<PayslipResult> Calculate(SqlConnection connection, int month)
    {
        var repository = new PayrollRepository(connection);
        var calculator = new PayrollCalculator(repository.LoadRules());
        return repository.LoadInputs(new DateOnly(2026, month, 1)).Select(calculator.Calculate).ToList();
    }

    private static long AddUser(SqlConnection connection, string login, string role) => Scalar<long>(connection,
        $"INSERT INTO dbo.AppUser (LoginName, PasswordHash, Role) VALUES ('{login}', 'not-a-login', '{role}'); SELECT CAST(SCOPE_IDENTITY() AS BIGINT)");

    private static T Scalar<T>(SqlConnection connection, string sql)
    {
        using var command = new SqlCommand(sql, connection);
        return (T)command.ExecuteScalar()!;
    }
}
