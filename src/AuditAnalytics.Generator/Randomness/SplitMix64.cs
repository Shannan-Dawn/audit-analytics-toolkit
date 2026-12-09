namespace AuditAnalytics.Generator.Randomness;

/// <summary>
/// SplitMix64 (Vigna, 2015; public domain reference at https://prng.di.unimi.it/).
/// Used only to expand a 64-bit seed into the 256-bit state of
/// <see cref="Xoshiro256StarStar"/>, as the reference authors recommend.
/// </summary>
public struct SplitMix64(ulong seed)
{
    private ulong _state = seed;

    public ulong Next()
    {
        unchecked
        {
            var z = _state += 0x9e3779b97f4a7c15UL;
            z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9UL;
            z = (z ^ (z >> 27)) * 0x94d049bb133111ebUL;
            return z ^ (z >> 31);
        }
    }
}
