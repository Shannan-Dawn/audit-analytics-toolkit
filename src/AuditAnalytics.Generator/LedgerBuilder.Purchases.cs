using AuditAnalytics.Core.Calendar;
using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Generator.GroundTruth;
using AuditAnalytics.Generator.MasterData;
using AuditAnalytics.Generator.Randomness;

namespace AuditAnalytics.Generator;

/// <summary>Purchase-to-pay: purchase invoices (PI) and their payments (PP).</summary>
internal sealed partial class LedgerBuilder
{
    private void GeneratePurchaseInvoices()
    {
        var rng = Rng(Stage.Purchases);
        var weights = _vendors.Select(v => v.Weight).ToArray();

        for (var i = 0; i < _config.PurchaseInvoiceCount; i++)
        {
            var vendor = _vendors[rng.PickWeightedIndex(weights)];
            var amount = SampleAmount(vendor.Category, rng);
            var isOneOff = rng.NextBool(_config.Lookalikes.OneOffLargePurchaseShare);
            if (isOneOff)
            {
                amount = ToAmount((double)amount * rng.NextDouble(8, 15));
            }

            var invoice = NewPurchaseInvoice(vendor, rng.Pick(_workingDays), amount, rng);
            if (isOneOff)
            {
                invoice.Label(AnomalyTypes.AccountOutlier, LabelKind.BenignLookalike, "legitimate one-off large purchase");
            }

            _drafts.Add(invoice);
        }

        foreach (var vendor in _recurringVendors)
        {
            for (var month = 1; month <= 12; month++)
            {
                var invoice = NewPurchaseInvoice(vendor, BelgianWorkingDays.FirstOfMonth(_year, month), vendor.RecurringMonthlyAmount!.Value, rng);
                invoice.Label(AnomalyTypes.DuplicateInvoice, LabelKind.BenignLookalike, "recurring monthly invoice with a fixed amount");
                if (invoice.Amount % 100m == 0)
                {
                    invoice.Label(AnomalyTypes.RoundAmount, LabelKind.BenignLookalike, "rent agreed as a round amount");
                }

                _drafts.Add(invoice);
            }
        }
    }

    private static decimal SampleAmount(SpendCategory category, Xoshiro256StarStar rng) =>
        ToAmount(rng.NextLogNormal(category.MedianAmount, category.Sigma));

    /// <summary>
    /// The single way a purchase invoice is created, used for clean and injected invoices
    /// alike, so injected ones cannot be told apart by clerk, description, lag or approval.
    /// </summary>
    private EntryDraft NewPurchaseInvoice(Vendor vendor, DateOnly documentDate, decimal amount, Xoshiro256StarStar rng) => new()
    {
        Series = DocumentSeries.PI,
        Source = PostingSource.Manual,
        DebitAccount = vendor.Category.Account,
        CreditAccount = Accounts.TradePayables,
        Amount = amount,
        DocumentDate = documentDate,
        PostingDate = CapToYear(BelgianWorkingDays.AddWorkingDays(documentDate, rng.NextInt(0, 6))),
        Description = $"{rng.Pick(vendor.Category.Descriptions)} - {vendor.Name}",
        CreatedBy = rng.Pick(_apClerks),
        ApprovedBy = Approver(amount),
        Vendor = vendor,
    };

    /// <summary>Vendors number their invoices in date order; done after injection so injected invoices fit in.</summary>
    private void AssignVendorInvoiceNumbers()
    {
        var invoicesByVendor = _drafts
            .Where(d => d.Series == DocumentSeries.PI && d.InvoiceNumber is null)
            .GroupBy(d => d.Vendor!);

        foreach (var group in invoicesByVendor)
        {
            foreach (var invoice in group.OrderBy(d => d.DocumentDate))
            {
                invoice.InvoiceNumber = group.Key.NextInvoiceNumber(_year);
            }
        }
    }

    /// <summary>
    /// Every invoice is paid in the first payment run (Thursday, or the next working day)
    /// on or after its due date, if that falls inside the fiscal year.
    /// </summary>
    private void GeneratePayments()
    {
        var invoices = _drafts.Where(d => d.Series == DocumentSeries.PI).ToList();

        foreach (var invoice in invoices)
        {
            var due = invoice.DocumentDate.AddDays(invoice.Vendor!.PaymentTermsDays);
            var daysToThursday = ((int)DayOfWeek.Thursday - (int)due.DayOfWeek + 7) % 7;
            var paymentDate = BelgianWorkingDays.OnOrAfter(due.AddDays(daysToThursday));
            if (paymentDate.Year != _year)
            {
                continue;
            }

            var payment = new EntryDraft
            {
                Series = DocumentSeries.PP,
                Source = PostingSource.Automated,
                DebitAccount = Accounts.TradePayables,
                CreditAccount = Accounts.Bank,
                Amount = invoice.Amount,
                DocumentDate = paymentDate,
                PostingDate = paymentDate,
                Description = $"Payment {invoice.InvoiceNumber}",
                CreatedBy = Batch,
                Vendor = invoice.Vendor,
                InvoiceNumber = invoice.InvoiceNumber,
            };

            // Paying a duplicate invoice is where the money is actually lost, so the payment
            // carries the same label as the duplicate invoice it settles.
            foreach (var label in invoice.Labels.Where(l => l.AnomalyType == AnomalyTypes.DuplicateInvoice && l.Kind != LabelKind.BenignLookalike))
            {
                payment.Labels.Add(label with { Note = $"payment of: {label.Note}" });
            }

            _drafts.Add(payment);
        }
    }
}
