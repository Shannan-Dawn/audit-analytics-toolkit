# Limitations

Known limitations, kept up to date as the project grows. If something here is fixed, it moves to the changelog in the README roadmap.

## Data

- **All evaluation data is synthetic.** Precision and recall measured here describe performance on this generator, not on any real company's ledger. Real ledgers have different volumes, account structures and control environments.
- The generator models one entity, one currency (EUR) and one fiscal calendar. There is no VAT, no customer receipts, no intercompany and no foreign currency (ADR-0012).
- The clean ledger is close to Benford's distribution **by construction** (log-normal mixtures; the measured MAD on clean ledgers is TODO, produced by the evaluation in M3). Benford's false-alarm rate measured here is therefore optimistic.
- Hard anomaly variants and benign look-alikes are our own design. They make the evaluation less circular, not realistic. See docs/DATA_GENERATION.md.
- The fabricated-amounts model (uniform amounts) is an assumption about how people invent numbers, not an empirical finding.

## Methodology

- **An anomaly is a lead, not a conclusion.** None of the tests can establish error or fraud; they only select items for follow-up by an auditor.
- Benford MAD thresholds currently come from secondary sources (see ADR-0010).
- Only Belgian national public holidays are modelled (ADR-0007).

## Engineering

- No persistence: findings are not stored between sessions (ADR-0002).
- No authentication: the web app is a local or demo tool, not a multi-user service.
