using System.Data.Common;
using Payroll.Core;

namespace Payroll.Data;

public sealed record Department(long Id, string Name);

public sealed class EmployeeRecord
{
    public long Id { get; set; }
    public long DepartmentId { get; set; }
    public string DepartmentName { get; set; } = "";
    public string Code { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Gender { get; set; } = "";
    public string Pan { get; set; } = "";
    public string? Uan { get; set; }
    public DateOnly JoinDate { get; set; }
    public DateOnly? ResignationDate { get; set; }
    public DateOnly? ExitDate { get; set; }
    public decimal AnnualPaidLeave { get; set; } = 21;
    public bool IsPfMember { get; set; } = true;
    public bool IsPensionMember { get; set; } = true;
    public bool IsEsiCovered { get; set; }
}

public sealed record SalaryRow(DateOnly From, DateOnly? To, decimal Basic, decimal Hra, decimal Conveyance)
{
    public decimal Gross => Basic + Hra + Conveyance;
}
public sealed record AttendanceRow(long EmployeeId, string Code, string Name, long? AttendanceId, decimal PaidDays, decimal UnpaidDays,
    decimal NonWorkingDays, decimal? AccessDays, decimal? WorkLoginDays);
public sealed record LeaveRow(long Id, string Code, string Name, string Type, decimal Days, string Reason, long RecordedBy, string RecordedByName, string? ApprovedByName);
public sealed record RateRow(string RuleCode, decimal Value, DateOnly From, DateOnly? To);
public sealed record SlabRow(string RuleCode, string? Gender, decimal From, decimal? To, decimal Rate, decimal Fixed, decimal? February);
public sealed record RunRow(long Id, DateOnly Month, string Status, long PreparedBy, string PreparedByName, string? ApprovedByName, DateTime? ApprovedAt, int Payslips, decimal Gross, decimal Net);
public sealed record RegisterRow(long PayslipId, long EmployeeId, string Code, string Name, decimal PaidDays, decimal Gross, decimal Pf, decimal Esi, decimal ProfessionalTax, decimal IncomeTax, decimal Deductions, decimal Net, decimal EmployerCost);
public sealed record PayslipView(long Id, long EmployeeId, DateOnly Month, string Status, string Code, string Name, string Department, string Pan, string? Uan, decimal PaidDays, decimal WageBase, decimal Gross, decimal Deductions, decimal Net);
public sealed record PayslipLineView(string Name, string Type, decimal Base, decimal? Rate, decimal Amount);
public sealed record UserRow(long Id, string Login, string PasswordHash, string Role, long? EmployeeId, string? EmployeeName)
{
    /// <summary>The seed script stores '*', which no password can match.</summary>
    public bool NeedsPassword => PasswordHash == "*";
}
public sealed record AuditRow(DateTime ChangedAt, string Login, string Table, string Action, string? Details);

/// <summary>Everything the screens read and change, apart from calculating and locking payroll.</summary>
public sealed class OfficeRepository(DbConnection connection)
{
    private readonly Db _db = new(connection);

    // ---- Departments and employees
    public List<Department> Departments() => _db.Query("SELECT DepartmentId, Name FROM dbo.Department WHERE IsDeleted = 0 ORDER BY Name", r => new Department(r.GetInt64(0), r.GetString(1)));

    public void AddDepartment(string name, long user) => _db.InTransaction(() =>
        _db.Audit(user, "Department", _db.Insert("INSERT INTO dbo.Department (Name) VALUES (@name)", ("@name", name.Trim())), "Add", name.Trim()));

    private const string EmployeeSql = """
        SELECT e.EmployeeId, e.DepartmentId, d.Name, e.EmployeeCode, e.FullName, e.Gender, e.Pan, e.Uan, e.JoinDate, e.ResignationDate, e.ExitDate,
               e.AnnualPaidLeave, e.IsPfMember, e.IsPensionMember, e.IsEsiCovered
        FROM dbo.Employee e JOIN dbo.Department d ON d.DepartmentId = e.DepartmentId
        WHERE e.IsDeleted = 0
        """;
    private static EmployeeRecord ReadEmployee(DbDataReader r) => new()
    {
        Id = r.GetInt64(0), DepartmentId = r.GetInt64(1), DepartmentName = r.GetString(2), Code = r.GetString(3), FullName = r.GetString(4), Gender = r.GetString(5),
        Pan = r.GetString(6), Uan = r.TextOrNull(7), JoinDate = r.Date(8), ResignationDate = r.DateOrNull(9), ExitDate = r.DateOrNull(10),
        AnnualPaidLeave = r.GetDecimal(11), IsPfMember = r.GetBoolean(12), IsPensionMember = r.GetBoolean(13), IsEsiCovered = r.GetBoolean(14)
    };
    public List<EmployeeRecord> Employees() => _db.Query(EmployeeSql + " ORDER BY e.EmployeeCode", ReadEmployee);
    public EmployeeRecord? Employee(long id) => _db.Query(EmployeeSql + " AND e.EmployeeId = @id", ReadEmployee, ("@id", id)).SingleOrDefault();

    public long SaveEmployee(EmployeeRecord e, long user) => _db.InTransaction(() =>
    {
        (string, object?)[] values =
        [
            ("@dept", e.DepartmentId), ("@code", e.Code.Trim()), ("@name", e.FullName.Trim()), ("@gender", e.Gender), ("@pan", e.Pan.Trim().ToUpperInvariant()),
            ("@uan", string.IsNullOrWhiteSpace(e.Uan) ? null : e.Uan.Trim()), ("@join", e.JoinDate), ("@resigned", e.ResignationDate), ("@exit", e.ExitDate),
            ("@leave", e.AnnualPaidLeave), ("@pf", e.IsPfMember), ("@pension", e.IsPensionMember), ("@esi", e.IsEsiCovered)
        ];
        if (e.Id == 0)
        {
            e.Id = _db.Insert("""
                INSERT INTO dbo.Employee (DepartmentId, EmployeeCode, FullName, Gender, Pan, Uan, JoinDate, ResignationDate, ExitDate, AnnualPaidLeave, IsPfMember, IsPensionMember, IsEsiCovered)
                VALUES (@dept, @code, @name, @gender, @pan, @uan, @join, @resigned, @exit, @leave, @pf, @pension, @esi)
                """, values);
            _db.Audit(user, "Employee", e.Id, "Add", $"{e.Code} {e.FullName}");
        }
        else
        {
            _db.Change("""
                UPDATE dbo.Employee SET DepartmentId = @dept, EmployeeCode = @code, FullName = @name, Gender = @gender, Pan = @pan, Uan = @uan, JoinDate = @join,
                       ResignationDate = @resigned, ExitDate = @exit, AnnualPaidLeave = @leave, IsPfMember = @pf, IsPensionMember = @pension, IsEsiCovered = @esi
                WHERE EmployeeId = @id AND IsDeleted = 0
                """, [.. values, ("@id", e.Id)]);
            _db.Audit(user, "Employee", e.Id, "Change", $"{e.Code}: resigned {e.ResignationDate?.ToString("dd-MMM-yyyy") ?? "no"}, exit {e.ExitDate?.ToString("dd-MMM-yyyy") ?? "none"}");
        }
        return e.Id;
    });

    public List<SalaryRow> Salaries(long employeeId) => _db.Query("""
        SELECT s.EffectiveFrom, s.EffectiveTo,
               SUM(CASE WHEN c.Code = 'BASIC' THEN l.MonthlyAmount ELSE 0 END), SUM(CASE WHEN c.Code = 'HRA' THEN l.MonthlyAmount ELSE 0 END),
               SUM(CASE WHEN c.Code = 'CONVEYANCE' THEN l.MonthlyAmount ELSE 0 END)
        FROM dbo.SalaryStructure s
        JOIN dbo.SalaryStructureLine l ON l.SalaryStructureId = s.SalaryStructureId
        JOIN dbo.PayComponent c ON c.PayComponentId = l.PayComponentId
        WHERE s.EmployeeId = @id GROUP BY s.EffectiveFrom, s.EffectiveTo ORDER BY s.EffectiveFrom DESC
        """, r => new SalaryRow(r.Date(0), r.DateOrNull(1), r.GetDecimal(2), r.GetDecimal(3), r.GetDecimal(4)), ("@id", employeeId));

    /// <summary>Starts a new salary and ends the current one the day before. Old salaries are never overwritten.</summary>
    public void AddSalary(long employeeId, DateOnly from, decimal basic, decimal hra, decimal conveyance, long user) => _db.InTransaction(() =>
    {
        if (from.Day != 1) throw new PayrollException("A salary must start on the first day of a month.");
        if (basic <= 0) throw new PayrollException("Basic pay must be more than zero.");
        RequireOpenMonth(from);
        _db.Execute("UPDATE dbo.SalaryStructure SET EffectiveTo = @end WHERE EmployeeId = @id AND EffectiveTo IS NULL AND EffectiveFrom < @from",
            ("@end", from.AddDays(-1)), ("@id", employeeId), ("@from", from));
        var structure = _db.Insert("INSERT INTO dbo.SalaryStructure (EmployeeId, EffectiveFrom) VALUES (@id, @from)", ("@id", employeeId), ("@from", from));
        foreach (var (code, amount) in new[] { ("BASIC", basic), ("HRA", hra), ("CONVEYANCE", conveyance) })
            if (amount != 0)
                _db.Insert("INSERT INTO dbo.SalaryStructureLine (SalaryStructureId, PayComponentId, MonthlyAmount) SELECT @s, PayComponentId, @amount FROM dbo.PayComponent WHERE Code = @code",
                    ("@s", structure), ("@amount", amount), ("@code", code));
        _db.Audit(user, "SalaryStructure", structure, "Add", $"Gross {basic + hra + conveyance:0.00} from {from:dd-MMM-yyyy}");
    });

    // ---- Attendance and leave
    public List<AttendanceRow> Attendance(DateOnly month) => _db.Query("""
        SELECT x.EmployeeId, x.EmployeeCode, x.FullName, a.AttendanceId, ISNULL(a.PaidDays, 0), ISNULL(a.UnpaidDays, 0), ISNULL(a.NonWorkingDays, 0), a.AccessDays, a.WorkLoginDays
        FROM dbo.ActiveEmployees(@month) x
        LEFT JOIN dbo.Attendance a ON a.EmployeeId = x.EmployeeId AND a.PayMonth = @month
        ORDER BY x.EmployeeCode
        """, r => new AttendanceRow(r.GetInt64(0), r.GetString(1), r.GetString(2), r.IdOrNull(3), r.GetDecimal(4), r.GetDecimal(5), r.GetDecimal(6), r.DecimalOrNull(7), r.DecimalOrNull(8)),
        ("@month", month));

    public void SaveAttendance(DateOnly month, long employeeId, decimal paid, decimal unpaid, decimal nonWorking, decimal? access, decimal? login, long user) => _db.InTransaction(() =>
    {
        (string, object?)[] values = [("@id", employeeId), ("@month", month), ("@paid", paid), ("@unpaid", unpaid), ("@off", nonWorking), ("@access", access), ("@login", login)];
        var changed = _db.Execute("""
            UPDATE dbo.Attendance SET PaidDays = @paid, UnpaidDays = @unpaid, NonWorkingDays = @off, AccessDays = @access, WorkLoginDays = @login
            WHERE EmployeeId = @id AND PayMonth = @month
            """, values);
        if (changed == 0)
            _db.Insert("INSERT INTO dbo.Attendance (EmployeeId, PayMonth, PaidDays, UnpaidDays, NonWorkingDays, AccessDays, WorkLoginDays) VALUES (@id, @month, @paid, @unpaid, @off, @access, @login)", values);
        _db.Audit(user, "Attendance", employeeId, changed == 0 ? "Add" : "Change",
            $"{month:MMM yyyy}: paid {paid:0.#}, unpaid {unpaid:0.#}, off {nonWorking:0.#}, access {access:0.#}, login {login:0.#}");
    });

    public List<LeaveRow> Leave(DateOnly month) => _db.Query("""
        SELECT l.LeaveEntryId, e.EmployeeCode, e.FullName, l.LeaveType, l.Days, l.Reason, l.RecordedBy, u.LoginName, a.LoginName
        FROM dbo.LeaveEntry l
        JOIN dbo.Employee e ON e.EmployeeId = l.EmployeeId
        JOIN dbo.AppUser u ON u.AppUserId = l.RecordedBy
        LEFT JOIN dbo.AppUser a ON a.AppUserId = l.ApprovedBy
        WHERE l.PayMonth = @month ORDER BY e.EmployeeCode, l.LeaveEntryId
        """, r => new LeaveRow(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetDecimal(4), r.GetString(5), r.GetInt64(6), r.GetString(7), r.TextOrNull(8)), ("@month", month));

    public void RecordLeave(DateOnly month, long employeeId, string type, decimal days, string reason, long user) => _db.InTransaction(() =>
    {
        var id = _db.Insert("INSERT INTO dbo.LeaveEntry (EmployeeId, PayMonth, LeaveType, Days, Reason, RecordedBy) VALUES (@id, @month, @type, @days, @reason, @user)",
            ("@id", employeeId), ("@month", month), ("@type", type), ("@days", days), ("@reason", reason.Trim()), ("@user", user));
        _db.Audit(user, "LeaveEntry", id, "Record", $"{month:MMM yyyy}: {days:0.#} days {type.ToLowerInvariant()}");
    });

    public void ApproveLeave(long id, long user) => _db.InTransaction(() =>
    {
        _db.Change("UPDATE dbo.LeaveEntry SET ApprovedBy = @user WHERE LeaveEntryId = @id AND ApprovedBy IS NULL", ("@user", user), ("@id", id));
        _db.Audit(user, "LeaveEntry", id, "Approve", "Leave approved");
    });

    // ---- Statutory rules
    public List<RateRow> Rates() => _db.Query("SELECT RuleCode, Value, EffectiveFrom, EffectiveTo FROM dbo.StatutoryRate ORDER BY RuleCode, EffectiveFrom DESC",
        r => new RateRow(r.GetString(0), r.GetDecimal(1), r.Date(2), r.DateOrNull(3)));
    public List<SlabRow> Slabs() => _db.Query("SELECT RuleCode, Gender, FromAmount, ToAmount, Rate, FixedAmount, FebruaryAmount FROM dbo.StatutorySlab WHERE EffectiveTo IS NULL ORDER BY RuleCode, Gender, FromAmount",
        r => new SlabRow(r.GetString(0), r.TextOrNull(1), r.GetDecimal(2), r.DecimalOrNull(3), r.GetDecimal(4), r.GetDecimal(5), r.DecimalOrNull(6)));

    /// <summary>Starts a new value and ends the current one the day before.</summary>
    public void AddRate(string ruleCode, decimal value, DateOnly from, long user) => _db.InTransaction(() =>
    {
        RequireOpenMonth(from);
        if (ruleCode != "PF_CEILING" && from.Day != 1) throw new PayrollException("Only the PF ceiling can change in the middle of a month.");
        _db.Change("UPDATE dbo.StatutoryRate SET EffectiveTo = @end WHERE RuleCode = @code AND EffectiveTo IS NULL AND EffectiveFrom < @from",
            ("@end", from.AddDays(-1)), ("@code", ruleCode), ("@from", from));
        var id = _db.Insert("INSERT INTO dbo.StatutoryRate (RuleCode, Value, EffectiveFrom) VALUES (@code, @value, @from)", ("@code", ruleCode), ("@value", value), ("@from", from));
        _db.Audit(user, "StatutoryRate", id, "Add", $"{ruleCode} = {value:0.####} from {from:dd-MMM-yyyy}");
    });

    private void RequireOpenMonth(DateOnly from)
    {
        var month = new DateOnly(from.Year, from.Month, 1);
        if (_db.Query("SELECT PayrollRunId FROM dbo.PayrollRun WHERE Status = 'Locked' AND PayMonth >= @month", r => r.GetInt64(0), ("@month", month)).Count > 0)
            throw new PayrollException("That date falls in or before a locked payroll. Choose a later month.");
    }

    // ---- Payroll results
    public List<RunRow> Runs() => _db.Query("""
        SELECT r.PayrollRunId, r.PayMonth, r.Status, r.PreparedBy, p.LoginName, a.LoginName, r.ApprovedAt,
               (SELECT COUNT(*) FROM dbo.Payslip s WHERE s.PayrollRunId = r.PayrollRunId),
               ISNULL((SELECT SUM(s.GrossPay) FROM dbo.Payslip s WHERE s.PayrollRunId = r.PayrollRunId), 0),
               ISNULL((SELECT SUM(s.NetPay) FROM dbo.Payslip s WHERE s.PayrollRunId = r.PayrollRunId), 0)
        FROM dbo.PayrollRun r
        JOIN dbo.AppUser p ON p.AppUserId = r.PreparedBy
        LEFT JOIN dbo.AppUser a ON a.AppUserId = r.ApprovedBy
        ORDER BY r.PayMonth DESC
        """, r => new RunRow(r.GetInt64(0), r.Date(1), r.GetString(2), r.GetInt64(3), r.GetString(4), r.TextOrNull(5), r.IsDBNull(6) ? null : r.GetDateTime(6), r.GetInt32(7), r.GetDecimal(8), r.GetDecimal(9)));

    public List<RegisterRow> Register(long runId) => _db.Query("""
        SELECT p.PayslipId, e.EmployeeId, e.EmployeeCode, e.FullName, p.PaidDays, p.GrossPay,
               SUM(CASE WHEN c.Code = 'PF_EE' THEN l.Amount ELSE 0 END), SUM(CASE WHEN c.Code = 'ESI_EE' THEN l.Amount ELSE 0 END),
               SUM(CASE WHEN c.Code = 'PT' THEN l.Amount ELSE 0 END), SUM(CASE WHEN c.Code = 'TDS' THEN l.Amount ELSE 0 END),
               p.TotalDeductions, p.NetPay, p.EmployerCost
        FROM dbo.Payslip p
        JOIN dbo.Employee e ON e.EmployeeId = p.EmployeeId
        JOIN dbo.PayslipLine l ON l.PayslipId = p.PayslipId
        JOIN dbo.PayComponent c ON c.PayComponentId = l.PayComponentId
        WHERE p.PayrollRunId = @run
        GROUP BY p.PayslipId, e.EmployeeId, e.EmployeeCode, e.FullName, p.PaidDays, p.GrossPay, p.TotalDeductions, p.NetPay, p.EmployerCost
        ORDER BY e.EmployeeCode
        """, r => new RegisterRow(r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3), r.GetDecimal(4), r.GetDecimal(5), r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8),
            r.GetDecimal(9), r.GetDecimal(10), r.GetDecimal(11), r.GetDecimal(12)), ("@run", runId));

    /// <summary>What the company owes each authority for the month.</summary>
    public List<(string Name, string Type, decimal Amount)> StatutorySummary(long runId) => _db.Query("""
        SELECT c.Name, c.Type, SUM(l.Amount) FROM dbo.PayslipLine l
        JOIN dbo.Payslip p ON p.PayslipId = l.PayslipId
        JOIN dbo.PayComponent c ON c.PayComponentId = l.PayComponentId
        WHERE p.PayrollRunId = @run AND c.Type <> 'Earning'
        GROUP BY c.PayComponentId, c.Name, c.Type ORDER BY c.PayComponentId
        """, r => (r.GetString(0), r.GetString(1), r.GetDecimal(2)), ("@run", runId));

    private const string PayslipSql = """
        SELECT p.PayslipId, e.EmployeeId, r.PayMonth, r.Status, e.EmployeeCode, e.FullName, d.Name, e.Pan, e.Uan, p.PaidDays, p.WageBase, p.GrossPay, p.TotalDeductions, p.NetPay
        FROM dbo.Payslip p
        JOIN dbo.PayrollRun r ON r.PayrollRunId = p.PayrollRunId
        JOIN dbo.Employee e ON e.EmployeeId = p.EmployeeId
        JOIN dbo.Department d ON d.DepartmentId = e.DepartmentId
        """;
    private static PayslipView ReadPayslip(DbDataReader r) => new(r.GetInt64(0), r.GetInt64(1), r.Date(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7),
        r.TextOrNull(8), r.GetDecimal(9), r.GetDecimal(10), r.GetDecimal(11), r.GetDecimal(12), r.GetDecimal(13));
    public PayslipView? Payslip(long id) => _db.Query(PayslipSql + " WHERE p.PayslipId = @id", ReadPayslip, ("@id", id)).SingleOrDefault();
    /// <summary>An employee sees a payslip only after the payroll is locked.</summary>
    public List<PayslipView> LockedPayslips(long employeeId) => _db.Query(PayslipSql + " WHERE p.EmployeeId = @id AND r.Status = 'Locked' ORDER BY r.PayMonth DESC", ReadPayslip, ("@id", employeeId));
    public List<PayslipLineView> PayslipLines(long payslipId) => _db.Query("""
        SELECT c.Name, c.Type, l.BaseAmount, l.RateUsed, l.Amount FROM dbo.PayslipLine l
        JOIN dbo.PayComponent c ON c.PayComponentId = l.PayComponentId WHERE l.PayslipId = @id ORDER BY c.PayComponentId
        """, r => new PayslipLineView(r.GetString(0), r.GetString(1), r.GetDecimal(2), r.DecimalOrNull(3), r.GetDecimal(4)), ("@id", payslipId));

    // ---- Users and audit
    public List<UserRow> Users() => _db.Query("""
        SELECT u.AppUserId, u.LoginName, u.PasswordHash, u.Role, u.EmployeeId, e.FullName
        FROM dbo.AppUser u LEFT JOIN dbo.Employee e ON e.EmployeeId = u.EmployeeId WHERE u.IsDeleted = 0 ORDER BY u.LoginName
        """, r => new UserRow(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.IdOrNull(4), r.TextOrNull(5)));

    public void AddEmployeeLogin(string login, string passwordHash, long employeeId, long user) => _db.InTransaction(() =>
        _db.Audit(user, "AppUser", _db.Insert("INSERT INTO dbo.AppUser (LoginName, PasswordHash, Role, EmployeeId) VALUES (@login, @hash, 'Employee', @id)",
            ("@login", login.Trim()), ("@hash", passwordHash), ("@id", employeeId)), "Add", $"Login {login.Trim()}"));

    /// <summary>Works only while the account has never had a password.</summary>
    public void SetFirstPassword(long userId, string passwordHash) => _db.InTransaction(() =>
    {
        _db.Change("UPDATE dbo.AppUser SET PasswordHash = @hash WHERE AppUserId = @id AND PasswordHash = '*'", ("@hash", passwordHash), ("@id", userId));
        _db.Audit(userId, "AppUser", userId, "Set password", "First password set");
    });

    public List<AuditRow> AuditTrail() => _db.Query("""
        SELECT TOP 200 l.ChangedAt, u.LoginName, l.TableName, l.Action, l.Details
        FROM dbo.AuditLog l JOIN dbo.AppUser u ON u.AppUserId = l.AppUserId ORDER BY l.AuditLogId DESC
        """, r => new AuditRow(r.GetDateTime(0), r.GetString(1), r.GetString(2), r.GetString(3), r.TextOrNull(4)));
}

/// <summary>Turns a database refusal into a sentence the user can act on.</summary>
public static class DatabaseMessages
{
    private static readonly (string Name, string Message)[] Known =
    [
        ("CK_Employee_Pan", "PAN must be five letters, four digits and one letter."),
        ("UQ_Employee_Pan", "Another employee already has this PAN."),
        ("UQ_Employee_Code", "Another employee already has this code."),
        ("UX_Employee_Uan", "Another employee already has this UAN."),
        ("CK_Employee_Dates", "Dates must run in order: joining, resignation, exit."),
        ("CK_Employee_Pension", "A pension member must also be a PF member."),
        ("UQ_Department_Name", "That department already exists."),
        ("CK_Attendance_Days", "Paid days plus unpaid days must equal the days in the month."),
        ("CK_Attendance_Evidence", "Login days plus weekly offs, or access days, are more than the days in the month."),
        ("CK_LeaveEntry_Approver", "Leave must be approved by someone other than the person who recorded it."),
        ("CK_LeaveEntry_Days", "Leave days must be more than zero and fit within the month."),
        ("CK_AttendanceReview_Type", "Pay after the exit date cannot be accepted. Correct the attendance."),
        ("CK_AttendanceReview_Note", "Give a reason of at least 10 characters."),
        ("CK_PayrollRun_Approver", "You prepared this payroll, so someone else must approve it."),
        ("UQ_PayrollRun_Month", "This month's payroll is already locked."),
        ("UQ_AppUser_Login", "That login name is taken."),
    ];

    // Raised by our own triggers, and already written for the user.
    private static readonly string[] OwnMessages =
    [
        "Salary structure dates overlap for this employee.", "Statutory rate dates overlap for this rule.", "Slab ranges overlap for this rule.",
        "A locked payroll cannot be changed.", "Audit records cannot be changed or deleted.",
        "Every attendance exception must be reviewed by someone other than the preparer before payroll is locked.",
        "An active employee is missing from this payroll.", "Exceptions must be reviewed one at a time.", "The payroll totals do not reconcile. Recalculate the payroll.",
    ];

    public static string Explain(DbException error)
    {
        foreach (var (name, message) in Known)
            if (error.Message.Contains(name)) return message;
        return OwnMessages.FirstOrDefault(error.Message.Contains) ?? "The database refused this change. Check the values and try again.";
    }
}
