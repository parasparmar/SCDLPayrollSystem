using Payroll.Core;

namespace Payroll.UnitTests;

/// <summary>The same rules as database/02_seed_rules.sql, held in memory so unit tests need no database.</summary>
internal static class TestRules
{
    private static readonly DateOnly Start = new(2026, 4, 1);

    public static StatutoryRules Create() => new(
    [
        new("PF_EMPLOYEE_RATE", 12m, Start), new("PF_EMPLOYER_RATE", 12m, Start), new("PENSION_RATE", 8.33m, Start),
        new("EDLI_RATE", 0.5m, Start), new("PF_ADMIN_RATE", 0.5m, Start),
        new("PF_CEILING", 15000m, Start, new DateOnly(2026, 9, 16)), new("PF_CEILING", 25000m, new DateOnly(2026, 9, 17)),
        new("ESI_EMPLOYEE_RATE", 0.75m, Start), new("ESI_EMPLOYER_RATE", 3.25m, Start), new("ESI_CEILING", 21000m, Start),
        new("WAGE_EXCLUSION_LIMIT", 50m, Start), new("STANDARD_DEDUCTION", 75000m, Start),
        new("REBATE_INCOME_LIMIT", 1200000m, Start), new("REBATE_MAXIMUM", 60000m, Start), new("CESS_RATE", 4m, Start)
    ],
    [
        ProfTax('M', 0, 7500, 0), ProfTax('M', 7500, 10000, 175), ProfTax('M', 10000, null, 200, 300),
        ProfTax('F', 0, 25000, 0), ProfTax('F', 25000, null, 200, 300),
        Tax(0, 400000, 0), Tax(400000, 800000, 5), Tax(800000, 1200000, 10), Tax(1200000, 1600000, 15),
        Tax(1600000, 2000000, 20), Tax(2000000, 2400000, 25), Tax(2400000, null, 30)
    ]);

    private static StatutorySlab ProfTax(char gender, decimal from, decimal? to, decimal amount, decimal? february = null) =>
        new("PROFESSIONAL_TAX", gender, from, to, 0, amount, february, Start);
    private static StatutorySlab Tax(decimal from, decimal? to, decimal rate) => new("INCOME_TAX", null, from, to, rate, 0, null, Start);
}
