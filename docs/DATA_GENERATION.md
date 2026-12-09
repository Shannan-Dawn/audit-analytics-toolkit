# How the synthetic ledger is generated

This document describes every modelling choice of the generator, so that anyone can judge whether the data favours the detectors. All parameters below were fixed **before** any detector was written (ADR-0012) and are recorded in each run's `manifest.json`. The code is in `src/AuditAnalytics.Generator`.

## Reproduce

```bash
dotnet run --project src/AuditAnalytics.Cli -- generate --seed 42 --scenario default --out artifacts/ledger-42
```

The output depends only on (config, seed, generator version). The generator uses its own xoshiro256\*\* random number generator, checked against the reference C implementation, because `System.Random` is not guaranteed to produce the same sequence across .NET versions. Each generation step has its own random stream, so injecting anomalies does not change the clean base ledger for the same seed. Files are written as UTF-8 without BOM with LF line endings; the manifest stores their SHA-256 hashes.

## Entity and calendar

- One company, one fiscal year (default 2025), one currency (EUR), no VAT.
- Working days are Monday to Friday excluding the ten Belgian national public holidays. Manual entries are only posted on working days unless an anomaly says otherwise.

## Master data

| Item | Model |
|---|---|
| Vendors | 120 ordinary vendors. Purchase volume is Zipf-distributed (vendor *k* has weight 1/*k*), so a few vendors dominate. Each vendor belongs to one spend category, has payment terms of 30 (60% of vendors), 45 or 60 days, and one invoice-number style (`INV-1234`, `2025/0123`, `F001234` or `1234`). Names are invented words plus a number, e.g. `Kestra Services 012 BV`. |
| Recurring vendors | 3 vendors that invoice a fixed amount every month: one landlord (rent rounded to EUR 50) and two subscriptions. |
| Users | `U01`–`U03` accounts-payable clerks, `U04`–`U05` accountants, `U06` controller, `U07` CFO, `BATCH` for automated postings. |
| Approval | Manual entries from EUR 5,000 are approved by the controller, from EUR 25,000 by the CFO. These limits are illustrative. |

## Spend categories (purchase amounts)

Amounts are log-normal: `median × exp(σ·Z)` with Z standard normal, rounded to cents.

| Category | Account | Median (EUR) | σ | Share of vendors |
|---|---|---|---|---|
| Raw materials | 600000 | 2,500 | 1.0 | 25% |
| Maintenance | 611000 | 450 | 0.9 | 20% |
| Utilities | 612000 | 900 | 0.5 | 10% |
| IT and fees | 613000 | 1,500 | 1.1 | 20% |
| Travel | 615000 | 180 | 0.8 | 20% |
| Equipment | 240000 | 9,000 | 0.8 | 5% |

**Consequence for Benford.** A mixture of log-normals with these spreads covers several orders of magnitude, so a clean ledger was expected to be close to Benford's first-digit distribution. Measured over the 30 clean evaluation ledgers, the first-digit MAD is 0.0067 ± 0.0034 (`results/evaluation.md`, Benford table, 0% row): "Acceptable" on average, with large differences between ledgers. Vendor volume is Zipf-distributed, so the largest vendor supplies a large share of all invoices; when that vendor's category has a narrow amount distribution (e.g. utilities, σ 0.5), the whole population moves away from Benford. Whatever closeness there is, is a consequence of this modelling assumption, not evidence that a detector works. Real ledgers may conform less well.

## Business processes

Default size: 11,599 entries and 23,198 lines for seed 1 (`entry_count` and `line_count` in the `manifest.json` written by `generate --seed 1`).

| Series | Process | Volume | Posting |
|---|---|---|---|
| `PI` | Purchase invoice: Dr expense / Cr 440000 | 5,000 + 36 recurring | Manual, by a random AP clerk, 0–5 working days after the invoice date |
| `PP` | Payment: Dr 440000 / Cr 550000 | One per invoice whose payment date falls in the year | Automated, in the Thursday payment run on or after the due date |
| `SI` | Sales invoice: Dr 400000 / Cr 700000 | 1,500, log-normal (median 3,000, σ 1.0) | Automated interface, on the invoice day |
| `PR` | Payroll: Dr 620000 / Cr 455000 | 12 | Automated, on the 25th or the working day before; December ×1.9 for the end-of-year bonus |
| `DP` | Depreciation: Dr 630000 / Cr 240900 | 12, identical amounts | Automated, last working day of the month |
| `JV` | Manual journals | 30 per month, plus reversals | Manual, by an accountant. 40% month-end accruals (Dr expense / Cr 492000, median 2,000), reversed on the next month's first working day; 60% reclassifications between expense accounts (median 800) on a random working day |

## Benign look-alikes

These are legitimate entries that resemble anomalies. They are labelled `benign_lookalike` in the ground truth, count as negatives, and explain false positives.

| Look-alike | Rate | Resembles |
|---|---|---|
| Recurring rent and subscription invoices (same vendor and amount monthly) | 3 vendors × 12 | Duplicate invoice; rent also round amount |
| Friday sales batch posted on Saturday | 15% of Fridays | Off-hours posting |
| Accruals booked as round estimates (multiple of 100, or 1,000 from EUR 5,000), and their reversals | 30% of accruals | Round amount |
| Legitimate one-off purchases 8–15× the usual amount | 0.5% of invoices | Account outlier |
| Genuine invoices and journals at 90–100% of an approval limit | Whatever the distribution produces | Threshold-hugging |

## Injected anomalies (default scenario)

Each anomaly is either *easy* or *hard*. The default scenario picks hard with probability 0.5; the `hard` scenario always picks hard; the `clean` scenario injects nothing.

| Type | Count | Easy | Hard |
|---|---|---|---|
| `DUPLICATE_INVOICE` | 25 | Same vendor, invoice number, date and amount | Invoice number re-keyed (separator dropped/changed, suffix `A`, leading `0`), date ±1–14 days, amount ±EUR 0.01–1.00 |
| `THRESHOLD_HUGGING` | 20 | 95–99.99% of a limit (80% the EUR 5,000 limit, 20% the EUR 25,000 limit) | 90–95% of a limit |
| `SPLIT_PURCHASE` | 10 groups | 2–3 invoices to one vendor on one day, each below the limit, together 1.2–2.5× the limit | Spread over up to 5 working days |
| `ROUND_AMOUNT` | 15 | Manual reclassification, multiple of 1,000 | Multiple of 100 |
| `OFF_HOURS_POSTING` | 15 | Existing manual entry moved to a weekend day or holiday within ±3 days | (single variant) |
| `SEQUENCE_GAP` | 5 | A document number is skipped in the PI, SI or JV series | (single variant) |
| `SEQUENCE_DUPLICATE` | 5 | A document number is used twice in a row | (single variant) |
| `ACCOUNT_OUTLIER` | 15 | 20× the account's median purchase amount (±10%) | 5× (±10%) |
| `FABRICATED_AMOUNTS` | 0 by default | Share of ordinary invoices whose amount is replaced by a uniform draw between 100 and 10,000 (`--fabricated-share`) | — |

Injected entries are created by the same functions as clean entries (same users, description templates, posting lags, approval rule). Entry ids and document numbers are assigned last, in posting-date order with random tie-breaks. `LeakageTests` checks over 10 seeds that injected entries cannot be told apart by user, description wording, position in the numbering or posting lag. A deliberate leak (injected entries numbered last) makes those tests fail.

**Paying a duplicate.** The payment of a duplicate invoice carries the same `DUPLICATE_INVOICE` label and group, because that payment is where the money is lost.

## Ground truth format

`ground_truth/ground_truth.csv` has one row per label (an entry can have several):

| Column | Meaning |
|---|---|
| `entry_id` | Labelled entry; empty for `SEQUENCE_GAP` (the document does not exist) |
| `series`, `document_number` | Business document number; identifies gaps |
| `anomaly_type` | One of the types above |
| `kind` | `anomaly` (positive), `counterpart` (legitimate partner of a pair anomaly, e.g. the original invoice; not counted as a false positive when flagged) or `benign_lookalike` (negative) |
| `variant` | `easy`, `hard` or empty |
| `group_id` | Links the members of one anomaly (duplicate pair, split parts, reused number) |
| `note` | Human-readable explanation |

## What this data cannot tell you

See [LIMITATIONS.md](LIMITATIONS.md). The most important point: hard variants and look-alikes are still our own invention. Detector results on this data are an upper bound on what to expect on real ledgers, where anomalies are rarer, more varied and not labelled.
