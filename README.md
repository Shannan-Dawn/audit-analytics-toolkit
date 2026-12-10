# Audit Analytics Toolkit

**Journal-entry tests for general-ledger data in C#/.NET, measured against a synthetic ledger with labelled anomalies, with an audit working paper that says what each finding means and what to do next.**

[![CI](https://github.com/Shannan-Dawn/audit-analytics-toolkit/actions/workflows/ci.yml/badge.svg)](https://github.com/Shannan-Dawn/audit-analytics-toolkit/actions/workflows/ci.yml)
[![Licence: MIT](https://img.shields.io/badge/licence-MIT-blue.svg)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10.0_LTS-512BD4.svg)](global.json)

![Demo: analyse the sample ledger, review the tests, drill into duplicate-invoice findings and the Benford chart](docs/images/demo.gif)

**Demo:** the GIF above is recorded from the local app. There is no hosted demo: the app has no sign-in and is meant to run on `localhost` (see [Limitations](#limitations)). You can run it yourself with one command (see [Quickstart](#quickstart)), or in Docker.

> **Not financial or audit advice.** This is an educational project. A finding is a selection for follow-up, not a conclusion of error or fraud. All detection rates are measured on synthetic data and do not carry over to real ledgers.

## Problem and context

Auditors test journal entries for signs of error or management override: duplicate invoices, amounts just below approval limits, round amounts, postings on weekends, gaps in document numbering, unusual amounts.

Tools that run such tests are common. What they rarely show is **how often each test is right**, and **how much review time its false alarms cost**.

This repository does three things:

1. **It runs eight standard tests** on a general-ledger CSV and frames each one as an auditor would: the assertion it relates to, what a finding does and does not prove, the follow-up procedure, and when not to use the test.
2. **It measures them honestly.**
   - A seeded generator builds realistic ledgers with injected anomalies, labelled in a separate ground-truth file that the detectors never read.
   - It also builds *benign look-alikes*, for example a legitimate monthly bill that resembles a duplicate.
   - It builds *clean* ledgers, so false-positive rates can be measured.
3. **It produces a working paper** (Excel or Markdown) that records which file was tested, by its SHA-256, and leaves columns for the auditor's conclusion.

## Results

All numbers below come from [`results/evaluation.md`](results/evaluation.md). That file is produced by one command, and CI fails if a fresh run differs from the committed file:

```bash
dotnet run --project src/AuditAnalytics.Cli -c Release -- evaluate --out results
```

**Setup:**
- 30 ledgers per scenario, about 11,500 journal entries each (`results/per_ledger.csv`);
- evaluation seeds 1001–1030, never used during development;
- detector parameters fixed in advance ([ADR-0016](docs/DECISIONS.md));
- scoring rules fixed before any number existed ([ADR-0018](docs/DECISIONS.md)).

Values are mean ± standard deviation over the 30 ledgers.

**Default scenario, per test:**

| Test | Findings per ledger | Precision | Recall | Review hours per ledger* |
|---|---|---|---|---|
| Duplicate invoices | 442.7 ± 69.4 | 7.9% ± 1.5 | 97.5% ± 3.1 | 73.8 ± 11.6 |
| Amounts just below an approval limit | 58.3 ± 13.7 | 19.8% ± 7.8 | 46.5% ± 10.5 | 9.7 ± 2.3 |
| Split purchases | 234.5 ± 52.6 | 13.0% ± 2.7 | 99.7% ± 1.8 | 39.1 ± 8.8 |
| Round amounts | 83.3 ± 14.1 | 16.7% ± 2.8 | 89.3% ± 8.3 | 13.9 ± 2.4 |
| Weekend and holiday postings | 15.0 ± 0.0 | 100.0% ± 0.0 | 100.0% ± 0.0 | 2.5 ± 0.0 |
| Document sequence gaps and reuse | 10.0 ± 0.0 | 100.0% ± 0.0 | 100.0% ± 0.0 | 1.7 ± 0.0 |
| Unusual amounts per account | 21.7 ± 7.4 | 58.5% ± 13.0 | 16.4% ± 14.2 | 3.6 ± 1.2 |

**All seven entry-level tests together:**

| Scenario | Recall | Precision | Review hours per ledger* |
|---|---|---|---|
| Clean (no anomalies) | n/a | 0.0% (every finding is a false alarm) | 126.3 ± 12.3 |
| Default | 86.1% ± 2.0 | 7.3% ± 0.9 | 144.2 ± 12.4 |
| Hard (only the harder variants) | 79.8% ± 2.9 | 6.9% ± 0.8 | 141.8 ± 12.2 |

\* Review time is an **assumption** of 10 minutes per finding, not a measurement.

**What this shows:**
- **Most review time goes to false alarms.** On a ledger with no anomalies at all, the tests still generate about 126 hours of review. The duplicate and split-purchase rules cause most of it. Their parameters were frozen before the evaluation; the cause analysis is in `results/evaluation.md` and [docs/LIMITATIONS.md](docs/LIMITATIONS.md).
- **Two tests score 100%, but that is an artefact of the generator, not a property of the tests.** The generator creates no benign weekend postings by manual users and no voided documents.
- **The harder variants defeat two tests, as predicted before the evaluation** ([ADR-0016](docs/DECISIONS.md)):
  - Amounts just below a limit, but outside the 5% band, are never found (recall 0%).
  - Modest outliers in accounts with a wide spread are never found either.
- **Benford's law is a weak screen at ledger level.** Clean ledgers in which 20% of purchase invoices got an invented amount raised a first-digit alarm in 9 of 30 ledgers. At 2% and 5% invented amounts it raised none.

**Stretch: Benford on real filings.** Five SEC EDGAR XBRL frames, each with one value per filer for one concept, all show "close" first-digit conformity (MAD 0.0027–0.0049). That is what Benford predicts for values spanning many orders of magnitude. It checks the implementation on real data and says nothing about any single company. Source and retrieval date: [`results/edgar_benford.md`](results/edgar_benford.md); command: `dotnet run --project src/AuditAnalytics.Cli -c Release -- edgar-benford --out results`. It needs `SEC_USER_AGENT` in `.env`, see `.env.example`.

## Architecture

```mermaid
flowchart LR
    subgraph Input
        CSV[Ledger CSV]
    end
    subgraph Library["Domain (no web, no file formats)"]
        Core["AuditAnalytics.Core<br/>8 detectors · Benford statistics<br/>monetary-unit sampling · calendar"]
    end
    Csv["AuditAnalytics.Csv<br/>strict RFC 4180 reader/writer"]
    Reporting["AuditAnalytics.Reporting<br/>LedgerAnalyzer · Excel/Markdown working paper"]
    Web["AuditAnalytics.Web<br/>REST API + Blazor Server UI"]
    Cli["AuditAnalytics.Cli<br/>generate · analyze · sample · evaluate · edgar-benford"]
    subgraph Evaluation["Evaluation (only place that sees ground truth)"]
        Gen["AuditAnalytics.Generator<br/>seeded ledgers + ground truth"]
        Eval["AuditAnalytics.Evaluation<br/>scoring per ADR-0018"]
    end
    Edgar["AuditAnalytics.Edgar<br/>polite SEC client + cache"]

    CSV --> Csv --> Reporting
    Core --> Reporting --> Web
    Reporting --> Cli
    Gen --> Eval --> Cli
    Core --> Eval
    Core --> Edgar --> Cli
```

- **One rule above all:** nothing a user touches can reach the ground truth. Architecture tests fail if Web or Reporting references the Generator or the Evaluation project, directly or transitively.
- **Core may use no package except MathNet.Numerics**, and it never references the web host or file formats.
- **Design decisions** are recorded as ADRs in [docs/DECISIONS.md](docs/DECISIONS.md).

## Data sources

| Source | What | Licence / terms | Retrieved |
|---|---|---|---|
| Synthetic generator (this repository) | All ledgers used for the evaluation and the demo | MIT, like the code. How it is generated: [docs/DATA_GENERATION.md](docs/DATA_GENERATION.md) | Generated on demand. Sample: [data/sample/](data/sample/) |
| U.S. Securities and Exchange Commission, EDGAR XBRL frames API (`data.sec.gov`) | Stretch only: five frames, one value per filer | Public information that "may be copied or further distributed" with citation requested (sec.gov privacy and dissemination notice). Fair access: declared User-Agent, at most 10 requests per second | 2026-12-10 (date and hash per frame in `results/edgar_benford.md`). Raw data is not committed; it is fetched by the command above |

No real company's ledger and no personal data are used. Belgian public holidays are computed in code ([ADR-0007](docs/DECISIONS.md)).

## Quickstart

Requirements: the .NET 10 SDK.

```bash
git clone https://github.com/Shannan-Dawn/audit-analytics-toolkit.git audit-analytics-toolkit && cd audit-analytics-toolkit
```

Run all tests:

```bash
dotnet test
```

Reproduce every evaluation number (takes a few seconds):

```bash
dotnet run --project src/AuditAnalytics.Cli -c Release -- evaluate --out results
```

Start the web app, then open http://localhost:5080:

```bash
dotnet run --project src/AuditAnalytics.Web --launch-profile http
```

More commands:

- Generate a ledger with ground truth:

  ```bash
  dotnet run --project src/AuditAnalytics.Cli -- generate --seed 42 --out artifacts/ledger-42
  ```

- Analyse a ledger and write a working paper:

  ```bash
  dotnet run --project src/AuditAnalytics.Cli -- analyze --ledger data/sample/default-small-seed42/ledger.csv --working-paper artifacts/wp.xlsx
  ```

- Monetary-unit sample of purchase invoices:

  ```bash
  dotnet run --project src/AuditAnalytics.Cli -- sample --ledger data/sample/default-small-seed42/ledger.csv --tolerable 150000 --seed 7
  ```

- REST API, while the web app runs:

  ```bash
  curl -F file=@data/sample/default-small-seed42/ledger.csv http://localhost:5080/api/analyses
  ```

- Docker. The image is built and smoke-tested in CI; it was not built on the development machine:

  ```bash
  docker build -t audit-analytics . && docker run --rm -p 127.0.0.1:8080:8080 audit-analytics
  ```

## Methodology

**Tests.** Each test's audit framing is in the app, in the working paper and in [ADR-0016](docs/DECISIONS.md): objective, population, assertion, what a finding does and does not indicate, follow-up procedure, and when not to use it. Every detector has unit tests with hand-computed cases.

| Test | Rule (parameters fixed before the evaluation) |
|---|---|
| Benford's law | First-digit and first-two-digits tests on purchase invoices of at least 10.00. Uses MAD with provisional conformity bands, chi-square, and per-digit z with continuity correction. Warns on small samples, narrow ranges and dominant amounts |
| Duplicate invoices | Same vendor and the same invoice number after normalisation; or the same vendor with amounts within 0.5% and dates within 30 days |
| Amounts just below an approval limit | Manual purchases and journals within 5% below a limit (illustrative limits 5,000 and 25,000) |
| Split purchases | Several invoices from one vendor within 7 days, each below a limit and at least 30% of it, together above it |
| Round amounts | Manual purchases and journals of at least 1,000 that are a multiple of 100; multiples of 1,000 score higher |
| Weekend and holiday postings | Manual entries (any series) posted on a Saturday, Sunday or Belgian public holiday |
| Document sequence gaps and reuse | Gaps and duplicate numbers per document series and year |
| Unusual amounts per account | Modified z-score on ln(amount) per account, flagged above 3.5 (Iglewicz and Hoaglin) |

**Synthetic data** ([docs/DATA_GENERATION.md](docs/DATA_GENERATION.md)):
- Vendors with Zipf-distributed volume and log-normal amounts per spend category;
- approval limits, posting calendars, payroll, depreciation and sales;
- a reproducible xoshiro256** random stream per generation step.

Anomalies come in an easy and a hard variant, next to benign look-alikes. Entry ids and document numbers are assigned last, so they reveal nothing about which entries were injected; leakage tests check this.

**Scoring** ([ADR-0018](docs/DECISIONS.md)):
- **Recall** counts anomaly *groups* inside each test's population.
- **Precision** counts *findings*, because a finding is what an auditor reviews. A finding counts as a true positive if it contains any injected anomaly.
- **Results** are mean and spread over 30 seeds per scenario.
- **Every false positive** is attributed to the look-alike that caused it, or to "unlabelled".
- **F1 is not reported**, because precision and recall count different units ([ADR-0022](docs/DECISIONS.md)).

**Monetary-unit sampling** ([ADR-0021](docs/DECISIONS.md)):
- Poisson reliability factors, tested against the published table;
- systematic selection from a documented random start;
- evaluation of overstatements with basic precision and incremental allowances.

## Limitations

The full list is in [docs/LIMITATIONS.md](docs/LIMITATIONS.md). The most important:

- **The data is synthetic.** The numbers describe this generator, not real ledgers. Both 100% scores are artefacts of what the generator does not create.
- **The false-alarm volume is high.** The duplicate rule B also flags ordinary recurring bills with consecutive invoice numbers. A fix would need a new ADR and a re-run, with both sets of numbers reported.
- **Benford MAD thresholds come from secondary sources.** They have not yet been checked against Nigrini (2012) (ADR-0010).
- **Review time is an assumption** of 10 minutes per finding, not a measurement.
- **The web app is for local use only.** It has no sign-in, no rate limiting and no persistence. The working paper has no sign-off workflow.
- **Results are reproduced on Linux in CI**, but .NET maths functions are not guaranteed bit-identical across platforms; `evaluation.json` therefore rounds to 12 significant digits (ADR-0018 amendment).

## Roadmap

- Revise the duplicate rule B (exclude consecutive invoice numbers from one vendor) under a new ADR, and report old and new numbers.
- Check the Benford MAD thresholds against Nigrini (2012).
- Generator: benign weekend postings and voided documents, so the two "perfect" tests can be measured fairly.
- An ML.NET anomaly detector compared with the rule-based tests under its own protocol.
- Monetary-unit sampling in the UI and the working paper; planning with expected misstatement.
- Persistence and a review/sign-off workflow.

## Licence

MIT for the code in this repository, see [LICENSE](LICENSE). EDGAR data belongs to its source (see [Data sources](#data-sources)).

## Contact

Shannan Dawn · GitHub: [@Shannan-Dawn](https://github.com/Shannan-Dawn) · [shannan.dawn@icloud.com](mailto:shannan.dawn@icloud.com)
