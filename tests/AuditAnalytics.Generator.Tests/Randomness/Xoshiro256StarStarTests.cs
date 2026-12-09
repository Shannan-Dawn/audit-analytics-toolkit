using AuditAnalytics.Generator.Randomness;

namespace AuditAnalytics.Generator.Tests.Randomness;

public sealed class Xoshiro256StarStarTests
{
    // Test vectors produced by compiling the reference C code from
    // https://prng.di.unimi.it/ (splitmix64.c, xoshiro256starstar.c).
    // See docs/DECISIONS.md ADR-0012.
    [Fact]
    public void SplitMix64_matches_reference_output_for_seed_0()
    {
        var splitMix = new SplitMix64(0);

        ulong[] actual = [splitMix.Next(), splitMix.Next(), splitMix.Next()];

        actual.Should().Equal(16294208416658607535UL, 7960286522194355700UL, 487617019471545679UL);
    }

    [Fact]
    public void Xoshiro_seeded_via_SplitMix64_matches_reference_output_for_seed_42()
    {
        var rng = new Xoshiro256StarStar(42);

        var actual = Enumerable.Range(0, 5).Select(_ => rng.NextUInt64()).ToArray();

        actual.Should().Equal(
            1546998764402558742UL,
            6990951692964543102UL,
            12544586762248559009UL,
            17057574109182124193UL,
            18295552978065317476UL);
    }

    [Fact]
    public void Same_seed_gives_same_sequence_and_different_seeds_differ()
    {
        var a = new Xoshiro256StarStar(7);
        var b = new Xoshiro256StarStar(7);
        var c = new Xoshiro256StarStar(8);

        var seqA = Enumerable.Range(0, 100).Select(_ => a.NextUInt64()).ToArray();
        var seqB = Enumerable.Range(0, 100).Select(_ => b.NextUInt64()).ToArray();
        var seqC = Enumerable.Range(0, 100).Select(_ => c.NextUInt64()).ToArray();

        seqA.Should().Equal(seqB);
        seqA.Should().NotEqual(seqC);
    }

    [Fact]
    public void NextDouble_stays_in_unit_interval()
    {
        var rng = new Xoshiro256StarStar(1);

        var values = Enumerable.Range(0, 100_000).Select(_ => rng.NextDouble()).ToArray();

        values.Should().OnlyContain(v => v >= 0.0 && v < 1.0);
        values.Average().Should().BeApproximately(0.5, 0.01);
    }

    [Fact]
    public void NextInt_is_within_bounds_and_roughly_uniform()
    {
        var rng = new Xoshiro256StarStar(2);
        var counts = new int[6];

        for (var i = 0; i < 60_000; i++)
        {
            counts[rng.NextInt(6)]++;
        }

        // Expected 10,000 per bucket; a 5% band is > 10 standard deviations wide.
        counts.Should().OnlyContain(c => c > 9_500 && c < 10_500);
    }

    [Fact]
    public void NextInt_with_range_includes_min_and_excludes_max()
    {
        var rng = new Xoshiro256StarStar(3);

        var values = Enumerable.Range(0, 10_000).Select(_ => rng.NextInt(5, 8)).ToHashSet();

        values.Should().BeEquivalentTo([5, 6, 7]);
    }

    [Fact]
    public void NextGaussian_has_mean_0_and_standard_deviation_1()
    {
        var rng = new Xoshiro256StarStar(4);

        var values = Enumerable.Range(0, 200_000).Select(_ => rng.NextGaussian()).ToArray();
        var mean = values.Average();
        var sd = Math.Sqrt(values.Select(v => (v - mean) * (v - mean)).Average());

        mean.Should().BeApproximately(0.0, 0.01);
        sd.Should().BeApproximately(1.0, 0.01);
    }

    [Fact]
    public void NextLogNormal_has_the_requested_median()
    {
        var rng = new Xoshiro256StarStar(5);

        var values = Enumerable.Range(0, 100_001).Select(_ => rng.NextLogNormal(median: 1_000, sigma: 1.0)).Order().ToArray();

        values[50_000].Should().BeApproximately(1_000, 20);
        values.Should().OnlyContain(v => v > 0);
    }

    [Fact]
    public void PickWeighted_respects_weights()
    {
        var rng = new Xoshiro256StarStar(6);
        double[] weights = [1, 3];
        var counts = new int[2];

        for (var i = 0; i < 40_000; i++)
        {
            counts[rng.PickWeightedIndex(weights)]++;
        }

        ((double)counts[1] / counts[0]).Should().BeApproximately(3.0, 0.15);
    }

    [Fact]
    public void Argument_checks_fail_loudly()
    {
        var rng = new Xoshiro256StarStar(0);

        ((Action)(() => rng.NextInt(0))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => rng.NextInt(5, 5))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => rng.PickWeightedIndex([0, 0]))).Should().Throw<ArgumentException>();
    }
}
