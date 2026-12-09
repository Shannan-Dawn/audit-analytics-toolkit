using AuditAnalytics.Core.Calendar;
using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Generator.GroundTruth;
using AuditAnalytics.Generator.MasterData;
using AuditAnalytics.Generator.Randomness;

namespace AuditAnalytics.Generator;

/// <summary>Injection of labelled anomalies (docs/DECISIONS.md ADR-0013).</summary>
internal sealed partial class LedgerBuilder
{
    private const string Easy = "easy";
    private const string Hard = "hard";

    private string PickVariant(Xoshiro256StarStar rng) => rng.NextBool(_config.HardVariantShare) ? Hard : Easy;

    private decimal PickApprovalLimit(Xoshiro256StarStar rng) =>
        rng.NextBool(0.8) ? _config.SecondApproverLimit : _config.CfoApprovalLimit;

    private Vendor PickOrdinaryVendor(Xoshiro256StarStar rng) =>
        _vendors[rng.PickWeightedIndex(_vendors.Select(v => v.Weight).ToArray())];

    private void InjectNewPurchaseAnomalies(Xoshiro256StarStar rng)
    {
        var counts = _config.Anomalies;

        // Threshold-hugging: an amount just below an approval limit, so it escapes the extra approval.
        for (var i = 0; i < counts.ThresholdHugging; i++)
        {
            var variant = PickVariant(rng);
            var limit = PickApprovalLimit(rng);
            var share = variant == Easy ? rng.NextDouble(0.95, 0.9999) : rng.NextDouble(0.90, 0.95);
            var amount = Math.Min(limit - 0.01m, ToAmount((double)limit * share));
            var invoice = NewPurchaseInvoice(PickOrdinaryVendor(rng), rng.Pick(_workingDays), amount, rng);
            invoice.Label(AnomalyTypes.ThresholdHugging, LabelKind.Anomaly,
                $"{invoice.Amount / limit:P2} of the {limit:0} limit", variant, NextGroupId());
            _drafts.Add(invoice);
        }

        // Split purchase: one purchase above a limit, booked as 2-3 invoices that are each below it.
        for (var i = 0; i < counts.SplitPurchase; i++)
        {
            var variant = PickVariant(rng);
            var limit = PickApprovalLimit(rng);
            var parts = SplitBelowLimit(limit, rng);
            var vendor = PickOrdinaryVendor(rng);
            var firstDate = rng.Pick(_workingDays);
            var group = NextGroupId();

            foreach (var part in parts)
            {
                // Easy: all parts on one day. Hard: spread over up to five working days (about a week).
                var date = variant == Easy ? firstDate : CapToYear(BelgianWorkingDays.AddWorkingDays(firstDate, rng.NextInt(0, 6)));
                var invoice = NewPurchaseInvoice(vendor, date, part, rng);
                invoice.Label(AnomalyTypes.SplitPurchase, LabelKind.Anomaly,
                    $"{parts.Count} parts totalling {parts.Sum():0.00} against the {limit:0} limit", variant, group);
                _drafts.Add(invoice);
            }
        }

        // Account outlier: an amount far above what the account usually sees.
        var medianByAccount = _drafts
            .Where(d => d.Series == DocumentSeries.PI && d.Labels.Count == 0)
            .GroupBy(d => d.DebitAccount)
            .ToDictionary(g => g.Key, g => Median(g.Select(d => d.Amount)));

        for (var i = 0; i < counts.AccountOutlier; i++)
        {
            var variant = PickVariant(rng);
            var vendor = PickOrdinaryVendor(rng);
            var factor = (variant == Easy ? 20.0 : 5.0) * rng.NextDouble(0.9, 1.1);
            var amount = ToAmount((double)medianByAccount[vendor.Category.Account] * factor);
            var invoice = NewPurchaseInvoice(vendor, rng.Pick(_workingDays), amount, rng);
            invoice.Label(AnomalyTypes.AccountOutlier, LabelKind.Anomaly, $"{factor:0.0}x the account median", variant, NextGroupId());
            _drafts.Add(invoice);
        }
    }

    /// <summary>Total of 1.2-2.5x the limit, split into 2 or 3 parts that are each strictly below it.</summary>
    private static List<decimal> SplitBelowLimit(decimal limit, Xoshiro256StarStar rng)
    {
        while (true)
        {
            var total = ToAmount((double)limit * rng.NextDouble(1.2, 2.5));
            var count = total < limit * 1.9m ? 2 : 3;
            var weights = Enumerable.Range(0, count).Select(_ => rng.NextDouble(0.8, 1.2)).ToArray();
            var weightSum = weights.Sum();

            var parts = weights.Take(count - 1).Select(w => ToAmount((double)total * w / weightSum)).ToList();
            parts.Add(total - parts.Sum()); // last part absorbs rounding, so the parts add up exactly

            if (parts.TrueForAll(p => p < limit && p > 0))
            {
                return parts;
            }
        }
    }

    private void InjectDuplicateInvoices(Xoshiro256StarStar rng)
    {
        var candidates = _drafts
            .Where(d => d.Series == DocumentSeries.PI && d.Labels.Count == 0)
            .ToList();

        for (var i = 0; i < _config.Anomalies.DuplicateInvoice && candidates.Count > 0; i++)
        {
            var index = rng.NextInt(candidates.Count);
            var original = candidates[index];
            candidates.RemoveAt(index);

            var variant = PickVariant(rng);
            var documentDate = original.DocumentDate;
            var amount = original.Amount;
            var invoiceNumber = original.InvoiceNumber!;

            if (variant == Hard)
            {
                // Re-keyed by hand: the reference is typed differently, the date is off by up to two
                // weeks and the amount by up to one euro.
                var shifted = original.DocumentDate.AddDays(rng.NextInt(1, 15) * (rng.NextBool(0.5) ? 1 : -1));
                documentDate = shifted.Year == _year ? BelgianWorkingDays.OnOrAfter(shifted) : original.DocumentDate;
                documentDate = CapToYear(documentDate);
                var delta = ToAmount(rng.NextDouble(0.01, 1.00)) * (rng.NextBool(0.5) ? 1 : -1);
                amount = Math.Max(0.01m, amount + delta);
                invoiceNumber = MutateInvoiceNumber(invoiceNumber, rng);
            }

            var duplicate = NewPurchaseInvoice(original.Vendor!, documentDate, amount, rng);
            duplicate.InvoiceNumber = invoiceNumber;

            var group = NextGroupId();
            duplicate.Label(AnomalyTypes.DuplicateInvoice, LabelKind.Anomaly, $"duplicate of invoice {original.InvoiceNumber}", variant, group);
            original.Label(AnomalyTypes.DuplicateInvoice, LabelKind.Counterpart, $"original of duplicated invoice {original.InvoiceNumber}", variant, group);
            _drafts.Add(duplicate);
        }
    }

    /// <summary>Typical re-keying differences: separator dropped or changed, suffix added, leading zero.</summary>
    internal static string MutateInvoiceNumber(string number, Xoshiro256StarStar rng)
    {
        string[] candidates =
        [
            new string(number.Where(char.IsLetterOrDigit).ToArray()),
            number + "A",
            "0" + number,
            number.Replace('-', '/').Replace('/', '.'),
        ];

        var changed = candidates.Where(c => c != number).Distinct().ToArray();
        return rng.Pick(changed);
    }

    /// <summary>
    /// Ledger-level Benford scenario: a share of ordinary purchase invoices gets a "human-invented"
    /// amount, drawn uniformly between 100 and 10,000. Uniform amounts have first digits far from
    /// Benford's distribution (e.g. digit 1 about 11% instead of 30%). This model of invented
    /// numbers is an assumption, not an empirical finding.
    /// </summary>
    private void InjectFabricatedAmounts(Xoshiro256StarStar rng)
    {
        if (_config.FabricatedAmountShare == 0)
        {
            return;
        }

        foreach (var invoice in _drafts.Where(d => d.Series == DocumentSeries.PI && d.Labels.Count == 0))
        {
            if (rng.NextBool(_config.FabricatedAmountShare))
            {
                invoice.Amount = ToAmount(rng.NextDouble(100, 10_000));
                invoice.ApprovedBy = Approver(invoice.Amount);
                invoice.Label(AnomalyTypes.FabricatedAmounts, LabelKind.Anomaly, "amount replaced by an invented number");
            }
        }
    }

    /// <summary>Manual reclassification with a round amount (a typical sign of an estimate or a plug).</summary>
    private void InjectRoundAmountJournals(Xoshiro256StarStar rng)
    {
        for (var i = 0; i < _config.Anomalies.RoundAmount; i++)
        {
            var variant = PickVariant(rng);
            var unit = variant == Easy ? 1_000m : 100m;
            var raw = ToAmount(rng.NextLogNormal(2_000, 1.0));
            var amount = Math.Max(unit, Math.Round(raw / unit, MidpointRounding.ToEven) * unit);
            var journal = NewReclassification(rng.Pick(_workingDays), amount, rng);
            journal.Label(AnomalyTypes.RoundAmount, LabelKind.Anomaly, $"multiple of {unit:0}", variant, NextGroupId());
            _drafts.Add(journal);
        }
    }

    /// <summary>Moves an existing manual entry's posting date to a nearby weekend day or public holiday.</summary>
    private void InjectOffHoursPostings(Xoshiro256StarStar rng)
    {
        var candidates = _drafts
            .Where(d => d.Source == PostingSource.Manual && d.Labels.Count == 0)
            .ToList();

        var injected = 0;
        while (injected < _config.Anomalies.OffHoursPosting && candidates.Count > 0)
        {
            var index = rng.NextInt(candidates.Count);
            var entry = candidates[index];
            candidates.RemoveAt(index);

            var options = Enumerable.Range(-3, 7)
                .Select(offset => entry.PostingDate.AddDays(offset))
                .Where(d => d.Year == _year && d >= entry.DocumentDate && !BelgianWorkingDays.IsWorkingDay(d))
                .ToArray();
            if (options.Length == 0)
            {
                continue;
            }

            entry.PostingDate = rng.Pick(options);
            entry.Label(AnomalyTypes.OffHoursPosting, LabelKind.Anomaly,
                $"manual entry posted on a {entry.PostingDate.DayOfWeek}{(entry.PostingDate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "" : " (public holiday)")}",
                groupId: NextGroupId());
            injected++;
        }
    }

    /// <summary>Genuine purchases and journals whose amount happens to fall in the 90-100% band below a limit.</summary>
    private void LabelNaturalNearLimitAmounts()
    {
        decimal[] limits = [_config.SecondApproverLimit, _config.CfoApprovalLimit];

        foreach (var entry in _drafts.Where(d => d.Series is DocumentSeries.PI or DocumentSeries.JV && !d.HasAnomaly))
        {
            if (Array.Exists(limits, l => entry.Amount >= l * 0.90m && entry.Amount < l))
            {
                entry.Label(AnomalyTypes.ThresholdHugging, LabelKind.BenignLookalike, "genuine amount just below an approval limit");
            }
        }
    }

    private static decimal Median(IEnumerable<decimal> values)
    {
        var sorted = values.Order().ToArray();
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
