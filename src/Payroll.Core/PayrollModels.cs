namespace Payroll.Core;

public sealed record SalaryLine(string Code, decimal MonthlyAmount, bool IsExcludedFromWages);

/// <summary>Everything needed to calculate one payslip.</summary>
public sealed record PayrollInput
{
    public required string EmployeeCode { get; init; }
    /// <summary>First day of the pay month.</summary>
    public required DateOnly PayMonth { get; init; }
    /// <summary>'M' or 'F'. Selects the professional tax slab.</summary>
    public required char Gender { get; init; }
    public required IReadOnlyList<SalaryLine> Salary { get; init; }
    public required decimal PaidDays { get; init; }
    public bool IsPfMember { get; init; } = true;
    public bool IsPensionMember { get; init; } = true;
    public bool IsEsiCovered { get; init; }
    /// <summary>Gross already paid in this tax year (April to March), before this month.</summary>
    public decimal YearToDateGross { get; init; }
    /// <summary>Income tax already deducted in this tax year, before this month.</summary>
    public decimal YearToDateTax { get; init; }
}

public enum LineType { Earning, Deduction, Employer }

/// <summary>A payslip line. The base and rate are kept so that the amount can be explained later.</summary>
public sealed record PayslipLineResult(string Code, LineType Type, decimal BaseAmount, decimal? RateUsed, decimal Amount);

public sealed record PayslipResult(string EmployeeCode, DateOnly PayMonth, decimal PaidDays, decimal WageBase, IReadOnlyList<PayslipLineResult> Lines)
{
    public decimal GrossPay => Total(LineType.Earning);
    public decimal TotalDeductions => Total(LineType.Deduction);
    public decimal NetPay => GrossPay - TotalDeductions;
    public decimal EmployerCost => GrossPay + Total(LineType.Employer);
    public decimal Amount(string code) => Lines.Where(l => l.Code == code).Sum(l => l.Amount);
    private decimal Total(LineType type) => Lines.Where(l => l.Type == type).Sum(l => l.Amount);
}
