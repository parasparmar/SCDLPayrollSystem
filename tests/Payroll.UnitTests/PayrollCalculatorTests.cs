using Payroll.Core;
using Xunit;

namespace Payroll.UnitTests;

/// <summary>Expected values were worked out by hand, not copied from the program's output.</summary>
public class PayrollCalculatorTests
{
    private readonly PayrollCalculator _calculator = new(TestRules.Create());

    // Basic 18,000 + HRA 14,000 + conveyance 8,000 = gross 40,000. Excluded 22,000 is 2,000 over the 50% limit, so wages = 20,000.
    private static PayrollInput Worked(int year, int month) => new()
    {
        EmployeeCode = "E001",
        PayMonth = new DateOnly(year, month, 1),
        Gender = 'M',
        IsEsiCovered = true,
        PaidDays = DateTime.DaysInMonth(year, month),
        Salary = [new("BASIC", 18000, false), new("HRA", 14000, true), new("CONVEYANCE", 8000, true)]
    };
    private static PayrollInput Simple(decimal basic, char gender = 'M', int month = 10) => Worked(month < 4 ? 2027 : 2026, month) with
    {
        Gender = gender,
        IsEsiCovered = false,
        Salary = [new("BASIC", basic, false)]
    };

    [Fact] // UT-01
    public void WorkedExample_October_MatchesHandCalculation()
    {
        var slip = _calculator.Calculate(Worked(2026, 10));
        Assert.Equal(40000m, slip.GrossPay);
        Assert.Equal(20000m, slip.WageBase);
        Assert.Equal(2400m, slip.Amount("PF_EE"));
        Assert.Equal(150m, slip.Amount("ESI_EE"));
        Assert.Equal(200m, slip.Amount("PT"));
        Assert.Equal(0m, slip.Amount("TDS"));
        Assert.Equal(37250m, slip.NetPay);
    }

    [Theory] // UT-02: the ceiling changed on 17 September 2026
    [InlineData(8, 1800, 37850)]   // 12% of 15,000
    [InlineData(9, 2080, 37570)]   // 12% of 17,333.33 = 15,000 x 16/30 + 20,000 x 14/30
    [InlineData(10, 2400, 37250)]  // 12% of 20,000
    public void PfUsesTheCeilingInForceForTheMonth(int month, int pf, int net)
    {
        var slip = _calculator.Calculate(Worked(2026, month));
        Assert.Equal((decimal)pf, slip.Amount("PF_EE"));
        Assert.Equal((decimal)net, slip.NetPay);
    }

    [Fact] // UT-03
    public void EmployerShare_IsSplitBetweenPensionAndPf()
    {
        var slip = _calculator.Calculate(Worked(2026, 10));
        Assert.Equal(1666m, slip.Amount("PENSION_ER"));
        Assert.Equal(734m, slip.Amount("PF_ER"));
        Assert.Equal(100m, slip.Amount("EDLI_ER"));
        Assert.Equal(100m, slip.Amount("ADMIN_ER"));
        Assert.Equal(650m, slip.Amount("ESI_ER"));
        Assert.Equal(43250m, slip.EmployerCost);
    }

    [Theory] // UT-04: at and above the ceiling
    [InlineData(25000)]
    [InlineData(60000)]
    public void PfIsCappedAtTheCeiling(int basic)
    {
        var slip = _calculator.Calculate(Simple(basic));
        Assert.Equal(3000m, slip.Amount("PF_EE"));
        Assert.Equal(2083m, slip.Amount("PENSION_ER"));
        Assert.Equal(917m, slip.Amount("PF_ER"));
    }

    [Fact] // UT-05
    public void WithoutPension_WholeEmployerShareGoesToPf()
    {
        var slip = _calculator.Calculate(Simple(60000) with { IsPensionMember = false });
        Assert.Equal(0m, slip.Amount("PENSION_ER"));
        Assert.Equal(3000m, slip.Amount("PF_ER"));
    }

    [Fact] // UT-06
    public void NonMember_HasNoPf() =>
        Assert.Equal(0m, _calculator.Calculate(Simple(9500) with { IsPfMember = false, IsPensionMember = false }).Amount("PF_EE"));

    [Theory] // UT-07: the 50% rule
    [InlineData(40000, 22000, 20000)] // over the limit, 2,000 added back
    [InlineData(40000, 20000, 20000)] // exactly at the limit
    [InlineData(40000, 10000, 30000)] // under the limit
    public void WageBase_AddsBackExcludedPayAboveHalf(int gross, int excluded, int expected) =>
        Assert.Equal((decimal)expected, PayrollCalculator.WageBase(gross, excluded, 50));

    [Theory] // UT-08: ESI limit and rounding up
    [InlineData(21000, 158)] // 157.50 rounds up
    [InlineData(21001, 0)]
    public void EsiAppliesUpToTheWageLimit(int basic, int expected) =>
        Assert.Equal((decimal)expected, _calculator.Calculate(Simple(basic) with { IsEsiCovered = true }).Amount("ESI_EE"));

    [Fact] // UT-09
    public void UnpaidLeave_DoesNotBringAnEmployeeIntoEsi() =>
        Assert.Equal(0m, _calculator.Calculate(Simple(30000) with { IsEsiCovered = true, PaidDays = 15 }).Amount("ESI_EE"));

    [Theory] // UT-10: professional tax slab edges
    [InlineData('M', 7500, 10, 0)]
    [InlineData('M', 7501, 10, 175)]
    [InlineData('M', 10000, 10, 175)]
    [InlineData('M', 10001, 10, 200)]
    [InlineData('F', 25000, 10, 0)]
    [InlineData('F', 25001, 10, 200)]
    [InlineData('M', 30000, 2, 300)]
    [InlineData('F', 30000, 2, 300)]
    [InlineData('M', 9000, 2, 175)]
    public void ProfessionalTaxFollowsTheSlabs(char gender, int gross, int month, int expected) =>
        Assert.Equal((decimal)expected, _calculator.Calculate(Simple(gross, gender, month)).Amount("PT"));

    [Theory] // UT-11: annual income tax
    [InlineData(400000, 0)]
    [InlineData(1200000, 0)]        // 60,000 tax, fully covered by the rebate
    [InlineData(1725000, 150800)]   // 145,000 + 4% cess
    [InlineData(2500000, 343200)]   // 330,000 + 4% cess
    public void AnnualTaxFollowsTheSlabs(int taxable, int expected) =>
        Assert.Equal((decimal)expected, _calculator.AnnualTax(taxable, new DateOnly(2026, 4, 1)));

    [Fact] // UT-12: twelve monthly deductions add up to the year's tax
    public void MonthlyTax_AddsUpToTheAnnualTax()
    {
        decimal gross = 0, tax = 0;
        for (var i = 0; i < 12; i++)
        {
            var month = new DateOnly(2026, 4, 1).AddMonths(i);
            var slip = _calculator.Calculate(Simple(150000) with
            {
                PayMonth = month,
                PaidDays = DateTime.DaysInMonth(month.Year, month.Month),
                YearToDateGross = gross,
                YearToDateTax = tax
            });
            if (i == 0) Assert.Equal(12567m, slip.Amount("TDS"));
            gross += slip.GrossPay;
            tax += slip.Amount("TDS");
        }
        Assert.Equal(150800m, tax);
    }

    [Fact] // UT-13
    public void UnpaidDays_ReducePayInProportion() =>
        Assert.Equal(15000m, _calculator.Calculate(Simple(31000) with { PaidDays = 15 }).GrossPay);

    [Fact] // UT-14
    public void NoPaidDays_GivesAZeroPayslip()
    {
        var slip = _calculator.Calculate(Worked(2026, 10) with { PaidDays = 0 });
        Assert.Equal(0m, slip.GrossPay);
        Assert.Equal(0m, slip.NetPay);
    }

    [Fact] // UT-15
    public void InvalidInput_IsRejected()
    {
        Assert.Throws<PayrollException>(() => _calculator.Calculate(Worked(2026, 10) with { PaidDays = 32 }));
        Assert.Throws<PayrollException>(() => _calculator.Calculate(Worked(2026, 10) with { PayMonth = new DateOnly(2026, 10, 2) }));
        Assert.Throws<PayrollException>(() => _calculator.Calculate(Worked(2026, 10) with { Salary = [] }));
    }

    [Fact] // UT-16
    public void MonthWithoutRules_IsRejected() =>
        Assert.Throws<PayrollException>(() => _calculator.Calculate(Worked(2026, 3)));

    [Fact] // UT-17
    public void OverlappingRules_AreRejected()
    {
        var rules = new StatutoryRules([new("X", 1, new DateOnly(2026, 4, 1)), new("X", 2, new DateOnly(2026, 6, 1))], []);
        Assert.Throws<PayrollException>(() => rules.Parts("X", new DateOnly(2026, 7, 1)));
    }
}
