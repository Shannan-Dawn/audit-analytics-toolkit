# Limitations

Known limitations, kept up to date as the project grows. If something here is fixed, it moves to the changelog in the README roadmap. The sceptical end-of-project review is in [REVIEW.md](REVIEW.md).

## Data

- **All evaluation data is synthetic.** Precision and recall measured here describe performance on this generator, not on any real company's ledger. Real ledgers have different volumes, account structures and control environments.
- The generator models one entity, one currency (EUR) and one fiscal calendar. There is no VAT, no customer receipts, no intercompany and no foreign currency (ADR-0012).
- Clean ledgers are built from log-normal mixtures, which favours Benford conformity; the measured first-digit MAD on clean ledgers is 0.0067 ± 0.0034 (`results/evaluation.md`). The false-alarm rate of 0% at the "Nonconformity" level holds for this generator only.
- A single dominant vendor with a narrow price range can push a correct population towards nonconformity. Benford's applicability warnings (sample size, range, dominant amount) do not detect this; stratifying by vendor before testing would.
- Hard anomaly variants and benign look-alikes are our own design. They make the evaluation less circular, not realistic. See docs/DATA_GENERATION.md.
- The generator has no legitimate manual weekend postings and no voided or cancelled documents. The off-hours and document-sequence detectors therefore face no look-alikes, and their precision on this data says nothing about real ledgers.
- The fabricated-amounts model (uniform amounts) is an assumption about how people invent numbers, not an empirical finding.

## Methodology

- **An anomaly is a lead, not a conclusion.** None of the tests can establish error or fraud; they only select items for follow-up by an auditor.
- Benford MAD thresholds currently come from secondary sources (see ADR-0010).
- Only Belgian national public holidays are modelled (ADR-0007).
- Detector parameters were fixed before evaluation (ADR-0016) and are not tuned to the synthetic data. A plausibility run (not a measured result) already showed that the near-duplicate rule and the split-purchase detector flag many legitimate invoices from high-volume vendors.
- The Benford test is reported as "not applicable" on a ledger without purchase invoices of at least 10.00 (ADR-0019); the other tests still run.
- The duplicate-invoice rule B (same vendor, amount within 0.5%, within 30 days) also flags consecutive invoice numbers from the same vendor about a month apart, i.e. ordinary recurring bills. Excluding consecutive invoice numbers would likely cut its false positives, but the parameters are frozen for the evaluation (ADR-0016, ADR-0018); a change needs a new ADR and a re-run, with old and new numbers both reported.

## Engineering

- The generator uses `Math.Log`, `Math.Exp` and `Math.Cos`, which .NET does not guarantee to return bit-identical results on every platform. A last-digit difference could change an amount by a cent and therefore a result. The committed results were produced on macOS arm64; the `evaluation-reproducible` CI job (Linux x64) checks them, and has not run yet because the repository has not been pushed. If it fails, the canonical results should be regenerated on CI, or the generator should avoid platform maths.

- No persistence: findings are not stored between sessions (ADR-0002).
- No authentication: the web app is a local or demo tool, not a multi-user service.

## Web application and working paper

- No sign-in, no rate limiting and no HTTPS configuration: the web host is meant to run locally (`localhost`) for a demo. Do not expose it to the internet as it is.
- Analyses run in memory and nothing is stored (ADR-0002). A 20 MB upload limit protects memory, but a single analysis of a large file still runs on the request thread.
- Excel column widths are fixed rather than measured, because measuring text needs fonts installed on the server.
- The working paper is a review aid. It has no sign-off workflow, no version history and no cross-referencing to other audit files.
- The UI is tested by an in-process smoke test (the page renders) and by hand in a browser; there are no automated end-to-end browser tests.


## EDGAR Benford stretch

- One value per filer for one concept: conformity across thousands of companies spanning many orders of magnitude is expected and says nothing about any single company.
- Excluded values are almost all zeros (independently recomputed: 33 of 34 for Assets, 163 of 164 for Revenues).
- The `Revenues` tag is only one of several revenue tags (many filers use `RevenueFromContractWithCustomerExcludingAssessedTax`), so that frame covers a subset of filers.
- Frames change as late filings arrive; `results/edgar_benford.md` records the retrieval date and response hashes. The raw responses are cached locally in `data/edgar/` and not committed; CI does not re-run this command because it needs network access and a personal User-Agent.
