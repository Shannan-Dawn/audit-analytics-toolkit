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
