# Sceptical review: the five weakest points

Written at the end of M5 (2026-12-10) from the point of view of a sceptical hiring manager. For each point: what they will think, and what to say. These are not fixed by rewording; the honest answer is the defence.

## 1. "You graded your own exam."

**The weakness.**
- The same author wrote the generator, the detectors and the scoring.
- Every precision and recall number describes this generator, not a real ledger.
- A reviewer may suspect the anomalies were shaped to fit the tests.

**What to say.**
- Without an answer key there is no precision or recall at all. Real ledgers have no labels, and the only real ones I could get would have been confidential.
- I limited the circularity in four ways:
  - the generation is fully documented (docs/DATA_GENERATION.md);
  - benign look-alikes and clean ledgers are part of every run;
  - parameters and scoring rules were frozen before any number existed (ADR-0016, ADR-0018);
  - the outcome was written down in advance, including which tests would fail. Hard threshold-hugging and hard outliers were predicted to reach 0% recall, and they did.
- Then point to the results that look bad: a rigged evaluation would not report 7% precision.

## 2. "The tool drowns an audit team in false alarms, and you didn't fix it."

**The weakness.**
- On a clean ledger the tests produce about 126 review hours of false alarms, assuming 10 minutes per finding.
- The duplicate rule B and the split-purchase test cause most of them.
- The cause was found but deliberately left unfixed.

**What to say.**
- Changing parameters after seeing the evaluation data would turn the evaluation into a fitting exercise.
- The protocol says any change needs a new ADR, a re-run, and both sets of numbers reported.
- I know the likely cause: recurring bills with consecutive invoice numbers about a month apart. I know the fix to try, and it is the first roadmap item.
- Being able to explain where the false alarms come from is exactly the audit judgement the project is meant to show.

## 3. "Some of your methodology rests on numbers you didn't verify."

**The weakness.**
- The Benford MAD conformity bands come from secondary sources, not from Nigrini (2012) itself.
- The 10 minutes per finding is an assumption.
- The two 100% scores are artefacts of a generator that creates no legitimate manual weekend postings and no voided documents.

**What to say.**
- All three are labelled where they appear: ADR-0010 marks the bands as provisional; the results and README call the review time an assumption; LIMITATIONS explains the 100% scores.
- I chose to report them openly rather than drop the numbers.
- The fixes are concrete:
  - check the table in the book;
  - time real reviews, or ask practitioners for estimates;
  - add the missing look-alikes.

## 4. "It has never run anywhere except your laptop."

**The weakness.**
- CI has never executed, because the repository has not been pushed yet.
- The committed results were produced on macOS arm64. .NET does not guarantee bit-identical `Math.Log` and `Math.Exp` across platforms, so the Linux reproducibility job may fail on the first run.
- The Docker image has never been built (no Docker on the development machine).
- The web app has no authentication, no persistence and no browser end-to-end tests.

**What to say.**
- Each of these is listed in LIMITATIONS, and I would not claim otherwise.
- **Before the repository goes public:** push it, watch the first CI run, and either regenerate the canonical results on CI or remove platform maths from the generator. If that happens, the README numbers change, and the README and CV_BULLETS.md are updated from the new results file.
- The web app was scoped as a local demo (ADR-0002, ADR-0020). Authentication and storage come first in any hosted version.

## 5. "Did you actually build this, and can you explain it?"

**The weakness.**
- The repository is large for a 2–4 week student project: 17 projects (8 libraries and applications, 9 test projects), 22 ADRs and 232 tests.
- It was built with an AI coding assistant.
- An interviewer will probe whether you understand the details, or only the summary.

**What to say.**
- Be open about using an AI assistant, and then show ownership:
  - you set the rules (no employer data, no invented numbers, frozen protocol);
  - you approved every design decision;
  - you can explain the core logic without notes.
- **Before interviews, be able to explain from memory:**
  - the Benford statistics and their limits;
  - why precision counts findings and recall counts groups;
  - how leakage is prevented;
  - the modified z-score and why it misses modest outliers;
  - how monetary-unit sampling computes the upper misstatement limit.
- **Practise on the code itself.** Change a detector parameter in a branch, re-run the evaluation and explain the shift in the numbers. That is the best preparation.
