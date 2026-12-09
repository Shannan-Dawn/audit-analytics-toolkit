using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AuditAnalytics.Csv;
using AuditAnalytics.Generator.GroundTruth;

namespace AuditAnalytics.Generator;

/// <summary>
/// Writes a generated ledger to disk:
/// <c>ledger.csv</c> (input for the detectors), <c>ground_truth/ground_truth.csv</c>
/// (labels, never read by detectors) and <c>manifest.json</c> (how to reproduce the run).
/// </summary>
public static class GeneratedLedgerWriter
{
    public const string LedgerFileName = "ledger.csv";
    public const string GroundTruthFileName = "ground_truth/ground_truth.csv";
    public const string ManifestFileName = "manifest.json";

    private static readonly string[] _groundTruthColumns =
        ["entry_id", "series", "document_number", "anomaly_type", "kind", "variant", "group_id", "note"];

    private static readonly JsonSerializerOptions _json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    public static async Task WriteAsync(GeneratedLedger ledger, string directory, CancellationToken cancellationToken)
    {
        var ledgerPath = Path.Combine(directory, LedgerFileName);
        var groundTruthPath = Path.Combine(directory, GroundTruthFileName);
        Directory.CreateDirectory(Path.GetDirectoryName(groundTruthPath)!);

        await using (var writer = NewTextWriter(ledgerPath))
        {
            await LedgerCsvWriter.WriteAsync(ledger.Entries, writer, cancellationToken);
        }

        await using (var writer = NewTextWriter(groundTruthPath))
        {
            await WriteGroundTruthAsync(ledger.GroundTruth, writer, cancellationToken);
        }

        var manifest = new Manifest(
            GeneratorVersion: LedgerGenerator.Version,
            Seed: ledger.Seed,
            Config: ledger.Config,
            EntryCount: ledger.Entries.Count,
            LineCount: ledger.Entries.Sum(e => e.Lines.Count),
            LabelCounts: ledger.GroundTruth
                .GroupBy(g => $"{g.AnomalyType}/{KindName(g.Kind)}")
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count()),
            Sha256: new Dictionary<string, string>
            {
                [LedgerFileName] = await Sha256Async(ledgerPath, cancellationToken),
                [GroundTruthFileName] = await Sha256Async(groundTruthPath, cancellationToken),
            });

        await File.WriteAllTextAsync(Path.Combine(directory, ManifestFileName),
            JsonSerializer.Serialize(manifest, _json) + "\n", new UTF8Encoding(false), cancellationToken);
    }

    public static async Task WriteGroundTruthAsync(IEnumerable<GroundTruthRecord> records, TextWriter output, CancellationToken cancellationToken)
    {
        var csv = new CsvRecordWriter(output);
        await csv.WriteRecordAsync(_groundTruthColumns, cancellationToken);

        foreach (var r in records)
        {
            await csv.WriteRecordAsync(
            [
                r.EntryId ?? string.Empty,
                r.Series.ToString(),
                r.DocumentNumber.ToString(CultureInfo.InvariantCulture),
                r.AnomalyType,
                KindName(r.Kind),
                r.Variant ?? string.Empty,
                r.GroupId ?? string.Empty,
                r.Note,
            ], cancellationToken);
        }

        await output.FlushAsync(cancellationToken);
    }

    public static string KindName(LabelKind kind) => kind switch
    {
        LabelKind.Anomaly => "anomaly",
        LabelKind.Counterpart => "counterpart",
        LabelKind.BenignLookalike => "benign_lookalike",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    // UTF-8 without byte-order mark, LF line endings: identical bytes on every platform.
    private static StreamWriter NewTextWriter(string path) => new(path, append: false, new UTF8Encoding(false)) { NewLine = "\n" };

    private static async Task<string> Sha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
    }

    private sealed record Manifest(
        string GeneratorVersion,
        ulong Seed,
        GeneratorConfig Config,
        int EntryCount,
        int LineCount,
        IReadOnlyDictionary<string, int> LabelCounts,
        IReadOnlyDictionary<string, string> Sha256);
}
