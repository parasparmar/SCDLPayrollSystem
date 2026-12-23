namespace Payroll.Core;

/// <summary>Calculates one payslip. It has no database or screen code, so every rule can be unit tested.</summary>
public sealed class PayrollCalculator(StatutoryRules rules)
{
    public PayslipResult Calculate(PayrollInput input)
    {
        Validate(input);
        var month = input.PayMonth;
        var daysInMonth = DateTime.DaysInMonth(month.Year, month.Month);
        var lines = new List<PayslipLineResult>();

        // 1-2. Earned pay and gross
        decimal gross = 0, excluded = 0;
        foreach (var item in input.Salary)
        {
            var earned = Paise(item.MonthlyAmount * input.PaidDays / daysInMonth);
            lines.Add(new(item.Code, LineType.Earning, item.MonthlyAmount, null, earned));
            gross += earned;
            if (item.IsExcludedFromWages) excluded += earned;
        }

        // 3. Wage base, with excluded allowances above the limit added back
        var limit = rules.Single("WAGE_EXCLUSION_LIMIT", month);
        var wages = WageBase(gross, excluded, limit);

        // 4. Provident fund, pension, insurance and administration
        if (input.IsPfMember) AddProvidentFund(lines, wages, input.IsPensionMember, month);

        // 5. ESI. Coverage depends on full-month wages, so unpaid leave cannot bring someone into the scheme.
        var fullGross = input.Salary.Sum(s => s.MonthlyAmount);
        var fullWages = WageBase(fullGross, input.Salary.Where(s => s.IsExcludedFromWages).Sum(s => s.MonthlyAmount), limit);
        if (input.IsEsiCovered && fullWages <= rules.Single("ESI_CEILING", month))
        {
            AddPercent(lines, "ESI_EE", LineType.Deduction, wages, rules.Single("ESI_EMPLOYEE_RATE", month), Math.Ceiling);
            AddPercent(lines, "ESI_ER", LineType.Employer, wages, rules.Single("ESI_EMPLOYER_RATE", month), Math.Ceiling);
        }

        // 6. Professional tax
        lines.Add(new("PT", LineType.Deduction, gross, null, ProfessionalTax(gross, input.Gender, month)));

        // 7. Income tax
        lines.Add(IncomeTaxLine(input, gross, fullGross));

        // 8. Net pay
        var result = new PayslipResult(input.EmployeeCode, month, input.PaidDays, wages, lines);
        if (result.NetPay < 0)
            throw new PayrollException($"Net pay for {input.EmployeeCode} would be negative.");
        return result;
    }

    /// <summary>Gross less excluded allowances, plus any excluded amount above the limit (50% of gross).</summary>
    public static decimal WageBase(decimal gross, decimal excluded, decimal limitPercent) =>
        gross - excluded + Math.Max(0, excluded - Paise(gross * limitPercent / 100));

    private void AddProvidentFund(List<PayslipLineResult> lines, decimal wages, bool isPensionMember, DateOnly month)
    {
        // If the ceiling changes during the month, each ceiling applies for its own share of the days.
        var pfWages = Paise(rules.Parts("PF_CEILING", month).Sum(p => Math.Min(wages, p.Value) * p.ShareOfMonth));

        AddPercent(lines, "PF_EE", LineType.Deduction, pfWages, rules.Single("PF_EMPLOYEE_RATE", month), Rupee);

        var employerRate = rules.Single("PF_EMPLOYER_RATE", month);
        var employerTotal = Rupee(pfWages * employerRate / 100);
        decimal pension = 0, pensionRate = 0;
        if (isPensionMember)
        {
            pensionRate = rules.Single("PENSION_RATE", month);
            pension = Rupee(pfWages * pensionRate / 100);
            lines.Add(new("PENSION_ER", LineType.Employer, pfWages, pensionRate, pension));
        }
        lines.Add(new("PF_ER", LineType.Employer, pfWages, employerRate - pensionRate, employerTotal - pension));

        AddPercent(lines, "EDLI_ER", LineType.Employer, pfWages, rules.Single("EDLI_RATE", month), Rupee);
        AddPercent(lines, "ADMIN_ER", LineType.Employer, pfWages, rules.Single("PF_ADMIN_RATE", month), Rupee);
    }

    private decimal ProfessionalTax(decimal gross, char gender, DateOnly month)
    {
        if (gross == 0) return 0;
        var slab = rules.Slabs("PROFESSIONAL_TAX", month, gender)
            .Single(s => gross > s.FromAmount && (s.ToAmount is null || gross <= s.ToAmount));
        return month.Month == 2 ? slab.FebruaryAmount ?? slab.FixedAmount : slab.FixedAmount;
    }

    private PayslipLineResult IncomeTaxLine(PayrollInput input, decimal gross, decimal fullGross)
    {
        var month = input.PayMonth;
        var monthsLeft = month.Month >= 4 ? 16 - month.Month : 4 - month.Month; // April = 12 ... March = 1
        var yearGross = input.YearToDateGross + gross + fullGross * (monthsLeft - 1);
        var taxable = Math.Max(0, yearGross - rules.Single("STANDARD_DEDUCTION", month));
        var due = AnnualTax(taxable, month) - input.YearToDateTax;
        return new("TDS", LineType.Deduction, taxable, null, Math.Max(0, Rupee(due / monthsLeft)));
    }

    /// <summary>New-regime tax for a year, after the rebate and with cess. Surcharge and marginal relief are out of scope.</summary>
    public decimal AnnualTax(decimal taxable, DateOnly month)
    {
        var tax = rules.Slabs("INCOME_TAX", month)
            .Where(s => taxable > s.FromAmount)
            .Sum(s => (Math.Min(taxable, s.ToAmount ?? taxable) - s.FromAmount) * s.Rate / 100);
        if (taxable <= rules.Single("REBATE_INCOME_LIMIT", month))
            tax = Math.Max(0, tax - rules.Single("REBATE_MAXIMUM", month));
        return Paise(tax * (1 + rules.Single("CESS_RATE", month) / 100));
    }

    private static void AddPercent(List<PayslipLineResult> lines, string code, LineType type,
        decimal baseAmount, decimal rate, Func<decimal, decimal> round) =>
        lines.Add(new(code, type, baseAmount, rate, round(baseAmount * rate / 100)));

    private static decimal Paise(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
    private static decimal Rupee(decimal value) => Math.Round(value, 0, MidpointRounding.AwayFromZero);

    private static void Validate(PayrollInput input)
    {
        if (input.PayMonth.Day != 1) throw new PayrollException("Pay month must be the first day of a month.");
        if (input.PaidDays < 0 || input.PaidDays > DateTime.DaysInMonth(input.PayMonth.Year, input.PayMonth.Month))
            throw new PayrollException("Paid days must be between zero and the days in the month.");
        if (input.Salary.Count == 0) throw new PayrollException($"No salary structure for {input.EmployeeCode}.");
        if (input.Salary.Any(s => s.MonthlyAmount < 0)) throw new PayrollException("A salary amount cannot be negative.");
        if (input.Gender is not ('M' or 'F')) throw new PayrollException("Gender must be M or F to select a professional tax slab.");
    }
}
