using MathNet.Numerics.Distributions;

namespace AuditAnalytics.Core.Sampling;

/// <summary>A sampling plan: sample size and sampling interval for a population and tolerable misstatement.</summary>
public sealed record MusPlan(decimal PopulationValue, decimal TolerableMisstatement, double Confidence, double ReliabilityFactor, int SampleSize, decimal Interval);

/// <summary>A population item (for example a journal entry) with its book value.</summary>
public sealed record MusItem(string Id, decimal BookValue);

/// <summary>A selected item. <see cref="Hits"/> is the number of selection points inside it.</summary>
public sealed record MusSelection(MusItem Item, int Hits, bool IsKeyItem);

/// <summary>An audited sample item: book value versus the value the auditor supports.</summary>
public sealed record MusMisstatement(string Id, decimal BookValue, decimal AuditedValue);

/// <summary>The upper misstatement limit, built up the standard way.</summary>
public sealed record MusEvaluation(
    decimal KnownMisstatement,
    decimal ProjectedMisstatement,
    decimal BasicPrecision,
    decimal IncrementalAllowance,
    decimal UpperMisstatementLimit,
    bool SupportsTolerable);

/// <summary>
/// Monetary-unit sampling (ADR-0021) with Poisson factors, zero expected misstatement, systematic
/// selection from a documented random start, and evaluation of overstatements by the cell-free
/// (AICPA audit-guide) method: known + projected misstatement + basic precision + incremental allowance.
/// </summary>
public static class MonetaryUnitSampling
{
    /// <summary>The Poisson mean that gives at most <paramref name="errors"/> errors with probability 1 - confidence.</summary>
    public static double PoissonUpperLimit(int errors, double confidence)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(errors);
        CheckConfidence(confidence);

        // P(X <= k | m) = 1 - GammaCDF(k + 1, 1; m), so the limit is the confidence quantile of Gamma(k + 1, 1).
        return Gamma.InvCDF(errors + 1, 1.0, confidence);
    }

    public static MusPlan Plan(decimal populationValue, decimal tolerableMisstatement, double confidence)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(populationValue);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tolerableMisstatement);
        CheckConfidence(confidence);

        var factor = PoissonUpperLimit(0, confidence);
        var size = (int)Math.Ceiling((double)populationValue * factor / (double)tolerableMisstatement);
        size = Math.Max(size, 1);
        return new MusPlan(populationValue, tolerableMisstatement, confidence, factor, size, populationValue / size);
    }

    /// <summary>
    /// Selects every item that contains a selection point start, start + J, start + 2J, ...
    /// Items of at least J are always selected (key items). Items with a book value of zero or less
    /// cannot be selected by monetary units and are skipped: they need a separate procedure.
    /// </summary>
    public static IReadOnlyList<MusSelection> Select(IReadOnlyList<MusItem> items, MusPlan plan, decimal randomStart)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(plan);
        if (randomStart < 0m || randomStart >= plan.Interval)
        {
            throw new ArgumentOutOfRangeException(nameof(randomStart), "The random start must lie in [0, interval).");
        }

        var selected = new List<MusSelection>();
        var cumulative = 0m;
        var next = randomStart;
        foreach (var item in items)
        {
            if (item.BookValue <= 0m)
            {
                continue;
            }

            var end = cumulative + item.BookValue;
            var hits = 0;
            while (next < end)
            {
                hits++;
                next += plan.Interval;
            }

            if (hits > 0)
            {
                selected.Add(new MusSelection(item, hits, item.BookValue >= plan.Interval));
            }

            cumulative = end;
        }

        return selected;
    }

    public static MusEvaluation Evaluate(MusPlan plan, IReadOnlyList<MusMisstatement> found)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(found);
        if (found.Any(m => m.AuditedValue > m.BookValue || m.BookValue <= 0m || m.AuditedValue < 0m))
        {
            throw new ArgumentException("Only overstatements (0 <= audited value <= book value) can be evaluated with this method.", nameof(found));
        }

        var interval = plan.Interval;
        var known = found.Where(m => m.BookValue >= interval).Sum(m => m.BookValue - m.AuditedValue);
        var taintings = found
            .Where(m => m.BookValue < interval && m.AuditedValue < m.BookValue)
            .Select(m => (m.BookValue - m.AuditedValue) / m.BookValue)
            .OrderByDescending(t => t)
            .ToList();

        var projected = taintings.Sum(t => t * interval);
        var basic = (decimal)PoissonUpperLimit(0, plan.Confidence) * interval;
        var incremental = 0m;
        for (var k = 0; k < taintings.Count; k++)
        {
            var step = PoissonUpperLimit(k + 1, plan.Confidence) - PoissonUpperLimit(k, plan.Confidence) - 1.0;
            incremental += (decimal)step * taintings[k] * interval;
        }

        var limit = known + projected + basic + incremental;
        return new MusEvaluation(known, projected, basic, incremental, limit, limit <= plan.TolerableMisstatement);
    }

    private static void CheckConfidence(double confidence)
    {
        if (!(confidence is > 0.0 and < 1.0))
        {
            throw new ArgumentOutOfRangeException(nameof(confidence), "Confidence must lie strictly between 0 and 1.");
        }
    }
}
