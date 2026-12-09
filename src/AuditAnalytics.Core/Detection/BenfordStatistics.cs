using System.Globalization;
using MathNet.Numerics.Distributions;

namespace AuditAnalytics.Core.Detection;

/// <summary>MAD conformity bands (ADR-0010, provisional until checked against Nigrini 2012).</summary>
public enum BenfordConformity
{
    Close,
    Acceptable,
    MarginallyAcceptable,
    Nonconformity,
}

/// <summary>One digit (1-9) or digit pair (10-99): observed and expected share, and its z-statistic.</summary>
public sealed record BenfordRow(int Digits, int Count, double Actual, double Expected, double Z);

public sealed record BenfordTest(
    int FirstDigits,
    int Count,
    IReadOnlyList<BenfordRow> Rows,
    double Mad,
    BenfordConformity Conformity,
    double ChiSquare,
    int DegreesOfFreedom,
    double PValue);

/// <summary>The formulas behind the Benford detector, separately testable.</summary>
public static class BenfordStatistics
{
    // ADR-0010: upper bounds of Close, Acceptable and Marginally acceptable; above is Nonconformity.
    private static readonly double[] _firstDigitCutoffs = [0.006, 0.012, 0.015];
    private static readonly double[] _firstTwoDigitsCutoffs = [0.0012, 0.0018, 0.0022];

    /// <summary>Benford's expected share of leading digit(s) d: log10(1 + 1/d).</summary>
    public static double Expected(int digits) => Math.Log10(1.0 + (1.0 / digits));

    /// <summary>
    /// The first one or two significant digits, read from the decimal's text so that
    /// floating-point rounding can never turn 1000 into 999.99.
    /// </summary>
    public static int LeadingDigits(decimal amount, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        var significant = amount.ToString(CultureInfo.InvariantCulture).Replace(".", "", StringComparison.Ordinal).TrimStart('0');
        return int.Parse(significant.PadRight(count, '0')[..count], CultureInfo.InvariantCulture);
    }

    /// <param name="leadingDigits">The first one (1-9) or first two (10-99) digits of each amount.</param>
    /// <param name="firstDigits">1 for the first-digit test, 2 for the first-two-digits test.</param>
    public static BenfordTest Analyse(IReadOnlyList<int> leadingDigits, int firstDigits)
    {
        ArgumentOutOfRangeException.ThrowIfZero(leadingDigits.Count);
        var (low, high) = firstDigits switch
        {
            1 => (1, 9),
            2 => (10, 99),
            _ => throw new ArgumentOutOfRangeException(nameof(firstDigits), firstDigits, "use 1 or 2"),
        };

        var n = leadingDigits.Count;
        var counts = leadingDigits.CountBy(d => d).ToDictionary(p => p.Key, p => p.Value);
        var rows = Enumerable.Range(low, high - low + 1).Select(d =>
        {
            var count = counts.GetValueOrDefault(d);
            var actual = (double)count / n;
            var expected = Expected(d);
            return new BenfordRow(d, count, actual, expected, Z(actual, expected, n));
        }).ToList();

        var mad = rows.Average(r => Math.Abs(r.Actual - r.Expected));
        var chiSquare = rows.Sum(r => n * Math.Pow(r.Actual - r.Expected, 2) / r.Expected);
        var df = rows.Count - 1;

        return new BenfordTest(firstDigits, n, rows, mad, Classify(mad, firstDigits), chiSquare, df, ChiSquarePValue(chiSquare, df));
    }

    /// <summary>
    /// z = (|actual - expected| - 1/(2N)) / sqrt(expected (1 - expected) / N). The 1/(2N) term
    /// is a continuity correction; when it is larger than the difference, z is set to 0 instead
    /// of going negative.
    /// </summary>
    public static double Z(double actual, double expected, int n)
    {
        var numerator = Math.Max(0, Math.Abs(actual - expected) - (1.0 / (2.0 * n)));
        return numerator / Math.Sqrt(expected * (1 - expected) / n);
    }

    /// <summary>Probability of a chi-square statistic at least this large if the data followed Benford.</summary>
    public static double ChiSquarePValue(double statistic, int degreesOfFreedom) =>
        1.0 - ChiSquared.CDF(degreesOfFreedom, statistic);

    /// <summary>A MAD exactly on a cutoff falls into the worse band (same convention as R's findInterval).</summary>
    public static BenfordConformity Classify(double mad, int firstDigits)
    {
        var cutoffs = firstDigits == 1 ? _firstDigitCutoffs : _firstTwoDigitsCutoffs;
        return mad < cutoffs[0] ? BenfordConformity.Close
            : mad < cutoffs[1] ? BenfordConformity.Acceptable
            : mad < cutoffs[2] ? BenfordConformity.MarginallyAcceptable
            : BenfordConformity.Nonconformity;
    }
}
