namespace Payroll.Core;

/// <summary>One statutory value and the dates it is in force. A null end date means "still in force".</summary>
public sealed record StatutoryRate(string RuleCode, decimal Value, DateOnly EffectiveFrom, DateOnly? EffectiveTo = null);

/// <summary>One slab. It covers amounts above <paramref name="FromAmount"/>, up to and including <paramref name="ToAmount"/>.</summary>
public sealed record StatutorySlab(
    string RuleCode, char? Gender, decimal FromAmount, decimal? ToAmount, decimal Rate,
    decimal FixedAmount, decimal? FebruaryAmount, DateOnly EffectiveFrom, DateOnly? EffectiveTo = null);

/// <summary>A value and the share of the month (0 to 1) for which it applied.</summary>
public readonly record struct DatedPart(decimal Value, decimal ShareOfMonth);

/// <summary>Finds the rule in force for a pay month. Payslips never use "today's" rate.</summary>
public sealed class StatutoryRules(IEnumerable<StatutoryRate> rates, IEnumerable<StatutorySlab> slabs)
{
    private readonly List<StatutoryRate> _rates = rates.ToList();
    private readonly List<StatutorySlab> _slabs = slabs.ToList();

    /// <summary>Returns a value that must be the same for the whole month.</summary>
    public decimal Single(string ruleCode, DateOnly payMonth)
    {
        var parts = Parts(ruleCode, payMonth);
        if (parts.Count != 1)
            throw new PayrollException($"Rule {ruleCode} changes during {payMonth:MMMM yyyy}, which is supported only for the PF ceiling.");
        return parts[0].Value;
    }

    /// <summary>Returns every value in force during the month, each with its share of the month's days.</summary>
    public IReadOnlyList<DatedPart> Parts(string ruleCode, DateOnly payMonth)
    {
        var first = new DateOnly(payMonth.Year, payMonth.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var daysCovered = 0;
        var parts = new List<DatedPart>();

        foreach (var rate in _rates.Where(r => r.RuleCode == ruleCode).OrderBy(r => r.EffectiveFrom))
        {
            var from = rate.EffectiveFrom > first ? rate.EffectiveFrom : first;
            var to = rate.EffectiveTo is { } end && end < last ? end : last;
            if (from > to) continue;
            var days = to.DayNumber - from.DayNumber + 1;
            daysCovered += days;
            parts.Add(new DatedPart(rate.Value, (decimal)days / last.Day));
        }

        if (daysCovered != last.Day)
            throw new PayrollException($"Rule {ruleCode} does not cover every day of {payMonth:MMMM yyyy} exactly once.");
        return parts;
    }

    public IReadOnlyList<StatutorySlab> Slabs(string ruleCode, DateOnly payMonth, char? gender = null)
    {
        var first = new DateOnly(payMonth.Year, payMonth.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var found = _slabs
            .Where(s => s.RuleCode == ruleCode && (s.Gender is null || s.Gender == gender)
                        && s.EffectiveFrom <= first && (s.EffectiveTo is null || s.EffectiveTo >= last))
            .OrderBy(s => s.FromAmount).ToList();
        if (found.Count == 0)
            throw new PayrollException($"No {ruleCode} slabs are in force for {payMonth:MMMM yyyy}.");
        return found;
    }
}

/// <summary>A payroll that cannot be calculated correctly from the data given.</summary>
public sealed class PayrollException(string message) : Exception(message);
