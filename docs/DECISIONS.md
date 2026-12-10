# Architecture and methodology decisions

Short ADRs: context, options, decision, consequences. Newest at the bottom. A decision is changed by adding a new ADR that supersedes the old one, not by editing history.

Verification facts below were checked on 2026-12-09 unless stated otherwise.

---

## ADR-0001: Target .NET 10 (LTS)

**Context.** The original brief suggested ".NET 9 or the current LTS". On 2026-12-09 the official support policy lists .NET 10 as LTS (released 2025-11-11, end of support 2028-11-14) and .NET 11 as STS (released 2026-11-10). .NET 8 and .NET 9 reached end of support on 2026-11-10.

**Options.** .NET 10 LTS; .NET 11 STS.

**Decision.** .NET 10, pinned in `global.json` with `rollForward: latestFeature`.

**Consequences.** Supported for the lifetime of this portfolio piece; every package used supports it. Packages whose newest version targets only net11.0 (e.g. EF Core 11) must be pinned to their 10.x line.

---

## ADR-0002: Stateless analysis, no database in the MVP

**Context.** The brief suggested EF Core + SQLite. The core use case is: upload a ledger, run tests, review findings, export a working paper.

**Options.** (a) EF Core + SQLite to persist uploads and findings. (b) Stateless: the ledger is streamed, analysed in memory and discarded.

**Decision.** (b) Stateless.

**Consequences.** Less code to write and defend; no migrations. Privacy argument: uploaded data is never stored. Limitation: no review history or sign-off workflow. Persistence is a roadmap item.

---

## ADR-0003: One web host, separate domain library

**Context.** The brief requires a REST API and a Blazor UI, with the domain logic separated from both.

**Options.** (a) Separate API and UI projects, UI calls API over HTTP. (b) One ASP.NET Core host that exposes minimal-API endpoints and serves Blazor; both call the same domain services through dependency injection.

**Decision.** (b), with the domain in `AuditAnalytics.Core`, which has no dependency on ASP.NET Core, file formats or the generator.

**Consequences.** One process to run and deploy. The API is still a first-class surface for batch use and is tested with `WebApplicationFactory`. Splitting the host later is cheap because the domain is already isolated.

---

## ADR-0004: Blazor Server (Interactive Server render mode)

**Options.** Blazor Server; Blazor WebAssembly (static hosting, data stays in the browser); Razor Pages.

**Decision.** Blazor Server.

**Consequences.** Simplest model: all code runs server-side, so file streaming and Excel generation run in normal .NET. It needs a persistent SignalR connection, so free hosting may sleep. The primary demo is therefore a recorded GIF. WebAssembly was attractive for privacy and free hosting, but it was rejected for now: it is unverified whether ClosedXML and large-file parsing perform acceptably in the browser.

---

## ADR-0005: Test and assertion libraries

**Context.** The brief suggested xUnit + FluentAssertions. FluentAssertions 8.x is licensed under the Xceed Community License: free only for non-commercial use. The `xunit` v2 package is marked legacy on NuGet.

**Decision.** `xunit.v3` (Apache-2.0) + `AwesomeAssertions` (Apache-2.0, a community fork of FluentAssertions 7 with the same API).

**Consequences.** No licence ambiguity for anyone reusing the code. Risk: AwesomeAssertions is a younger fork; fallback is Shouldly (BSD-3-Clause).

**Addendum (M0).** xunit.v3 4.x runs on Microsoft.Testing.Platform (MTP). The .NET 10 SDK refuses to run MTP projects through the old VSTest bridge, so `global.json` opts in with `"test": { "runner": "Microsoft.Testing.Platform" }`. `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio` are therefore not needed and not referenced.

---

## ADR-0006: Excel export with ClosedXML, no PDF in the MVP

**Context.** EPPlus 5+ is Polyform Noncommercial. ClosedXML is MIT. QuestPDF uses a community licence that is free under conditions.

**Decision.** Excel via ClosedXML plus Markdown/HTML. No PDF.

**Consequences.** An Excel working paper is what audit teams actually work in. PDF can be produced by printing the HTML.

---

## ADR-0007: Belgian public holidays computed in code

**Context.** Nager.Date's NuGet package requires a licence key.

**Decision.** Compute Belgian public holidays ourselves. Fixed dates: 1 Jan, 1 May, 21 Jul, 15 Aug, 1 Nov, 11 Nov, 25 Dec. Easter-based: Easter Monday, Ascension (Easter + 39), Whit Monday (Easter + 50). Easter is computed with the anonymous Gregorian algorithm.

**Consequences.** No external dependency. Unit tests against known Easter dates. Only national holidays; no regional or bank holidays.

---

## ADR-0008: Secret scanning with gitleaks

**Decision.** gitleaks (MIT, v8.30.1 via Homebrew) runs as a pre-commit hook (`.githooks/pre-commit`, enabled with `git config core.hooksPath .githooks`) and in CI. In CI, the gitleaks binary is downloaded at a pinned version and run directly, which avoids the separate licensing terms of the GitHub Action.

**Consequences.** Upstream says gitleaks is feature-complete and receives security fixes only. That is acceptable for a pattern scanner; revisit if it stops being maintained.

---

## ADR-0009: Evaluation design (to be refined in M3)

**Context.** Rule-based detectors evaluated on data generated with the same rules show near-perfect recall, which proves nothing (circularity).

**Decisions.**
1. The generator injects **benign look-alikes** at documented rates: legitimate weekend batch postings, legitimate round amounts (rent, fixed fees), genuine purchases just below an approval limit, recurring identical invoices from subscription vendors.
2. "Hard" anomaly variants exist: near-duplicates with small amount/date differences, splits spread over several days.
3. Detector parameters are fixed in this file **before** the evaluation runs.
4. Development seeds and evaluation seeds are disjoint.
5. Unit of evaluation: the journal entry (document). Benford is a population test and is evaluated at ledger level: false-alarm rate on clean ledgers and detection rate at several contamination levels.
6. Report mean and standard deviation over 30 evaluation seeds per scenario (clean, default, hard).
7. Ground truth lives in a separate file that the detection library cannot reference (enforced by project references and an architecture test).

---

## ADR-0010: Benford MAD conformity thresholds (provisional)

**Context.** The primary source, Nigrini (2012), *Benford's Law*, Wiley, has not yet been checked directly. Two open-source implementations that cite it agree on:

| Test | Close | Acceptable | Marginally acceptable | Nonconformity |
|---|---|---|---|---|
| First digit | < 0.006 | 0.006 to 0.012 | 0.012 to 0.015 | > 0.015 |
| First-two digits | < 0.0012 | 0.0012 to 0.0018 | 0.0018 to 0.0022 | > 0.0022 |

They disagree on the second-digit test (upper cutoff 0.011 vs 0.012).

Secondary sources: R `benford.analysis` 0.1.5 (`MAD.conformity()`), Python `benford_py` 0.5.0 (`benford/constants.py`).

**Decision.** Use the first-digit and first-two-digit thresholds above, labelled "secondary source, to be confirmed". Do not implement the second-digit test until the primary source is checked.

**Consequences.** TODO: confirm the table and boundary handling (is a value exactly on a cutoff in the lower or higher band?) against the book.

---

## ADR-0011: Ledger data model and file format

**Context.** Every detector, the generator, the API and the UI share one input format. Journal-entry testing works on double-entry data: an entry (document) has two or more lines whose debits equal credits.

**Options.** (a) A flat "transactions" table with one signed amount per row. (b) Double-entry: one CSV row per journal line, with the entry's header fields repeated on each line, as most ERP general-ledger exports do.

**Decision.** (b). The unit of analysis and evaluation is the **entry** (`entry_id`); the lines carry accounts and amounts.

| Column | Type | Required | Notes |
|---|---|---|---|
| `entry_id` | string | yes | Unique system key, e.g. `JE-000412`. Deliberately **not** derived from the document number (see amendment below) |
| `series` | enum | yes | `PI` purchase invoice, `PP` payment, `SI` sales invoice, `PR` payroll, `DP` depreciation, `JV` manual journal |
| `document_number` | int | yes | Sequential per series and fiscal year; input for the sequence test |
| `line_number` | int | yes | 1..n within the entry |
| `posting_date` | date | yes | When the entry was booked; input for the weekend/holiday test |
| `document_date` | date | yes | Invoice or event date |
| `account` | string | yes | 6-digit code, simplified from the public Belgian minimum chart of accounts |
| `debit` / `credit` | decimal | yes | Exactly one is > 0 on each line; both ≥ 0 |
| `vendor_id` | string | no | Purchase invoices and payments only |
| `invoice_number` | string | no | Vendor's own reference; input for the duplicate test |
| `description` | string | yes | Free text |
| `created_by` | string | yes | Synthetic user id (e.g. `U03`) or `BATCH` |
| `approved_by` | string | no | Empty when no approval was required |
| `source` | enum | yes | `manual` or `automated` |

**File format.** UTF-8, comma delimiter, RFC 4180 quoting, `.` decimal separator, two decimals, ISO 8601 dates (`yyyy-MM-dd`). One currency (EUR), so no currency column. A file that breaks any of these rules is rejected with the row number and reason; it is never "best-effort" parsed.

**Validations on load.** Required fields present; each entry balances (Σ debit = Σ credit); exactly one of debit/credit > 0 per line; dates parse; header fields identical across an entry's lines.

**Consequences.** Realistic and familiar to auditors. The balance check is itself a first data-integrity procedure. Costs more than a flat table: amounts per entry are derived (the entry amount is its total debit).

**Amendment (M1 implementation).** The first draft derived `entry_id` from series + document number. That breaks as soon as a document number is reused (`SEQUENCE_DUPLICATE`): two different documents would share one key and their lines would merge. Real ERPs separate an internal unique key from the business document number for the same reason. `entry_id` is now a unique key; `series` + `document_number` is the business number that may contain gaps or reuse. The lines of one entry must be contiguous in the file.

---

## ADR-0012: Generator design

**Context.** The evaluation is only credible if the synthetic ledger is not built to make the detectors look good. Every modelling choice is fixed here **before** any detector exists, and is not tuned afterwards to improve results.

**Business processes generated (one fiscal year, one entity):**

| Process | Entries | Lines | Source |
|---|---|---|---|
| Purchase invoices | `PI` | Dr expense (60/61) / Cr 440000 payables | manual, by AP clerks |
| Payments | `PP` | Dr 440000 / Cr 550000 bank, *n* days after the invoice per the vendor's payment terms | automated payment run |
| Sales invoices | `SI` | Dr 400000 receivables / Cr 700000 revenue | automated interface |
| Payroll | `PR` | Dr 620000 / Cr 455000, monthly | automated |
| Depreciation | `DP` | Dr 630000 / Cr 240900, last working day of the month | automated |
| Manual journals | `JV` | accruals and reclassifications | manual, by accountants |

**Amounts.** Each vendor gets a spend category with its own log-normal distribution (category-level μ and σ fixed in the config). The mixture of categories spans several orders of magnitude. This is a deliberate assumption, because real transactional amounts often look like this. It means a clean ledger is *expected* to be roughly Benford-conforming. That assumption, and therefore Benford's false-positive rate on clean ledgers, is a property of the generator, and it will be reported as such.

**Vendors.** Purchase volume per vendor follows a Pareto-like (80/20) distribution. Names are composed from a fixed in-code list of fictional words; no real company names.

**Calendar.** Manual postings fall on Belgian working days (ADR-0007). Posting date is the document date plus a small random lag.

**Approval limits (assumption, configurable).** Second approver from €5,000; CFO from €25,000. These values are illustrative and do not come from any company.

**Benign look-alikes (negatives that resemble anomalies).** They exist so false positives can be measured.

| Look-alike | Resembles |
|---|---|
| Monthly rent and subscription invoices: same vendor and amount every month | duplicates, round amounts |
| Automated sales-interface batches that sometimes run on Saturdays | weekend postings |
| Genuine purchases whose natural amount falls just below a limit | threshold-hugging |
| Round accrual estimates at month-end | round amounts |
| Legitimately large one-off purchases (e.g. equipment) | account outliers |

Rates are set in the config and recorded per run in `manifest.json`.

**Randomness.** Microsoft documents that `System.Random` with a seed is not guaranteed to give the same sequence across .NET versions. The generator therefore uses its own small PRNG (xoshiro256\*\*, seeded via SplitMix64), checked against test vectors from the reference C implementation. Bogus is not used: its seeded output depends on its version and locale data.

**Scale (default config).** ±12,000 entries / ±25,000 lines per year. Smaller and larger configs are available for tests and the demo.

**Consequences.** Reproducible bit-for-bit from (seed, config, generator version). The model is simplified: no VAT, no customer receipts, no foreign currency, no intercompany (see LIMITATIONS.md).

---

## ADR-0013: Anomaly catalogue and ground truth

**Injected anomaly types** (the default scenario uses an overall rate of ±1% of entries):

| Code | Injection | Easy variant | Hard variant |
|---|---|---|---|
| `DUPLICATE_INVOICE` | Copy of an existing purchase invoice | Same vendor, invoice number and amount | Invoice number altered (`INV-1234` → `INV1234A`), date ±1–14 days, amount ±€0.01–1 |
| `THRESHOLD_HUGGING` | Amount set just below an approval limit | 95–99.99% of the limit | 90–95% of the limit |
| `SPLIT_PURCHASE` | One purchase above a limit split into 2–3 invoices, each below it | Same day | Spread over up to 7 days |
| `ROUND_AMOUNT` | Manual journal with a round amount | Multiple of 1,000 | Multiple of 100 |
| `OFF_HOURS_POSTING` | Manual entry posted on a weekend or Belgian public holiday | (one variant) | |
| `SEQUENCE_GAP` | A document number in a series is removed | (one variant) | |
| `SEQUENCE_DUPLICATE` | A document number is reused | (one variant) | |
| `ACCOUNT_OUTLIER` | Amount far outside the account's usual range | ×20 the account median | ×5 |
| `FABRICATED_AMOUNTS` | Ledger-level Benford scenario: a share of amounts replaced by "human-invented" numbers | Benford scenarios only | |

**Ground-truth files.** Written to a separate folder and never read by any detector (ADR-0009):

- `ground_truth.csv` with columns `entry_id`, `anomaly_type`, `kind` (`anomaly` or `benign_lookalike`), `variant` (`easy`/`hard`), `group_id` (links the parts of a split or a duplicate pair), `note`.
- For `SEQUENCE_GAP` the `entry_id` is the *missing* document's id.
- Benign look-alikes are listed too. They count as negatives in every metric, but the listing explains *why* a detector produced a false positive.
- `manifest.json`: seed, generator version, config hash, counts per type.

**Leakage checks (tests in M1).**
- An injected entry must not be recognisable by side features: its description, user, document-number position, vendor or posting time must follow the same distribution as clean entries.
- Exception: features that *are* the anomaly, e.g. a weekend date for `OFF_HOURS_POSTING`.

**Consequences.** Precision and recall can be reported per type and per variant, and every false positive can be traced to a specific look-alike. Risk: the hard variants are still our own invention. The README will say so explicitly.

**Amendments (M1 implementation).**
- A third label kind, `counterpart`, marks the legitimate partner of a pair anomaly: the original of a duplicate invoice, or the first entry with a reused document number. A detector cannot know which of the two is the "copy", so flagging the counterpart is neither a true nor a false positive. Exact scoring is decided in M3.
- The payment of a duplicate invoice carries the same label and group as the duplicate invoice, because that payment is where the loss happens.
- `FABRICATED_AMOUNTS` applies to ordinary purchase invoices only (not journals), so accrual/reversal pairs stay consistent.
- `ground_truth.csv` also has `series` and `document_number` columns, so a sequence gap (which has no entry) can be identified.

---

## ADR-0014: Own RFC 4180 CSV parser instead of CsvHelper

**Context.** The plan was to use CsvHelper (MS-PL OR Apache-2.0). When it was added, version 34.1.0 turned out to be a ground-up rewrite. The `CsvConfiguration` / `GetField` API that most documentation and examples describe is gone, replaced by a new SIMD-based API with little documentation. The phase-0 licence check did not reveal this; it only showed up when the code was compiled.

**Options.** (a) Learn the new CsvHelper 34 API. (b) Pin CsvHelper 33.x, the previous API. (c) Write a small RFC 4180 reader and writer ourselves.

**Decision.** (c). The format we accept is deliberately narrow: comma delimiter, optional double quotes, doubled quotes as escape, LF or CRLF line endings. That takes about 100 lines plus unit tests.

**Consequences.** No dependency, and every line is explainable. All type conversion was already hand-written and strict (amounts, dates, enums), because a library's lenient number parsing would accept "1250,00" as 125000. Costs: no SIMD speed (not needed at ledger sizes in the hundreds of thousands of lines), and parser edge cases are now our responsibility, so they are covered by `CsvRecordReaderTests`.

---

## ADR-0015: Detector contract and finding model

**Context.** Every test must be runnable from the API, the UI, the working paper and the evaluation harness in the same way. Its output must be scoreable against the ground truth and readable by an auditor.

**Decision.**

```csharp
public interface IDetector
{
    DetectorDescriptor Descriptor { get; }                 // audit framing, see below
    DetectorResult Run(IReadOnlyList<JournalEntry> ledger); // pure function of the ledger
}
```

- **Input**: the whole validated ledger in memory. The CSV is *streamed* while parsing and validating. The analysis itself needs the full population (duplicates, per-account medians, sequences), so it runs in memory. Detectors are synchronous and CPU-bound; async is used only for I/O at the edges (API, file reading). Each detector applies its own **population scope**, e.g. "purchase invoices", and reports it.
- **`Finding`**: `DetectorId`, `EntryIds` (one entry, or several for a pair or group; empty for a sequence gap), `DocumentReference` (series + number, for gaps), `Score` (for ranking within a detector; higher means more unusual) and `Reason` (one sentence in plain language with the numbers, e.g. "Amount 4,987.20 is 99.7% of the 5,000 approval limit").
- **`DetectorResult`**: the population scope and size (count and total amount), the findings, and **applicability warnings** (e.g. "Benford: only 312 amounts; results unreliable"). Population-level detectors (Benford) add a typed statistics object.
- **`DetectorDescriptor`** holds the audit framing that the working paper prints: name, objective, related assertion(s), what a finding does and does **not** indicate, the follow-up procedure, when not to use the test, and the parameters with their values.
- **No randomness, no I/O, no ground truth** in any detector. The same ledger always gives the same findings in the same order.
- Parameters are immutable `record` options with the defaults from ADR-0016. Through dependency injection, the web host can override them per engagement, e.g. the client's actual approval limits.

**Evaluation contract (input for M3).** A detector is scored only on the anomaly types it targets, and only within its own population scope. A finding hits an anomaly when it contains one of the anomaly's entry ids (or its document reference, for gaps). Findings on `counterpart` entries are neither true nor false positives. Benford is scored at ledger level (ADR-0009).

**Amendment (M3).** `IDetector` also exposes `bool IsInScope(JournalEntry)`, the population predicate that `Run` uses. The evaluation needs it to decide whether an anomaly is a positive for a detector, and putting the predicate in one place means the scope cannot drift between `Run` and the evaluation.

**Consequences.** One shape for every consumer; detectors are trivially unit-testable (list in, result out). Memory, not disk, limits ledger size; the practical limit will be measured in M3/M4 and documented.

---

## ADR-0016: Detector catalogue with parameters fixed before evaluation

**Context.** ADR-0009 requires parameters to be fixed before the evaluation runs, and chosen for audit reasons, not to match the generator. Where a parameter happens to overlap with a generator setting, that is stated below.

| # | Detector | Population | Rule (fixed parameters) | Assertion | Follow-up |
|---|---|---|---|---|---|
| 1 | **Benford first digit + first-two digits** | Purchase-invoice amounts ≥ 10.00 (payments excluded: they repeat invoice amounts) | MAD against ADR-0010 thresholds (primary conclusion). Chi-square and z per digit (with continuity correction) are reported as supporting statistics, because chi-square rejects almost any large sample. First-two-digit combinations with z > 2.576 (p < 0.01) and more than expected are listed as "spikes" for drill-down. **No entry-level findings.** | Occurrence / accuracy (screening only) | Drill down into spike digits, select items, vouch to invoices |
| 2 | **Duplicate invoices** | Purchase invoices | Pair of invoices from the same vendor with (A) the same normalised invoice number (uppercase, only letters and digits, leading zeros removed), or (B) a different number but an amount within 0.5% and a document date within 30 days | Occurrence | Vouch both to source documents; check for a credit note or a recovery of the overpayment |
| 3 | **Threshold-hugging** | Manual purchase invoices and journals | Amount in [95%, 100%) of an approval limit (default limits 5,000 / 25,000, replaced by the client's actual limits) | Occurrence; approval control | Inspect approval evidence; check whether related invoices exist |
| 4 | **Split purchases** | Purchase invoices | ≥ 2 invoices from one vendor within 7 calendar days, each between 30% and 100% of a limit, together ≥ the limit | Occurrence; approval control | Compare with purchase orders; ask whether it was one purchase |
| 5 | **Round amounts** | Manual purchase invoices and journals | Amount ≥ 1,000 and a multiple of 100. Score is higher for multiples of 1,000 | Accuracy / valuation (estimates) | Ask for the basis of the estimate; vouch to a calculation |
| 6 | **Off-hours postings** | Manual entries only | Posting date on a Saturday, Sunday or Belgian public holiday | Occurrence (unusual posting pattern) | Ask the preparer; inspect support and approval |
| 7 | **Document-number sequence** | All series | Missing numbers between the series' minimum and maximum (gaps), and numbers used more than once (reuse) | Completeness (gaps), occurrence (reuse) | Ask for voided or cancelled documents; inspect both documents of a reuse |
| 8 | **Account outliers** | Purchase invoices, per debit account with ≥ 30 entries | Modified z-score > 3.5 on the **logarithm** of the amount: M = 0.6745 (x − median) / MAD (Iglewicz & Hoaglin 1993, via NIST e-Handbook §1.3.5.17). Log scale because financial amounts are right-skewed | Accuracy / occurrence | Vouch to invoice and contract; check the account coding |

**Known overlaps with the generator, stated openly.**
- Duplicates: the hard variant shifts the amount by at most 1 euro. Any sensible tolerance (here 0.5%) covers that, and so would a re-keying error in real life.
- Threshold-hugging: the 95% band equals the generator's easy variant. It is the most common band in practice. The hard variant (90–95%) is deliberately **outside** it, so we expect low recall there.

**Expected consequences (analytical, to be confirmed by measurement in M3).**
- *Outliers.* For a log-normal account with σ, an amount *k* times the median has M ≈ ln(k) / σ.
  - Easy outliers (k = 20, ln k ≈ 3.0) are only flagged in accounts with σ < 0.86: utilities, equipment and travel, not raw materials, maintenance or IT.
  - Hard outliers (k = 5, ln k ≈ 1.6) need σ < 0.46: none.
  - So recall on outliers will be low. This is a statistical fact about heavy-tailed accounts, not a bug, and we will not "fix" it by tuning.
- *Round amounts* cannot separate injected round journals from round accrual estimates, so expect low precision.
- *Off-hours* ignores automated postings, so the Saturday sales batches never appear. This relies on the `source` field being reliable, which is itself an assumption to test in a real engagement.
- *Duplicates* rule B (30 days) will flag some recurring monthly invoices: expected false positives.

**Consequences.** These values are now frozen for the evaluation. Changing one later requires a new ADR and a re-run of the whole evaluation, with both results reported.

---

## ADR-0017: MathNet.Numerics as the only package allowed in Core

**Context.** The Benford detector reports a chi-square p-value, which needs the chi-square cumulative distribution function. M1's architecture test forbade any package in Core.

**Options.** (a) Implement the regularised incomplete gamma function ourselves. (b) Use MathNet.Numerics (MIT, checked 2026-12-09). Its latest stable version, 5.0.0, is from April 2022; 6.0 has been in beta since 2023.

**Decision.** (b), as approved in M2 planning. Numerical special functions are easy to get subtly wrong, and a widely used library is more defensible than our own version. The architecture test now allows exactly this one package, from an explicit allow-list.

**Consequences.** One dependency with a stale stable release. It is only used for the chi-square p-value, which is a supporting statistic (MAD is the primary Benford conclusion), and it is checked against published 1% and 5% critical values. If MathNet becomes unusable, option (a) is a contained replacement.

---

## ADR-0018: Evaluation protocol

**Context.** ADR-0009 fixed the outline (look-alikes, disjoint seeds, mean and spread). This ADR fixes the exact scoring rules **before** any evaluation number exists, so the rules cannot be chosen to flatter the results.

**Seeds and scenarios.**
- Development seeds used so far: 1–4, 42 and 100–109 (tests, sample data and the M2 plausibility run). **Evaluation seeds: 1001–1030**, never used before.
- Entry-level evaluation: scenarios `clean`, `default` and `hard`, 30 full-size ledgers each.
- Benford ledger-level evaluation: the `clean` scenario with `FABRICATED_AMOUNTS` shares of 0%, 2%, 5%, 10% and 20%, 30 ledgers each.
- Detectors receive only `GeneratedLedger.Entries`. The harness holds the ground truth and never passes it on. Detectors use the parameters of ADR-0016 (`DetectorOptions.Default`).

**Which anomaly types each detector targets.**

| Detector | Target types |
|---|---|
| DUPLICATE_INVOICE | DUPLICATE_INVOICE |
| THRESHOLD_HUGGING | THRESHOLD_HUGGING |
| SPLIT_PURCHASE | SPLIT_PURCHASE |
| ROUND_AMOUNT | ROUND_AMOUNT |
| OFF_HOURS_POSTING | OFF_HOURS_POSTING |
| DOCUMENT_SEQUENCE | SEQUENCE_GAP, SEQUENCE_DUPLICATE |
| ACCOUNT_OUTLIER | ACCOUNT_OUTLIER |
| BENFORD | FABRICATED_AMOUNTS (ledger level only) |

**Recall (per detector, per target type, per variant).**
- The unit is the anomaly **group** (`group_id`): a split purchase with three parts is one anomaly, not three.
- A group is a *positive for a detector* when at least one of its `anomaly` entries lies inside that detector's population scope, or, for `SEQUENCE_GAP`, always.
- The group is *detected* when at least one finding contains one of those entries, or the gap's document reference.
- Recall = detected positives / positives.

**Precision (per detector).**
- The unit is the **finding**, because a finding is what an auditor reviews.
- A finding is a **true positive** when it contains at least one entry labelled `anomaly` of *any* type (or matches a gap's document reference). Flagging a genuine anomaly of another type is still a useful lead for an auditor.
- The share of true positives that hit the detector's *own* target types is reported next to it.
- A finding whose labelled entries are only `counterpart` entries is **neutral**: excluded from precision.
- Every other finding is a **false positive**.
- Precision = TP / (TP + FP).

**False positives explained.** Each false positive is attributed to the `benign_lookalike` type of the entries it contains, or to "unlabelled" when it contains no look-alike. This shows *why* a detector is noisy.

**Toolkit overall (union of the seven entry-level detectors).**
- Recall over all anomaly groups: a group is detected when any detector detects it.
- Precision at entry level: flagged entries labelled `anomaly` divided by flagged entries that are not counterparts. Entry level avoids counting overlapping findings from different detectors twice.

**Benford at ledger level.**
- An *alarm* is a "Nonconformity" conclusion. It is reported separately for the first-digit test and the first-two-digits test.
- At share 0% the alarm rate is the false-alarm rate; at higher shares it is the detection rate.

**Cost of review (assumption, clearly labelled).**
- Every finding is assumed to take **10 minutes** to review: retrieve documents, assess, document.
- The harness reports review hours per ledger, false positives per 10,000 entries, and hours spent per true positive.
- The 10 minutes is a parameter of the harness, not a measured value.

**Statistics.**
- Mean and sample standard deviation over the 30 ledgers of each scenario.
- When a detector produces no findings on a ledger, its precision is undefined for that ledger. Such ledgers are left out of that mean, and the number of ledgers used is reported.
- Pooled totals (sums of TP, FP and FN over all ledgers) are reported as well.

**Reproducibility.**
- One command writes `results/evaluation.md` (the README table), `results/evaluation.json` and `results/per_ledger.csv`:

  ```bash
  dotnet run --project src/AuditAnalytics.Cli -c Release -- evaluate --out results
  ```

- The files contain no timestamps or machine-specific data, so the same code produces byte-identical files.
- A CI job re-runs the evaluation and fails if `results/` differs from what is committed. A number in the README can then never drift from the code.

**Consequences.** These rules are frozen. Any later change needs a new ADR, and the old and new numbers are both reported.

**Amendment (2026-12-10): platform-independent JSON.**
- The first CI run on Linux x64 differed from the committed macOS arm64 results only in `evaluation.json`, in the 16th–17th significant digit of 12 Benford MAD means and standard deviations. The cause is `Math.Log10`, which may round the last bit differently per CPU architecture.
- `evaluation.md` and `per_ledger.csv` were identical, so no reported number changed.
- `evaluation.json` now writes doubles with 12 significant digits. The 12 differing values agree to that precision on both platforms.
- The scoring rules are unchanged.

---

## ADR-0019: Analysis service and working paper

**Status.** Accepted (2026-12-09). Defaults chosen by the assistant; Dawn asked to proceed without review rounds.

**Context.** ADR-0003, ADR-0004 and ADR-0006 fixed the host (one ASP.NET Core process, Blazor Server) and the export library (ClosedXML). This ADR fixes what one analysis produces and what the working paper contains.

**Decision.**
- A new library `AuditAnalytics.Reporting` (references Core and Csv, never Generator or Evaluation) holds:
  - `LedgerAnalyzer`, which reads a ledger CSV once, computes its SHA-256 and runs the eight detectors of `DetectorCatalog`;
  - the Excel and Markdown working-paper writers.
  The API, the UI and the CLI all call this one service.
- A detector that cannot run on a ledger throws `DetectorNotApplicableException` (Core). The analyzer records the test as "not applicable" with the reason and runs the other tests. Benford on a ledger without purchase invoices was the known case (docs/LIMITATIONS.md).
- **The working paper records which file was tested**: file name, SHA-256, number of entries, posting period and total debits. A reviewer can then prove the findings belong to that exact file.
- Excel layout:
  - `Cover`: scope, data, preparer, date and the disclaimer;
  - `Summary`: one row per test, with an empty conclusion column;
  - one sheet per test (`JET-01` … `JET-08`) with:
    - the test's audit framing from `DetectorDescriptor`;
    - its warnings;
    - the findings, or the digit table for Benford;
    - three columns left empty for the auditor: conclusion (drop-down list), comment, reviewed by.
- Text from the ledger is always written as a text value, never as a formula, so a description such as `=HYPERLINK(...)` cannot execute (spreadsheet formula injection).
- The date and preparer are inputs, not read from the clock, so the same inputs give the same content.
- Markdown lists at most 25 findings per test and points to the Excel file for the rest.
- HTML export is dropped from the MVP (amends ADR-0006). The UI is already HTML; printing it gives a PDF.

**Dependencies.** ClosedXML 0.105.1 (MIT, checked on nuget.org on 2026-12-09). Its transitive packages are:
- MIT: DocumentFormat.OpenXml 3.1.1, ClosedXML.Parser 2.0.0, ExcelNumberFormat 1.1.0, RBush.Signed 4.0.0, Microsoft.Bcl.HashCode 1.1.1;
- Apache-2.0: SixLabors.Fonts 1.0.0.

ClosedXML accepts SixLabors.Fonts `[1.0.0, 3.0.0)`. Versions 2 and later use the Six Labors Split License, which is not OSI-approved. NuGet resolves the lowest version in that range, so 1.0.0 is used. An architecture test fails if a restore ever resolves 2.x or later.

**Consequences.** The working paper is a review aid, not an audit opinion; the cover says so.

---

## ADR-0020: REST API and UI contract

**Status.** Accepted (2026-12-09), same basis as ADR-0019.

**Decision.**
- Endpoints, all stateless (ADR-0002): nothing is stored after the response.

  | Method and path | Input | Output |
  |---|---|---|
  | `GET /api/detectors` | — | the eight test descriptors |
  | `POST /api/analyses` | multipart field `file` (ledger CSV) | JSON: ledger facts, per test the result and all findings |
  | `POST /api/working-papers?format=xlsx\|md` | multipart `file`, optional `preparedBy` | the working paper as a download |

- Upload limit: 20 MB (a full-size generated ledger is far below that).
- Error responses are RFC 9457 problem details:
  - 400 for a format error, naming the CSV row;
  - 413 for a file that is too large;
  - 400 for a missing file or unknown format.
- Antiforgery is disabled on the API endpoints. The API has no cookies or sign-in, so a cross-site request gains nothing a direct request could not do. The Blazor UI keeps the framework's defaults.
- The UI shows only what a real user would have:
  - it never reads ground truth;
  - the Web project may not reference Generator or Evaluation, and an architecture test enforces this.
- The UI offers the committed sample ledger (`data/sample/default-small-seed42`) so the demo works without a file.

**Consequences.** API endpoints are tested in-process with `WebApplicationFactory` (Microsoft.AspNetCore.Mvc.Testing 10.0.16, MIT). The UI is checked by hand in a browser and by a smoke test that the home page renders.

---

## ADR-0021: Monetary-unit sampling

**Status.** Accepted (2026-12-10).

**Context.** The brief lists sampling tools as a stretch. Monetary-unit sampling (MUS) is the sampling method auditors use most for testing overstatement of a balance.

**Decision.**
- `AuditAnalytics.Core.Sampling.MonetaryUnitSampling` with the textbook method:
  - Poisson reliability factors, computed as the confidence quantile of a Gamma(k + 1, 1) distribution with MathNet. The tests check them against the published table: 3.00, 4.75, 6.30, 7.76 at 95%.
  - Sample size `n = ceil(population × R(0) / tolerable misstatement)`, i.e. **zero expected misstatement only**.
  - Systematic selection from a random start in `[0, J)`. The start comes from the seeded xoshiro generator and is printed, so the selection can be documented and re-performed. Items of at least J are key items.
  - Evaluation of **overstatements only**: known misstatement on key items, plus projected misstatement (tainting × J), plus basic precision, plus incremental allowance for ranked taintings. Understatements are refused rather than mishandled.
- CLI: `sample --ledger --tolerable [--confidence] [--series] [--seed] [--out]`.

**Consequences.**
- Planning with expected misstatement (expansion factors) is not supported.
- Understatements and negative items need a separate procedure.
- There is no UI yet; this is a roadmap item.

---

## ADR-0022: EDGAR Benford stretch, and stretch items not built

**Status.** Accepted (2026-12-10).

**Verified live on 2026-12-10.**
- The frames endpoint is `https://data.sec.gov/api/xbrl/frames/{taxonomy}/{tag}/{unit}/{period}.json`. Documentation: sec.gov, "EDGAR Application Programming Interfaces (APIs)".
- It needs no API key. The brief's description holds: one fact per filer for the period.
- A test call (us-gaap AccountsPayableCurrent USD CY2023Q4I) returned 3,909 points with the fields `taxonomy, tag, ccp, uom, label, description, pts, data[{accn, cik, entityName, loc, end, val}]`.
- Fair access (sec.gov "Developer Resources" and webmaster FAQ):
  - at most 10 requests per second;
  - a declared User-Agent of the form "Company Name AdminContact@domain".
- Terms: sec.gov's dissemination notice says information on sec.gov "is considered public information and may be copied or further distributed" without permission, with citation requested.

**Decision.**
- A separate project `AuditAnalytics.Edgar`:
  - The client:
    - refuses to run without `SEC_USER_AGENT` (from the environment or `.env`) containing a contact address;
    - spaces requests at least 250 ms apart;
    - retries 429 and 5xx with back-off;
    - caches every response in `data/edgar/` (gitignored) with its retrieval time.
  - The command `edgar-benford --out results` analyses five frozen frames with the toolkit's Benford statistics. It writes `results/edgar_benford.md` with the retrieval date and the response hashes.
- Interpretation: one value per filer across thousands of filers is a check of the implementation on real data. It is **not** a screening of any company.
- The assistant does not run this command with Dawn's e-mail address. Dawn ran it with a personal `.env` on 2026-12-10; the output is `results/edgar_benford.md`. The one schema check above was made with a generic User-Agent without contact details.

**Not built, with reasons.**
- **ML.NET anomaly detector**: the remaining time is better spent on the Definition of Done. An unsupervised model on these synthetic features would mostly rediscover the injected rules, and its comparison would need its own protocol. Moved to the roadmap.
- **F1**: not reported. Under ADR-0018, precision counts findings and recall counts anomaly groups, so their harmonic mean would mix two units and suggest a precision the numbers do not have. Precision and recall are reported separately.
