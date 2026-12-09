using System.Globalization;
using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Csv;
using AuditAnalytics.Evaluation;
using AuditAnalytics.Generator;

const string Usage = """
    Usage:
      audit-analytics generate --seed <n> --out <directory> [--scenario clean|default|hard] [--size full|small] [--fabricated-share <0..1>]

      audit-analytics analyze --ledger <ledger.csv>
      audit-analytics evaluate --out <directory>

    generate writes ledger.csv, ground_truth/ground_truth.csv and manifest.json to <directory>.
    analyze runs every detector on a ledger and prints a summary (it never reads ground truth).
    evaluate runs the frozen evaluation protocol (ADR-0018) and writes evaluation.md, evaluation.json and per_ledger.csv.
    """;

try
{
    return args switch
    {
        ["generate", .. var rest] => await GenerateAsync(ParseOptions(rest)),
        ["analyze", .. var rest] => await AnalyzeAsync(ParseOptions(rest)),
        ["evaluate", .. var rest] => await EvaluateAsync(ParseOptions(rest)),
        _ => Fail("Unknown or missing command."),
    };
}
catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or LedgerFormatException or FileNotFoundException)
{
    return Fail(ex.Message);
}

static async Task<int> GenerateAsync(Dictionary<string, string> options)
{
    var seed = ulong.Parse(Required(options, "--seed"), NumberStyles.None, CultureInfo.InvariantCulture);
    var output = Required(options, "--out");
    var config = GeneratorConfig.ForScenario(options.GetValueOrDefault("--scenario", "default"));

    config = options.GetValueOrDefault("--size", "full") switch
    {
        "full" => config,
        "small" => config.Small(),
        var size => throw new ArgumentException($"Unknown size '{size}'. Use full or small."),
    };

    if (options.TryGetValue("--fabricated-share", out var share))
    {
        config = config with { FabricatedAmountShare = double.Parse(share, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture) };
    }

    var unknown = options.Keys.Except(["--seed", "--out", "--scenario", "--size", "--fabricated-share"]).ToArray();
    if (unknown.Length > 0)
    {
        throw new ArgumentException($"Unknown option(s): {string.Join(", ", unknown)}");
    }

    var ledger = LedgerGenerator.Generate(config, seed);
    await GeneratedLedgerWriter.WriteAsync(ledger, output, CancellationToken.None);

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"Wrote {ledger.Entries.Count} entries and {ledger.GroundTruth.Count} labels (scenario '{config.Scenario}', seed {seed}) to {Path.GetFullPath(output)}"));
    return 0;
}

static async Task<int> AnalyzeAsync(Dictionary<string, string> options)
{
    var path = Required(options, "--ledger");
    var unknown = options.Keys.Except(["--ledger"]).ToArray();
    if (unknown.Length > 0)
    {
        throw new ArgumentException($"Unknown option(s): {string.Join(", ", unknown)}");
    }

    var ledger = new List<JournalEntry>();
    using (var reader = new StreamReader(path))
    {
        await foreach (var entry in LedgerCsvReader.ReadAsync(reader, CancellationToken.None))
        {
            ledger.Add(entry);
        }
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{ledger.Count} entries read from {path}"));
    Console.WriteLine();
    Console.WriteLine($"{"Detector",-20} {"Population",10} {"Findings",9}  Warnings");
    foreach (var detector in DetectorCatalog.Create(DetectorOptions.Default))
    {
        var result = detector.Run(ledger);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{result.DetectorId,-20} {result.PopulationCount,10} {result.Findings.Count,9}  {result.Warnings.Count}"));
        if (result is BenfordResult benford)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{"",-20} first digit MAD {benford.FirstDigit.Mad:0.0000} ({benford.FirstDigit.Conformity}), first two digits MAD {benford.FirstTwoDigits.Mad:0.0000} ({benford.FirstTwoDigits.Conformity}), {benford.Spikes.Count} spikes"));
        }
    }

    return 0;
}

static async Task<int> EvaluateAsync(Dictionary<string, string> options)
{
    var output = Required(options, "--out");
    var unknown = options.Keys.Except(["--out"]).ToArray();
    if (unknown.Length > 0)
    {
        throw new ArgumentException($"Unknown option(s): {string.Join(", ", unknown)}");
    }

    // The protocol is frozen (ADR-0018): no option changes seeds, scenarios or parameters.
    var settings = new EvaluationSettings();
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"Evaluating {settings.Scenarios.Count} scenarios and {settings.BenfordFabricatedShares.Count} Benford shares on {settings.Seeds.Count} seeds each..."));

    var run = EvaluationRunner.Run(settings);
    var summary = EvaluationAggregator.Summarise(run);
    await EvaluationReportWriter.WriteAsync(run, summary, output, CancellationToken.None);

    Console.WriteLine($"Wrote evaluation.md, evaluation.json and per_ledger.csv to {Path.GetFullPath(output)}");
    return 0;
}

static Dictionary<string, string> ParseOptions(string[] args)
{
    if (args.Length % 2 != 0)
    {
        throw new ArgumentException("Every option needs a value.");
    }

    var options = new Dictionary<string, string>(StringComparer.Ordinal);
    for (var i = 0; i < args.Length; i += 2)
    {
        if (!args[i].StartsWith("--", StringComparison.Ordinal) || !options.TryAdd(args[i], args[i + 1]))
        {
            throw new ArgumentException($"Invalid or repeated option '{args[i]}'.");
        }
    }

    return options;
}

static string Required(Dictionary<string, string> options, string name) =>
    options.TryGetValue(name, out var value) ? value : throw new ArgumentException($"Missing required option {name}.");

int Fail(string message)
{
    Console.Error.WriteLine(message);
    Console.Error.WriteLine(Usage);
    return 2;
}
