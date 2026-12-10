using System.Text.Json;

namespace AuditAnalytics.Edgar;

/// <summary>Which frame to fetch: https://data.sec.gov/api/xbrl/frames/{taxonomy}/{tag}/{unit}/{period}.json</summary>
public sealed record FrameRequest(string Taxonomy, string Tag, string Unit, string Period)
{
    public Uri Url => new($"https://data.sec.gov/api/xbrl/frames/{Taxonomy}/{Tag}/{Unit}/{Period}.json");

    public string CacheName => $"{Taxonomy}_{Tag}_{Unit}_{Period}.json";
}

/// <summary>One reported value of one filer in a frame.</summary>
public sealed record FrameFact(long Cik, string EntityName, decimal Value);

/// <summary>A parsed frame: one value of one concept per filer for one period.</summary>
public sealed record XbrlFrame(string Taxonomy, string Tag, string Unit, string Period, string Label, IReadOnlyList<FrameFact> Facts)
{
    /// <summary>
    /// Parses the frames response. Schema checked against a live response on 2026-12-10:
    /// taxonomy, tag, ccp, uom, label, description, pts, and data[] of { accn, cik, entityName, loc, end, val }.
    /// </summary>
    public static XbrlFrame Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var facts = root.GetProperty("data").EnumerateArray()
            .Select(f => new FrameFact(f.GetProperty("cik").GetInt64(), f.GetProperty("entityName").GetString() ?? string.Empty, f.GetProperty("val").GetDecimal()))
            .ToList();

        var declared = root.GetProperty("pts").GetInt32();
        if (declared != facts.Count)
        {
            throw new FormatException($"The frame declares {declared} points but contains {facts.Count}.");
        }

        return new XbrlFrame(
            root.GetProperty("taxonomy").GetString()!,
            root.GetProperty("tag").GetString()!,
            root.GetProperty("uom").GetString()!,
            root.GetProperty("ccp").GetString()!,
            root.GetProperty("label").GetString() ?? string.Empty,
            facts);
    }
}
