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
