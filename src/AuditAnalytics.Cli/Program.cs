using System.Globalization;
using AuditAnalytics.Core.Detection;
using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Core.Sampling;
using AuditAnalytics.Csv;
using AuditAnalytics.Edgar;
using AuditAnalytics.Evaluation;
using AuditAnalytics.Generator;
using AuditAnalytics.Generator.Randomness;
using AuditAnalytics.Reporting;

const string Usage = """
    Usage:
      audit-analytics generate --seed <n> --out <directory> [--scenario clean|default|hard] [--size full|small] [--fabricated-share <0..1>]

      audit-analytics analyze --ledger <ledger.csv> [--working-paper <out.xlsx|out.md>] [--prepared-by <name>]
      audit-analytics evaluate --out <directory>
      audit-analytics edgar-benford --out <directory>
      audit-analytics sample --ledger <ledger.csv> --tolerable <amount> [--confidence 0.95] [--series PI] [--seed <n>] [--out <selection.csv>]

    generate writes ledger.csv, ground_truth/ground_truth.csv and manifest.json to <directory>.
    analyze runs every detector on a ledger and prints a summary (it never reads ground truth); optionally writes a working paper.
    sample plans a monetary-unit sample (zero expected misstatement) of one document series and selects it systematically from a seeded random start.
    edgar-benford downloads five SEC EDGAR XBRL frames (cached in data/edgar/) and writes edgar_benford.md; needs SEC_USER_AGENT in .env.
    evaluate runs the frozen evaluation protocol (ADR-0018) and writes evaluation.md, evaluation.json and per_ledger.csv.
    """;

try
{
    return args switch
    {
        ["generate", .. var rest] => await GenerateAsync(ParseOptions(rest)),
        ["analyze", .. var rest] => await AnalyzeAsync(ParseOptions(rest)),
        ["evaluate", .. var rest] => await EvaluateAsync(ParseOptions(rest)),
        ["sample", .. var rest] => await SampleAsync(ParseOptions(rest)),
        ["edgar-benford", .. var rest] => await EdgarBenfordAsync(ParseOptions(rest)),
        _ => Fail("Unknown or missing command."),
    };
}
catch (Exception ex) when (ex is HttpRequestException or ArgumentException or FormatException or OverflowException or LedgerFormatException or FileNotFoundException)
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
    var unknown = options.Keys.Except(["--ledger", "--working-paper", "--prepared-by"]).ToArray();
    if (unknown.Length > 0)
    {
        throw new ArgumentException($"Unknown option(s): {string.Join(", ", unknown)}");
    }

    LedgerAnalysis analysis;
    await using (var file = File.OpenRead(path))
    {
        analysis = await LedgerAnalyzer.AnalyzeAsync(file, path, DetectorOptions.Default, CancellationToken.None);
    }

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{analysis.Ledger.EntryCount} entries read from {path} (SHA-256 {analysis.Ledger.Sha256})"));
    Console.WriteLine();
    Console.WriteLine($"{"Ref",-7} {"Detector",-20} {"Population",10} {"Findings",9}  Warnings");
    foreach (var test in analysis.Tests)
    {
        if (test.Result is not { } result)
        {
            Console.WriteLine($"{test.Reference,-7} {test.Descriptor.Id,-20} not applicable: {test.NotApplicableReason}");
            continue;
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{test.Reference,-7} {result.DetectorId,-20} {result.PopulationCount,10} {result.Findings.Count,9}  {result.Warnings.Count}"));
        if (result is BenfordResult benford)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{"",-28} first digit MAD {benford.FirstDigit.Mad:0.0000} ({benford.FirstDigit.Conformity}), first two digits MAD {benford.FirstTwoDigits.Mad:0.0000} ({benford.FirstTwoDigits.Conformity}), {benford.Spikes.Count} spikes"));
        }
    }

    if (options.TryGetValue("--working-paper", out var output))
    {
        var context = new WorkingPaperContext(options.GetValueOrDefault("--prepared-by", string.Empty), DateOnly.FromDateTime(DateTime.UtcNow));
        switch (Path.GetExtension(output).ToUpperInvariant())
        {
            case ".XLSX":
                await using (var stream = File.Create(output))
                {
                    ExcelWorkingPaper.Write(analysis, context, stream);
                }

                break;
            case ".MD":
                await File.WriteAllTextAsync(output, MarkdownWorkingPaper.Write(analysis, context));
                break;
            default:
                throw new ArgumentException("--working-paper must end in .xlsx or .md.");
        }

        Console.WriteLine();
        Console.WriteLine($"Wrote working paper to {Path.GetFullPath(output)}");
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

static async Task<int> SampleAsync(Dictionary<string, string> options)
{
    var path = Required(options, "--ledger");
    var tolerable = decimal.Parse(Required(options, "--tolerable"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    var confidence = double.Parse(options.GetValueOrDefault("--confidence", "0.95"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    var series = Enum.Parse<DocumentSeries>(options.GetValueOrDefault("--series", "PI"), ignoreCase: false);
    var seed = ulong.Parse(options.GetValueOrDefault("--seed", "1"), NumberStyles.None, CultureInfo.InvariantCulture);
    var unknown = options.Keys.Except(["--ledger", "--tolerable", "--confidence", "--series", "--seed", "--out"]).ToArray();
    if (unknown.Length > 0)
    {
        throw new ArgumentException($"Unknown option(s): {string.Join(", ", unknown)}");
    }

    var items = new List<MusItem>();
    using (var reader = new StreamReader(path))
    {
        await foreach (var entry in LedgerCsvReader.ReadAsync(reader, CancellationToken.None))
        {
            if (entry.Series == series)
            {
                items.Add(new MusItem(entry.EntryId, entry.Amount));
            }
        }
    }

    var population = items.Where(i => i.BookValue > 0m).Sum(i => i.BookValue);
    var plan = MonetaryUnitSampling.Plan(population, tolerable, confidence);

    // The random start is printed so the selection can be documented and re-performed.
    var start = Math.Round((decimal)new Xoshiro256StarStar(seed).NextDouble() * plan.Interval, 2, MidpointRounding.ToZero);
    var selection = MonetaryUnitSampling.Select(items, plan, start);

    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"Population: {items.Count} {series} entries, book value {DetectionHelpers.Money(population)}"));
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"Tolerable misstatement {DetectionHelpers.Money(tolerable)}, confidence {confidence:0.##%}, reliability factor {plan.ReliabilityFactor:0.0000} (zero expected misstatement)"));
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"Sample size {plan.SampleSize}, interval {DetectionHelpers.Money(plan.Interval)}, random start {DetectionHelpers.Money(start)} (seed {seed})"));
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"Selected {selection.Count} entries for {selection.Sum(s => s.Hits)} selection points; {selection.Count(s => s.IsKeyItem)} key item(s) of at least the interval cover several points"));

    if (options.TryGetValue("--out", out var output))
    {
        await using var writer = new StreamWriter(output);
        await writer.WriteAsync("entry_id,book_value,hits,key_item\n");
        foreach (var s in selection)
        {
            await writer.WriteAsync(string.Create(CultureInfo.InvariantCulture,
                $"{CsvRecordWriter.Escape(s.Item.Id)},{s.Item.BookValue:0.00},{s.Hits},{(s.IsKeyItem ? "yes" : "no")}\n"));
        }

        Console.WriteLine($"Wrote the selection to {Path.GetFullPath(output)}");
    }

    return 0;
}

static async Task<int> EdgarBenfordAsync(Dictionary<string, string> options)
{
    var output = Required(options, "--out");
    var unknown = options.Keys.Except(["--out"]).ToArray();
    if (unknown.Length > 0)
    {
        throw new ArgumentException($"Unknown option(s): {string.Join(", ", unknown)}");
    }

    var userAgent = DotEnv.Get("SEC_USER_AGENT", ".env") ?? string.Empty;
    using var http = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All });
    var client = new EdgarClient(http, userAgent, Path.Combine("data", "edgar"), TimeProvider.System);

    var results = new List<FrameBenford>();
    foreach (var request in EdgarBenford.Frames)
    {
        var (frame, source) = await client.GetFrameAsync(request, CancellationToken.None);
        Console.WriteLine($"{request.Tag} {request.Period}: {frame.Facts.Count} filers{(source.FromCache ? " (cached)" : string.Empty)}");
        results.Add(EdgarBenford.Analyse(frame, source));
    }

    Directory.CreateDirectory(output);
    var path = Path.Combine(output, "edgar_benford.md");
    await File.WriteAllTextAsync(path, EdgarBenford.Report(results, "dotnet run --project src/AuditAnalytics.Cli -c Release -- edgar-benford --out results"));
    Console.WriteLine($"Wrote {Path.GetFullPath(path)}");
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
