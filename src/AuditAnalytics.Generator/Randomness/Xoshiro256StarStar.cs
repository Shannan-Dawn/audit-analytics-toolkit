using System.Numerics;

namespace AuditAnalytics.Generator.Randomness;

/// <summary>
/// xoshiro256** pseudo-random generator (Blackman &amp; Vigna, 2018; public domain
/// reference at https://prng.di.unimi.it/). We use our own implementation instead of
/// <see cref="Random"/> because Microsoft does not guarantee that a seeded
/// <see cref="Random"/> produces the same sequence across .NET versions, and the
/// evaluation must be reproducible bit-for-bit (docs/DECISIONS.md ADR-0012).
/// Not cryptographically secure; it does not need to be.
/// </summary>
public sealed class Xoshiro256StarStar
{
    private ulong _s0;
    private ulong _s1;
    private ulong _s2;
    private ulong _s3;

    public Xoshiro256StarStar(ulong seed)
    {
        var splitMix = new SplitMix64(seed);
        _s0 = splitMix.Next();
        _s1 = splitMix.Next();
        _s2 = splitMix.Next();
        _s3 = splitMix.Next();
    }

    public ulong NextUInt64()
    {
        unchecked
        {
            var result = BitOperations.RotateLeft(_s1 * 5, 7) * 9;
            var t = _s1 << 17;

            _s2 ^= _s0;
            _s3 ^= _s1;
            _s1 ^= _s2;
            _s0 ^= _s3;

            _s2 ^= t;
            _s3 = BitOperations.RotateLeft(_s3, 45);

            return result;
        }
    }

    /// <summary>Uniform double in [0, 1), using the top 53 bits (the precision of a double).</summary>
    public double NextDouble() => (NextUInt64() >> 11) * (1.0 / (1UL << 53));

    /// <summary>Uniform integer in [0, <paramref name="maxExclusive"/>), without modulo bias.</summary>
    public int NextInt(int maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxExclusive);

        var bound = (ulong)maxExclusive;
        // Reject the lowest (2^64 mod bound) values so every residue is equally likely.
        var threshold = unchecked(0UL - bound) % bound;
        ulong r;
        do
        {
            r = NextUInt64();
        }
        while (r < threshold);

        return (int)(r % bound);
    }

    /// <summary>Uniform integer in [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).</summary>
    public int NextInt(int minInclusive, int maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxExclusive, minInclusive);
        return minInclusive + NextInt(maxExclusive - minInclusive);
    }

    /// <summary>Uniform double in [<paramref name="min"/>, <paramref name="max"/>).</summary>
    public double NextDouble(double min, double max) => min + ((max - min) * NextDouble());

    public bool NextBool(double probabilityTrue) => NextDouble() < probabilityTrue;

    /// <summary>Standard normal draw via the Box-Muller transform.</summary>
    public double NextGaussian()
    {
        var u1 = 1.0 - NextDouble(); // in (0, 1], so Log(u1) is finite
        var u2 = NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    /// <summary>
    /// Log-normal draw parameterised by its median (= e^mu) and sigma (sd of the log).
    /// The median is easier to reason about for amounts than mu.
    /// </summary>
    public double NextLogNormal(double median, double sigma) => median * Math.Exp(sigma * NextGaussian());

    public T Pick<T>(IReadOnlyList<T> items)
    {
        ArgumentOutOfRangeException.ThrowIfZero(items.Count);
        return items[NextInt(items.Count)];
    }

    /// <summary>Index drawn with probability proportional to its (non-negative) weight.</summary>
    public int PickWeightedIndex(IReadOnlyList<double> weights)
    {
        var total = 0.0;
        foreach (var w in weights)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(w);
            total += w;
        }

        if (total <= 0)
        {
            throw new ArgumentException("At least one weight must be positive.", nameof(weights));
        }

        var target = NextDouble() * total;
        for (var i = 0; i < weights.Count; i++)
        {
            target -= weights[i];
            if (target < 0)
            {
                return i;
            }
        }

        // Floating-point rounding can leave target at ~0: return the last positive weight.
        for (var i = weights.Count - 1; ; i--)
        {
            if (weights[i] > 0)
            {
                return i;
            }
        }
    }
}
