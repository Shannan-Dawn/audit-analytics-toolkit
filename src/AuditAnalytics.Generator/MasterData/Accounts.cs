namespace AuditAnalytics.Generator.MasterData;

/// <summary>
/// Simplified accounts, with codes in the style of the public Belgian minimum chart of
/// accounts (classes 2 to 7). Not a complete or authoritative chart.
/// </summary>
internal static class Accounts
{
    public const string Equipment = "240000";
    public const string AccumulatedDepreciation = "240900";
    public const string TradeReceivables = "400000";
    public const string TradePayables = "440000";
    public const string RemunerationPayable = "455000";
    public const string AccruedCharges = "492000";
    public const string Bank = "550000";
    public const string RawMaterials = "600000";
    public const string Rent = "610100";
    public const string Maintenance = "611000";
    public const string Utilities = "612000";
    public const string ItAndFees = "613000";
    public const string Travel = "615000";
    public const string Remuneration = "620000";
    public const string Depreciation = "630000";
    public const string Revenue = "700000";
}

/// <summary>A kind of spend with its own amount distribution (log-normal: median and sigma of the log).</summary>
internal sealed record SpendCategory(
    string Name,
    string Account,
    double MedianAmount,
    double Sigma,
    double VendorShare,
    IReadOnlyList<string> Descriptions)
{
    /// <summary>
    /// Fixed a priori (ADR-0012). Medians range from ~EUR 200 to ~EUR 9,000 and sigmas from 0.5 to 1.1,
    /// so the mixture spans several orders of magnitude.
    /// </summary>
    public static IReadOnlyList<SpendCategory> All { get; } =
    [
        new("Raw materials", Accounts.RawMaterials, 2_500, 1.0, 0.25, ["Raw materials", "Purchase of materials"]),
        new("Maintenance", Accounts.Maintenance, 450, 0.9, 0.20, ["Maintenance and repairs", "Repair works"]),
        new("Utilities", Accounts.Utilities, 900, 0.5, 0.10, ["Energy invoice", "Water and energy"]),
        new("IT and fees", Accounts.ItAndFees, 1_500, 1.1, 0.20, ["IT services", "Consulting fees", "Software licences"]),
        new("Travel", Accounts.Travel, 180, 0.8, 0.20, ["Travel expenses", "Transport"]),
        new("Equipment", Accounts.Equipment, 9_000, 0.8, 0.05, ["Equipment purchase"]),
    ];
}
