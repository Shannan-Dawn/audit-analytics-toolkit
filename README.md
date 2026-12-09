# Audit Analytics Toolkit

> Work in progress. This README is a placeholder; the full version (results, architecture, data sources, quickstart) is written in the final phase, using only numbers produced by code in this repository.

A C#/.NET toolkit that runs standard journal-entry tests (Benford's law, duplicates, threshold-hugging, round amounts, weekend/holiday postings, sequence gaps, outliers) on general-ledger data, measures their precision and recall on a synthetic ledger with labelled injected anomalies, and writes audit-style working papers.

**Not financial or audit advice.** Findings are leads for follow-up, not conclusions of error or fraud.

## Status

- [x] M0 Solution skeleton, CI, secret scanning
- [x] M1 Synthetic ledger generator with ground truth
- [x] M2 Detection library (TDD)
- [x] M3 Evaluation harness and results
- [x] M4 API, Blazor UI, working-paper export
- [ ] M5 README, demo, review

## Generate a synthetic ledger

```bash
dotnet run --project src/AuditAnalytics.Cli -- generate --seed 42 --scenario default --out artifacts/ledger-42
```

Run all eight detectors on a ledger (never reads ground truth):

```bash
dotnet run --project src/AuditAnalytics.Cli -- analyze --ledger data/sample/default-small-seed42/ledger.csv
```

Reproduce every evaluation number (30 ledgers per scenario; runs in seconds):

```bash
dotnet run --project src/AuditAnalytics.Cli -c Release -- evaluate --out results
```

Results: [results/evaluation.md](results/evaluation.md). CI fails if the committed results differ from a fresh run.

Write a working paper (Excel or Markdown) for a ledger:

```bash
dotnet run --project src/AuditAnalytics.Cli -- analyze --ledger data/sample/default-small-seed42/ledger.csv --working-paper artifacts/working-paper.xlsx --prepared-by "Your name"
```

Run the web app (Blazor UI and REST API, local only) and open http://localhost:5080:

```bash
dotnet run --project src/AuditAnalytics.Web --launch-profile http
```

The API takes the same ledger CSV ([ADR-0020](docs/DECISIONS.md)):

```bash
curl -F file=@data/sample/default-small-seed42/ledger.csv http://localhost:5080/api/analyses
```

```bash
curl -F file=@data/sample/default-small-seed42/ledger.csv -o working-paper.xlsx "http://localhost:5080/api/working-papers?format=xlsx"
```

How the data is generated, and why it is not rigged in favour of the detectors: [docs/DATA_GENERATION.md](docs/DATA_GENERATION.md). A small example is committed in [data/sample/](data/sample/).

## Licence

MIT, see [LICENSE](LICENSE).
