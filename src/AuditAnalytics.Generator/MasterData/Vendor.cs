using System.Globalization;
using AuditAnalytics.Generator.Randomness;

namespace AuditAnalytics.Generator.MasterData;

internal enum InvoiceNumberStyle
{
    Dashed,      // INV-1234
    YearSlash,   // 2025/0123
    Prefixed,    // F001234
    Plain,       // 1234
}

internal sealed class Vendor
{
    private int _nextInvoiceNumber;

    public Vendor(string id, string name, SpendCategory category, int paymentTermsDays, InvoiceNumberStyle style, int firstInvoiceNumber, double weight)
    {
        Id = id;
        Name = name;
        Category = category;
        PaymentTermsDays = paymentTermsDays;
        Style = style;
        _nextInvoiceNumber = firstInvoiceNumber;
        Weight = weight;
    }

    public string Id { get; }
    public string Name { get; }
    public SpendCategory Category { get; }
    public int PaymentTermsDays { get; }
    public InvoiceNumberStyle Style { get; }

    /// <summary>Relative purchase volume (Zipf-like, so a few vendors dominate).</summary>
    public double Weight { get; }

    /// <summary>Monthly fixed amount for rent/subscription vendors; null for ordinary vendors.</summary>
    public decimal? RecurringMonthlyAmount { get; init; }

    public string NextInvoiceNumber(int year)
    {
        var n = _nextInvoiceNumber++;
        return Style switch
        {
            InvoiceNumberStyle.Dashed => string.Create(CultureInfo.InvariantCulture, $"INV-{n}"),
            InvoiceNumberStyle.YearSlash => string.Create(CultureInfo.InvariantCulture, $"{year}/{n:0000}"),
            InvoiceNumberStyle.Prefixed => string.Create(CultureInfo.InvariantCulture, $"F{n:000000}"),
            InvoiceNumberStyle.Plain => n.ToString(CultureInfo.InvariantCulture),
            _ => throw new InvalidOperationException($"Unknown style {Style}"),
        };
    }
}

internal static class VendorFactory
{
    // Invented name parts. The numeric suffix in every name makes vendors visibly synthetic.
    private static readonly string[] _firstParts =
        ["Arden", "Belmo", "Corvex", "Delta", "Eskel", "Fenro", "Galva", "Helix", "Isola", "Jorvik", "Kestra", "Lumen", "Mirovo", "Norda", "Orbis", "Pallas"];

    private static readonly string[] _secondParts =
        ["Supplies", "Services", "Industries", "Logistics", "Systems", "Partners", "Trading", "Works"];

    private static readonly string[] _legalForms = ["BV", "NV", "SRL", "CommV"];

    private static readonly int[] _paymentTerms = [30, 30, 30, 45, 60];

    public static IReadOnlyList<Vendor> Create(GeneratorConfig config, Xoshiro256StarStar rng)
    {
        var vendors = new List<Vendor>(config.VendorCount);
        var categoryWeights = SpendCategory.All.Select(c => c.VendorShare).ToArray();

        for (var i = 1; i <= config.VendorCount; i++)
        {
            var category = SpendCategory.All[rng.PickWeightedIndex(categoryWeights)];
            var name = string.Create(CultureInfo.InvariantCulture,
                $"{rng.Pick(_firstParts)} {rng.Pick(_secondParts)} {i:000} {rng.Pick(_legalForms)}");

            vendors.Add(new Vendor(
                id: string.Create(CultureInfo.InvariantCulture, $"V{i:000}"),
                name: name,
                category: category,
                paymentTermsDays: rng.Pick(_paymentTerms),
                style: (InvoiceNumberStyle)rng.NextInt(4),
                firstInvoiceNumber: rng.NextInt(100, 9_000),
                weight: 1.0 / i)); // Zipf (s = 1): vendor 1 gets twice the volume of vendor 2, etc.
        }

        return vendors;
    }

    /// <summary>Rent and subscription vendors: a fixed amount every month (benign duplicate look-alikes).</summary>
    public static IReadOnlyList<Vendor> CreateRecurring(GeneratorConfig config, Xoshiro256StarStar rng)
    {
        // The amount of a recurring vendor is fixed below, so the category's distribution is not used.
        var rent = new SpendCategory("Rent", Accounts.Rent, MedianAmount: 0, Sigma: 0, VendorShare: 0, ["Monthly rent"]);
        var subscription = new SpendCategory("Subscription", Accounts.ItAndFees, MedianAmount: 0, Sigma: 0, VendorShare: 0, ["Monthly subscription"]);

        var vendors = new List<Vendor>();
        for (var i = 0; i < config.Lookalikes.RecurringVendorCount; i++)
        {
            var isRent = i == 0;
            var number = config.VendorCount + i + 1;
            // Rent is negotiated in round amounts; subscriptions are not.
            var amount = isRent
                ? Math.Round((decimal)rng.NextLogNormal(4_000, 0.3) / 50m, MidpointRounding.ToEven) * 50m
                : Math.Round((decimal)rng.NextLogNormal(600, 0.6), 2, MidpointRounding.ToEven);

            vendors.Add(new Vendor(
                id: string.Create(CultureInfo.InvariantCulture, $"V{number:000}"),
                name: string.Create(CultureInfo.InvariantCulture, $"{rng.Pick(_firstParts)} {(isRent ? "Real Estate" : "Cloud")} {number:000} NV"),
                category: isRent ? rent : subscription,
                paymentTermsDays: 30,
                style: (InvoiceNumberStyle)rng.NextInt(4),
                firstInvoiceNumber: rng.NextInt(100, 9_000),
                weight: 0)
            {
                RecurringMonthlyAmount = amount,
            });
        }

        return vendors;
    }
}
