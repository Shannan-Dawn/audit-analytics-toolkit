using System.Globalization;
using AuditAnalytics.Generator;

const string Usage = """
    Usage:
      audit-analytics generate --seed <n> --out <directory> [--scenario clean|default|hard] [--size full|small] [--fabricated-share <0..1>]

    Writes ledger.csv, ground_truth/ground_truth.csv and manifest.json to <directory>.
    """;

try
{
    return args is ["generate", .. var rest] ? await GenerateAsync(ParseOptions(rest)) : Fail("Unknown or missing command.");
}
catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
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
