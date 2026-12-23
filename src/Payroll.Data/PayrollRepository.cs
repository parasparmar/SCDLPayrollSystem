using System.Data.Common;
using Payroll.Core;

namespace Payroll.Data;

/// <summary>Something the records do not support. Each one is reviewed on its own before payroll is locked.</summary>
public sealed record AttendanceExceptionRow(long AttendanceId, string EmployeeCode, string ExceptionType, decimal Days, string? ReviewNote, long? ReviewedBy);

/// <summary>One total, worked out from two different sources.</summary>
public sealed record ReconciliationRow(string CheckName, decimal Expected, decimal Actual, decimal Difference);

/// <summary>Reads payroll inputs and saves draft payrolls. All values are passed as parameters, never joined into SQL.</summary>
public sealed class PayrollRepository(DbConnection connection)
{
    private readonly Db _db = new(connection);

    public StatutoryRules LoadRules()
    {
        var rates = _db.Query("SELECT RuleCode, Value, EffectiveFrom, EffectiveTo FROM dbo.StatutoryRate",
            r => new StatutoryRate(r.GetString(0), r.GetDecimal(1), r.Date(2), r.DateOrNull(3)));
        var slabs = _db.Query("""
            SELECT RuleCode, Gender, FromAmount, ToAmount, Rate, FixedAmount, FebruaryAmount, EffectiveFrom, EffectiveTo
            FROM dbo.StatutorySlab
            """,
            r => new StatutorySlab(r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1)[0], r.GetDecimal(2), r.DecimalOrNull(3),
                r.GetDecimal(4), r.GetDecimal(5), r.DecimalOrNull(6), r.Date(7), r.DateOrNull(8)));
        return new StatutoryRules(rates, slabs);
    }

    /// <summary>One input per active employee with attendance. Check <see cref="LoadMissing"/> for anyone left out.</summary>
    public IReadOnlyList<PayrollInput> LoadInputs(DateOnly payMonth)
    {
        var taxYearStart = new DateOnly(payMonth.Month >= 4 ? payMonth.Year : payMonth.Year - 1, 4, 1);

        var salary = _db.Query("""
            SELECT s.EmployeeId, c.Code, l.MonthlyAmount, c.IsExcludedFromWages
            FROM dbo.SalaryStructure s
            JOIN dbo.SalaryStructureLine l ON l.SalaryStructureId = s.SalaryStructureId
            JOIN dbo.PayComponent c ON c.PayComponentId = l.PayComponentId
            WHERE s.EffectiveFrom <= @month AND (s.EffectiveTo IS NULL OR s.EffectiveTo >= @month)
            ORDER BY c.PayComponentId
            """,
            r => (EmployeeId: r.GetInt64(0), Line: new SalaryLine(r.GetString(1), r.GetDecimal(2), r.GetBoolean(3))),
            ("@month", payMonth)).ToLookup(x => x.EmployeeId, x => x.Line);

        var yearToDate = _db.Query("""
            SELECT p.EmployeeId, SUM(p.GrossPay), SUM(ISNULL(t.Amount, 0))
            FROM dbo.Payslip p
            JOIN dbo.PayrollRun r ON r.PayrollRunId = p.PayrollRunId
            LEFT JOIN (SELECT l.PayslipId, l.Amount FROM dbo.PayslipLine l
                       JOIN dbo.PayComponent c ON c.PayComponentId = l.PayComponentId WHERE c.Code = 'TDS') t
                   ON t.PayslipId = p.PayslipId
            WHERE r.PayMonth >= @start AND r.PayMonth < @month
            GROUP BY p.EmployeeId
            """,
            r => (EmployeeId: r.GetInt64(0), Gross: r.GetDecimal(1), Tax: r.GetDecimal(2)),
            ("@start", taxYearStart), ("@month", payMonth)).ToDictionary(x => x.EmployeeId);

        return _db.Query("""
            SELECT e.EmployeeId, e.EmployeeCode, e.Gender, a.PaidDays, e.IsPfMember, e.IsPensionMember, e.IsEsiCovered
            FROM dbo.ActiveEmployees(@month) x
            JOIN dbo.Employee e ON e.EmployeeId = x.EmployeeId
            JOIN dbo.Attendance a ON a.EmployeeId = e.EmployeeId AND a.PayMonth = @month
            ORDER BY e.EmployeeCode
            """,
            r =>
            {
                var id = r.GetInt64(0);
                var ytd = yearToDate.GetValueOrDefault(id);
                return new PayrollInput
                {
                    EmployeeCode = r.GetString(1), Gender = r.GetString(2)[0], PayMonth = payMonth, PaidDays = r.GetDecimal(3),
                    IsPfMember = r.GetBoolean(4), IsPensionMember = r.GetBoolean(5), IsEsiCovered = r.GetBoolean(6),
                    Salary = salary[id].ToList(), YearToDateGross = ytd.Gross, YearToDateTax = ytd.Tax
                };
            },
            ("@month", payMonth));
    }

    /// <summary>Active employees who have no attendance record, and so would be left out of payroll.</summary>
    public IReadOnlyList<string> LoadMissing(DateOnly payMonth) => _db.Query("""
        SELECT x.EmployeeCode FROM dbo.ActiveEmployees(@month) x
        WHERE NOT EXISTS (SELECT 1 FROM dbo.Attendance a WHERE a.EmployeeId = x.EmployeeId AND a.PayMonth = @month)
        ORDER BY x.EmployeeCode
        """, r => r.GetString(0), ("@month", payMonth));

    public IReadOnlyList<ReconciliationRow> LoadReconciliation(long payrollRunId) => _db.Query("""
        SELECT CheckName, Expected, Actual, Difference FROM dbo.PayrollReconciliation
        WHERE PayrollRunId = @id ORDER BY SortOrder
        """, r => new ReconciliationRow(r.GetString(0), r.GetDecimal(1), r.GetDecimal(2), r.GetDecimal(3)), ("@id", payrollRunId));

    /// <summary>Saves a draft payroll, replacing any earlier draft for the month. Everything is saved, or nothing is.</summary>
    public long SaveDraft(DateOnly payMonth, long preparedBy, IEnumerable<PayslipResult> payslips) => _db.InTransaction(() =>
    {
        const string draft = "FROM dbo.PayrollRun WHERE PayMonth = @month AND Status = 'Draft'";
        _db.Execute($"DELETE FROM dbo.PayslipLine WHERE PayslipId IN (SELECT PayslipId FROM dbo.Payslip WHERE PayrollRunId IN (SELECT PayrollRunId {draft}))", ("@month", payMonth));
        _db.Execute($"DELETE FROM dbo.Payslip WHERE PayrollRunId IN (SELECT PayrollRunId {draft})", ("@month", payMonth));
        _db.Execute($"DELETE {draft}", ("@month", payMonth));

        var runId = _db.Insert("INSERT INTO dbo.PayrollRun (PayMonth, PreparedBy) VALUES (@month, @user)", ("@month", payMonth), ("@user", preparedBy));
        var count = 0;
        foreach (var slip in payslips)
        {
            count++;
            var slipId = _db.Insert("""
                INSERT INTO dbo.Payslip (PayrollRunId, EmployeeId, PaidDays, GrossPay, WageBase, TotalDeductions, NetPay, EmployerCost)
                SELECT @run, EmployeeId, @days, @gross, @wages, @deductions, @net, @cost FROM dbo.Employee WHERE EmployeeCode = @code
                """, ("@run", runId), ("@days", slip.PaidDays), ("@gross", slip.GrossPay), ("@wages", slip.WageBase),
                ("@deductions", slip.TotalDeductions), ("@net", slip.NetPay), ("@cost", slip.EmployerCost), ("@code", slip.EmployeeCode));

            foreach (var line in slip.Lines)
                _db.Insert("""
                    INSERT INTO dbo.PayslipLine (PayslipId, PayComponentId, BaseAmount, RateUsed, Amount)
                    SELECT @slip, PayComponentId, @base, @rate, @amount FROM dbo.PayComponent WHERE Code = @code
                    """, ("@slip", slipId), ("@base", line.BaseAmount), ("@rate", line.RateUsed), ("@amount", line.Amount), ("@code", line.Code));
        }
        _db.Audit(preparedBy, "PayrollRun", runId, "Calculate", $"{payMonth:MMMM yyyy}: draft with {count} payslips");
        return runId;
    });

    public IReadOnlyList<AttendanceExceptionRow> LoadExceptions(DateOnly payMonth) => _db.Query("""
        SELECT x.AttendanceId, e.EmployeeCode, x.ExceptionType, x.Days, x.ReviewNote, x.ReviewedBy
        FROM dbo.AttendanceException x
        JOIN dbo.Employee e ON e.EmployeeId = x.EmployeeId
        WHERE x.PayMonth = @month
        ORDER BY e.EmployeeCode, x.ExceptionType
        """,
        r => new AttendanceExceptionRow(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetDecimal(3),
            r.TextOrNull(4), r.IdOrNull(5)),
        ("@month", payMonth));

    /// <summary>Accepts one exception, with the reason. There is deliberately no method that accepts several.</summary>
    public void Review(AttendanceExceptionRow item, long reviewedBy, string note) => _db.InTransaction(() =>
    {
        var id = _db.Insert("""
            INSERT INTO dbo.AttendanceReview (AttendanceId, ExceptionType, DaysReviewed, Note, ReviewedBy)
            VALUES (@id, @type, @days, @note, @user)
            """, ("@id", item.AttendanceId), ("@type", item.ExceptionType), ("@days", item.Days), ("@note", note), ("@user", reviewedBy));
        _db.Audit(reviewedBy, "AttendanceReview", id, "Review", $"{item.EmployeeCode} {item.ExceptionType}, {item.Days:0.#} days: {note}");
    });

    /// <summary>Approves and locks a payroll. The database refuses if anyone is missing, an exception is open, or totals differ.</summary>
    public void Lock(long payrollRunId, long approvedBy) => _db.InTransaction(() =>
    {
        _db.Change("UPDATE dbo.PayrollRun SET Status = 'Locked', ApprovedBy = @user, ApprovedAt = SYSUTCDATETIME() WHERE PayrollRunId = @id AND Status = 'Draft'",
            ("@user", approvedBy), ("@id", payrollRunId));
        _db.Audit(approvedBy, "PayrollRun", payrollRunId, "Lock", "Approved and locked");
    });
}
