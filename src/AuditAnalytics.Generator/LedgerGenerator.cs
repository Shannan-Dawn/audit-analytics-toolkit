using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Generator.GroundTruth;

namespace AuditAnalytics.Generator;

/// <summary>The output of one generator run: the ledger and, separately, its labels.</summary>
public sealed record GeneratedLedger(
    GeneratorConfig Config,
    ulong Seed,
    IReadOnlyList<JournalEntry> Entries,
    IReadOnlyList<GroundTruthRecord> GroundTruth);

public static class LedgerGenerator
{
    /// <summary>Generator version, recorded in every manifest. Bump it whenever output for a given seed changes.</summary>
    public const string Version = "0.1.0";

    /// <summary>
    /// Generates one fiscal year. The result depends only on (config, seed, <see cref="Version"/>).
    /// </summary>
    public static GeneratedLedger Generate(GeneratorConfig config, ulong seed)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Validate();
        return new LedgerBuilder(config, seed).Build();
    }
}
