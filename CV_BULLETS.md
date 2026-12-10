# CV bullets, pitch and interview preparation

Every number here is produced by code in this repository. The table in section 2 maps each number to the command or file that produces it. If code changes, re-run the command and update this file; never round a number up.

## 1. Candidate CV bullets (pick 2–3)

1. **Built an audit-analytics toolkit in C#/.NET 10** with eight journal-entry tests (Benford, duplicates, approval-limit hugging, split purchases, round amounts, weekend postings, sequence gaps, outliers). Measured them on 90 seeded synthetic ledgers with labelled anomalies: combined recall 86.1%, at a precision of 7.3%. Quantified the false-alarm cost at about 126 review hours on a ledger with no anomalies.
2. **Designed an evaluation that cannot flatter itself.**
   - Separate ground truth, benign look-alikes and clean ledgers, and parameters frozen before scoring.
   - The evaluation runs from one command; CI fails if the committed results drift.
   - Showed that Benford's law raised an alarm in only 9 of 30 ledgers even with 20% invented amounts.
3. **Delivered an ASP.NET Core REST API and Blazor UI** that export an audit working paper in Excel. Each finding comes with its audit assertion, follow-up procedure and the SHA-256 of the tested file. Also built monetary-unit sampling and Benford on 5 SEC EDGAR frames. The repository has 236 xUnit tests and CI with secret scanning.

## 2. Where each number comes from

| Number | Meaning | Command | File |
|---|---|---|---|
| 8 | Detectors in the catalogue | `dotnet run --project src/AuditAnalytics.Cli -- analyze --ledger data/sample/default-small-seed42/ledger.csv` (lists JET-01 to JET-08) | `src/AuditAnalytics.Core/Detection/DetectorCatalog.cs` |
| 90 | Entry-level evaluation ledgers: 3 scenarios × 30 seeds | `dotnet run --project src/AuditAnalytics.Cli -c Release -- evaluate --out results` | `results/evaluation.md` (header) |
| 150 | Benford ledger-level evaluation ledgers: 5 shares × 30 seeds | same | `results/evaluation.md`, Benford table |
| 86.1% ± 2.0 | Recall of all entry-level detectors together, default scenario | same | `results/evaluation.md`, "All entry-level detectors together" |
| 7.3% ± 0.9 | Entry-level precision of the same | same | same |
| 126.3 ± 12.3 | Review hours per **clean** ledger (assumption: 10 minutes per finding) | same | same, clean row |
| 9 of 30 | First-digit Benford alarms at 20% invented amounts | same | `results/evaluation.md`, Benford table |
| 0 of 30 | First-digit Benford alarms at 2% and at 5% | same | same |
| 97.5% / 7.9% | Duplicate-invoice recall and precision, default | same | `results/evaluation.md`, default table |
| 0.0% | Recall on hard threshold-hugging and hard outlier variants | same | `results/evaluation.md`, recall by type |
| 236 | xUnit tests, all passing | `dotnet test -c Release` (summary line `total: 236`) | — |
| 5 | SEC EDGAR XBRL frames analysed (24,765 filer values in total) | `dotnet run --project src/AuditAnalytics.Cli -c Release -- edgar-benford --out results` | `results/edgar_benford.md` |
| 0.0027–0.0049 | First-digit MAD on those frames ("close") | same | same |

Do **not** put the 100% precision or recall of the weekend-posting and sequence tests on a CV. They come from what the generator does not create (no benign look-alikes), not from the tests.

## 3. Sixty-second pitch

> Auditors run standard tests on journal entries: duplicates, amounts just under approval limits, weekend postings, Benford's law. What you rarely see is how often those tests are right, and what their false alarms cost the team.
>
> So I built a toolkit in C# and .NET that runs eight of these tests. I also built a generator that produces realistic synthetic ledgers with injected anomalies, stored in a separate answer key the tests never see. It includes legitimate look-alikes, like recurring monthly bills, and completely clean ledgers.
>
> I froze the parameters and the scoring rules first, then measured on 90 ledgers. Together the tests found 86% of the anomalies, but only 7% of the flags were real. On a ledger with nothing wrong, the flags still cost roughly 126 review hours at ten minutes each. Benford's law barely reacted even when a fifth of the invoices were invented.
>
> The results run from one command, and CI fails if they change. There's an API and a web UI that export an Excel working paper: for every finding, the assertion, what it does and doesn't prove, and the follow-up procedure. What I learned is that the hard part of audit analytics isn't computing the test. It's designing the population and the follow-up so the team isn't buried in false positives.

## 4. Ten likely interview questions

**1. Your precision is 7%. Isn't the toolkit useless?**
Not useless, but it is not a finished screening tool either, and I report that rather than hide it.
- Recall is high for the rule-based tests: 97.5% for duplicates and 99.7% for split purchases. So the problem is volume, not blindness.
- The evaluation shows where the volume comes from. Most duplicate false positives are "unlabelled": ordinary invoices that happen to match rule B, which compares amounts and dates. I saw in the UI that it flags consecutive invoice numbers from the same vendor about a month apart.
- The next step is a targeted rule change under a new ADR, reporting both the old and the new numbers. In practice an auditor would also tune populations to the client's own approval matrix and risk assessment.

**2. Why build synthetic data instead of using a real ledger?**
- Real ledgers have no answer key, so precision and recall cannot be measured on them.
- Real ledgers are confidential, and I set myself the rule of using no employer material at all.

The price is that the numbers describe my generator, not reality. To keep it from being rigged:
- the generation is fully documented;
- benign look-alikes and clean ledgers are included;
- I wrote down in advance which tests I expected to fail, and they did.

**3. How do you know the detectors did not cheat by seeing the labels?**
- The ground truth is a separate file, and the detection library has no reference to the generator. Architecture tests enforce that, including for the web project.
- Entry ids and document numbers are assigned after generation in date order, so an id cannot reveal an injected entry.
- I tested the leakage tests themselves: I introduced a deliberate leak and checked that the tests failed.

**4. Two tests score 100%. Why don't you lead with that?**
- The generator creates no legitimate manual weekend postings and no voided documents. Those tests therefore never meet a look-alike.
- 100% here says something about my data, not about the tests. It is listed in LIMITATIONS, and adding those look-alikes is on the roadmap.

**5. Explain Benford's law and when you should not use it.**
- In many naturally occurring datasets that span several orders of magnitude, the first digit is 1 about 30% of the time, falling to about 4.6% for 9 (log10(1 + 1/d)).
- I test the first digit and the first two digits with three statistics: mean absolute deviation, chi-square, and per-digit z.
- Do not use it for assigned numbers, prices with a narrow range, amounts with thresholds, or small samples. The tool warns about sample size, range and dominant amounts.
- My evaluation also shows its limit: with 20% invented amounts it raised an alarm in only 9 of 30 ledgers. It is a population-level screen, not a way to find individual entries.

**6. Why is precision measured per finding and recall per anomaly?**
- A finding is the unit an auditor reviews, so precision should count findings.
- An anomaly is the unit the client cares about: a split purchase in three parts is one problem, not three. So recall counts groups.
- Because the units differ, I do not report F1: it would suggest a precision the numbers do not have.

**7. How do you make sure the README numbers are real?**
- One command, with fixed seeds, produces `results/evaluation.md` byte-identically.
- A CI job reruns it and fails if the committed file differs.
- Every number in the README and in this file maps to that command in the table above.
- That check caught something real on its first run. macOS and Linux differed in the 16th digit of a few Benford statistics, because `Math.Log10` is not bit-identical across CPU architectures. No reported number changed. I fixed it by writing 12 significant digits in the JSON and recorded it as an amendment to the protocol.

**8. What does a finding prove, and what would you do next as an auditor?**
- A finding is a lead, not a conclusion. Each test records what it does not prove; for example, two similar invoices do not prove a double payment.
- The follow-up for duplicates is to vouch both invoices to source documents, look for a credit note or recovered overpayment, and check the payment run.
- The working paper has empty columns for the conclusion, a comment and the reviewer. It records the SHA-256 of the file, so the evidence is tied to exactly the data tested.

**9. Walk me through the architecture.**
- **Core** holds the detectors, the Benford statistics and monetary-unit sampling. It has no web, no file formats and only MathNet as a package.
- **Csv** is a strict parser that rejects Belgian or US number formats instead of guessing.
- **Reporting** analyses a ledger and writes working papers.
- **Web** is one ASP.NET Core host with a minimal API and a Blazor Server UI.
- The **Generator** and **Evaluation** projects are the only ones that touch ground truth.

Each decision is an ADR with alternatives: for example, why there is no database (stateless and private), and why ClosedXML and not EPPlus (licence).

**10. What would you do differently, or next?**
- Revise the duplicate rule and re-measure under a new ADR.
- Check the Benford MAD thresholds against Nigrini's book; right now they come from secondary sources.
- Add weekend and voided-document look-alikes, so the two "perfect" tests get a fair evaluation.
- Measure real review times instead of assuming 10 minutes.
- On the engineering side: authentication and persistence before anyone could host it.
