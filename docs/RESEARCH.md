# Project Enron: Research and Development Plan

Status: plan, not results. Nothing below has been run yet.

## One-line goal

Build a corporate-collapse and accounting-risk early-warning tool whose value is **honest, out-of-time evidence** that it works, not another score screener.

## Research question

Does an interpretable composite (Beneish M-score, Altman Z-score / Z'', insider-trading and regulatory signals) catch more problem firms **out-of-time** than the plain M-score alone? Does it hold on Indian companies, and for which type of user is it actually useful?

## Rules for the whole project

1. Always train on earlier years and test on later years. Never use random splits for headline numbers (report them only to show how much they inflate results).
2. Use numbers as originally filed. Restated figures leak the future.
3. Report top-1% and top-5% capture per year, not accuracy.
4. Report negative results. A composite that fails to beat the M-score is still a result.
5. Each phase has a gate. If a gate fails, stop adding features and write up what you have.
6. No paid data or paid APIs. Zero spend.

## Phases

### A. Honest baseline (1-2 weeks)
- [ ] Read: Bao et al. 2020 (J. Accounting Research); Dechow et al. 2011 (F-score); Beneish 1999.
- [ ] For each paper note: random or temporal split? How were labels built?
- [ ] Download the public Bao fraud panel (verify size and fields yourself before relying on them).
- [ ] Check which Beneish inputs the panel's raw items cover (8-variable and 5-variable versions).
- [ ] Port the temporal-split guard from ReturnRisk (`DataLoader.SplitByTime`, `AssertSplitIsValid`).
- [ ] Compute M-score and Z-score in C#. Measure top-1% and top-5% fraud capture per test year.
- [ ] Also run the random-split version and record the inflation gap.
- **Gate 1:** a trustworthy baseline table exists and the inflation gap is measured.

### B. Composite score
- [ ] Add one signal at a time: insider transactions (SEC Forms 3/4/5 data sets), regulatory events, executive signals.
- [ ] Keep a signal only if out-of-time capture improves.
- **Gate 2:** composite beats plain M-score out-of-time, or it does not. Either way, write it up. If it does not, stop adding signals.

### C. Decision layer
- [ ] Turn scores into "investigate or not": investigate when p x loss-if-missed > review cost.
- [ ] Define four user profiles with their own cost ratios: auditor, lender, retail investor, regulator.
- [ ] Sweep the cost ratio and show where the same score helps one user and not another.
- [ ] Source cost ranges from the literature (Beneish cost-of-errors work, audit-hour pricing). Report as ranges, not one true number.

### D. Label-bias check
- [ ] Enforcement-based labels mean "unlabeled" = "not caught", not "clean".
- [ ] Test sensitivity of results to this, in the style of the ReturnRisk selective-labeling sweep.

### E. India extension (conditional)
- [ ] Count labelled Indian cases first: SEBI orders, NFRA orders, BSE auditor-resignation and forensic-audit disclosures.
- [ ] If the count is too small to evaluate on (rough floor: ~50), narrow the claim to US evidence and list India as future work.
- **Gate 4:** go or no-go on India, decided by the count.

### F. Extraction agent (only after Gate 2)
- [ ] Read a filing, check accounting identities (e.g. assets = liabilities + equity), compare against XBRL, send conflicts to a human.
- [ ] Use the two-pass pattern from the WaiverPro agent: deterministic checks first, LLM only for the rest, cited output.
- [ ] Do not label anything "verified" without a human-review gate.

### G. Dashboard and write-up
- [ ] Dashboard shows validated results only, not demo values.
- [ ] README leads with the honest numbers, including negative ones.
- [ ] Fix the known gaps listed in the README (recovery data not imported, missing endpoint, comparison page not a tab).

## Data sources (all free)

- Bao et al. public fraud panel (labelled firm-years).
- SEC EDGAR companyfacts and submissions (no API key; check current rate limits).
- SEC Financial Statement and Notes data sets (include filing dates, useful for point-in-time checks).
- SEC Insider Transactions data sets (Forms 3/4/5).
- Enron email corpus (optional, for the Enron case study only).

## Not building yet

Graph layer, narrative agent, recovery-company expansion, paid data, MCP server. Revisit only after Gate 2.

## Why this is different

- The evaluation protocol is the product (honest vs inflated numbers).
- Scores are framed as triage, with per-user cost profiles.
- Built in C#/.NET in a space dominated by Python.
- India angle only if the label count supports it.

## Known risks

- Honest out-of-time performance may be modest. That is a finding, not a failure.
- Labels reflect enforcement, not fraud itself.
- India may not have enough labelled cases.
