# Limitations

Known limitations, kept up to date as the project grows. If something here is fixed, it moves to the changelog in the README roadmap.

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
- The Benford detector refuses a ledger without purchase invoices of at least 10.00, instead of returning an empty result.

## Engineering

- The generator uses `Math.Log`, `Math.Exp` and `Math.Cos`, which .NET does not guarantee to return bit-identical results on every platform. A last-digit difference could change an amount by a cent and therefore a result. The committed results were produced on macOS arm64; the `evaluation-reproducible` CI job (Linux x64) checks them, and has not run yet because the repository has not been pushed. If it fails, the canonical results should be regenerated on CI, or the generator should avoid platform maths.

- No persistence: findings are not stored between sessions (ADR-0002).
- No authentication: the web app is a local or demo tool, not a multi-user service.
