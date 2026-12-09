using System.Globalization;
using AuditAnalytics.Core.Calendar;
using AuditAnalytics.Core.Ledger;
using AuditAnalytics.Generator.GroundTruth;
using AuditAnalytics.Generator.MasterData;

namespace AuditAnalytics.Generator;

/// <summary>Sales (SI), payroll (PR), depreciation (DP) and manual journals (JV).</summary>
internal sealed partial class LedgerBuilder
{
    private static readonly IReadOnlyList<SpendCategory> _expenseCategories =
        SpendCategory.All.Where(c => c.Account.StartsWith('6')).ToArray();

    /// <summary>Automated interface posts sales invoices daily; in some weeks the Friday batch runs on Saturday.</summary>
    private void GenerateSalesInvoices()
    {
        var rng = Rng(Stage.Sales);
        var lateFridays = _workingDays
            .Where(d => d.DayOfWeek == DayOfWeek.Friday)
            .Where(_ => rng.NextBool(_config.Lookalikes.SaturdayBatchWeekShare))
            .ToHashSet();

        for (var i = 0; i < _config.SalesInvoiceCount; i++)
        {
            var day = rng.Pick(_workingDays);
            var postedLate = lateFridays.Contains(day) && day.AddDays(1).Year == _year;
            var invoice = new EntryDraft
            {
                Series = DocumentSeries.SI,
                Source = PostingSource.Automated,
                DebitAccount = Accounts.TradeReceivables,
                CreditAccount = Accounts.Revenue,
                Amount = ToAmount(rng.NextLogNormal(3_000, 1.0)),
                DocumentDate = day,
                PostingDate = postedLate ? day.AddDays(1) : day,
                Description = "Sales invoice",
                CreatedBy = Batch,
            };

            if (postedLate)
            {
                invoice.Label(AnomalyTypes.OffHoursPosting, LabelKind.BenignLookalike, "automated Friday sales batch ran on Saturday");
            }

            _drafts.Add(invoice);
        }
    }

    /// <summary>Monthly payroll on the 25th (or the working day before); December includes an end-of-year bonus.</summary>
    private void GeneratePayroll()
    {
        var rng = Rng(Stage.Payroll);
        var monthlyBase = rng.NextLogNormal(185_000, 0.1);

        for (var month = 1; month <= 12; month++)
        {
            var date = BelgianWorkingDays.OnOrBefore(new DateOnly(_year, month, 25));
            var factor = (month == 12 ? 1.9 : 1.0) * (1 + (0.02 * rng.NextGaussian()));
            _drafts.Add(new EntryDraft
            {
                Series = DocumentSeries.PR,
                Source = PostingSource.Automated,
                DebitAccount = Accounts.Remuneration,
                CreditAccount = Accounts.RemunerationPayable,
                Amount = ToAmount(monthlyBase * factor),
                DocumentDate = date,
                PostingDate = date,
                Description = "Monthly payroll",
                CreatedBy = Batch,
            });
        }
    }

    /// <summary>Straight-line depreciation over 60 months of a fixed asset base, on the last working day of each month.</summary>
    private void GenerateDepreciation()
    {
        var rng = Rng(Stage.Depreciation);
        var monthly = ToAmount(rng.NextLogNormal(600_000, 0.2) / 60);

        for (var month = 1; month <= 12; month++)
        {
            var date = BelgianWorkingDays.LastOfMonth(_year, month);
            _drafts.Add(new EntryDraft
            {
                Series = DocumentSeries.DP,
                Source = PostingSource.Automated,
                DebitAccount = Accounts.Depreciation,
                CreditAccount = Accounts.AccumulatedDepreciation,
                Amount = monthly,
                DocumentDate = date,
                PostingDate = date,
                Description = "Monthly depreciation",
                CreatedBy = Batch,
            });
        }
    }

    /// <summary>
    /// Manual journals: 40% month-end accruals (reversed on the first working day of the next
    /// month), 60% reclassifications between expense accounts on a random working day.
    /// </summary>
    private void GenerateManualJournals()
    {
        var rng = Rng(Stage.Journals);

        for (var month = 1; month <= 12; month++)
        {
            var monthName = new DateOnly(_year, month, 1).ToString("MMMM", CultureInfo.InvariantCulture);
            var daysInMonth = _workingDays.Where(d => d.Month == month).ToArray();

            for (var i = 0; i < _config.ManualJournalsPerMonth; i++)
            {
                if (rng.NextBool(0.4))
                {
                    var category = rng.Pick(_expenseCategories);
                    var amount = ToAmount(rng.NextLogNormal(2_000, 1.0));
                    var isRound = rng.NextBool(_config.Lookalikes.RoundAccrualShare);
                    if (isRound)
                    {
                        var unit = amount >= 5_000m ? 1_000m : 100m;
                        amount = Math.Max(unit, Math.Round(amount / unit, MidpointRounding.ToEven) * unit);
                    }

                    var accrual = NewJournal(category.Account, Accounts.AccruedCharges, amount,
                        BelgianWorkingDays.LastOfMonth(_year, month), $"Accrual {monthName} - {category.Name}", rng);
                    _drafts.Add(accrual);

                    EntryDraft? reversal = null;
                    if (month < 12)
                    {
                        reversal = NewJournal(Accounts.AccruedCharges, category.Account, amount,
                            BelgianWorkingDays.FirstOfMonth(_year, month + 1), $"Reversal accrual {monthName} - {category.Name}", rng);
                        _drafts.Add(reversal);
                    }

                    if (isRound)
                    {
                        accrual.Label(AnomalyTypes.RoundAmount, LabelKind.BenignLookalike, "month-end accrual booked as a round estimate");
                        reversal?.Label(AnomalyTypes.RoundAmount, LabelKind.BenignLookalike, "reversal of a round accrual estimate");
                    }
                }
                else
                {
                    _drafts.Add(NewReclassification(rng.Pick(daysInMonth), ToAmount(rng.NextLogNormal(800, 1.0)), rng));
                }
            }
        }
    }

    /// <summary>The single way a reclassification is created (clean and injected alike).</summary>
    private EntryDraft NewReclassification(DateOnly date, decimal amount, Randomness.Xoshiro256StarStar rng)
    {
        var from = rng.Pick(_expenseCategories);
        SpendCategory to;
        do
        {
            to = rng.Pick(_expenseCategories);
        }
        while (to == from);

        return NewJournal(to.Account, from.Account, amount, date, $"Reclassification {from.Name} to {to.Name}", rng);
    }

    private EntryDraft NewJournal(string debit, string credit, decimal amount, DateOnly date, string description, Randomness.Xoshiro256StarStar rng) => new()
    {
        Series = DocumentSeries.JV,
        Source = PostingSource.Manual,
        DebitAccount = debit,
        CreditAccount = credit,
        Amount = amount,
        DocumentDate = date,
        PostingDate = date,
        Description = description,
        CreatedBy = rng.Pick(_accountants),
        ApprovedBy = Approver(amount),
    };
}
