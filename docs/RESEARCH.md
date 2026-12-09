# Project Enron: Research and Development Plan

Status: Phase A baseline run (results at the bottom of this file). Phases B-G are still plan only.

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
- [x] Download the public Bao fraud panel (verify size and fields yourself before relying on them).
- [x] Check which Beneish inputs the panel's raw items cover (8-variable and 5-variable versions). SGAI is missing from the panel.
- [ ] Port the temporal-split guard from ReturnRisk (`DataLoader.SplitByTime`, `AssertSplitIsValid`).
- [x] Compute M-score and Altman Z / Z'' in C#. Measure top-1% and top-5% fraud capture per test year.
- [x] Also run the random-split version and record the inflation gap.
- **Gate 1:** a trustworthy baseline table exists and the inflation gap is measured. PASSED 2026-12-09.

### B. Composite score
- [ ] Add one signal at a time: insider transactions (SEC Forms 3/4/5 data sets), regulatory events, executive signals.
- [ ] Keep a signal only if out-of-time capture improves.
- **Gate 2:** composite beats plain M-score out-of-time, or it does not. Either way, write it up. If it does not, stop adding signals.

### C. Decision layer
- [x] Turn scores into "investigate or not": investigate when p x loss-if-missed > review cost. Done as value = hits x (L/c) - firms reviewed.
- [ ] Define four user profiles with their own cost ratios: auditor, lender, retail investor, regulator. NOT DONE: no sourced per-user ratios yet. The sweep over L/c stands in for it; the regulator is better modelled as a fixed review capacity.
- [x] Sweep the cost ratio and show where the same score helps one user and not another.
- [ ] Source cost ranges from the literature (Beneish cost-of-errors work, audit-hour pricing). Report as ranges, not one true number. PARTIAL: only abstract-level sources read (see Phase C results).

### D. Label-bias check
- [x] Enforcement-based labels mean "unlabeled" = "not caught", not "clean".
- [x] Test sensitivity of results to this, in the style of the ReturnRisk selective-labeling sweep. Done two ways: analytic detection-rate sweep and a positive-label learning curve (Phase D results).

### E. India extension (conditional)
- [ ] Count labelled Indian cases first: SEBI orders, NFRA orders, BSE auditor-resignation and forensic-audit disclosures.
- [ ] If the count is too small to evaluate on (rough floor: ~50), narrow the claim to US evidence and list India as future work.
- **Gate 4:** go or no-go on India, decided by the count.

### F. Extraction agent (only after Gate 2)
- [ ] Read a filing, check accounting identities (e.g. assets = liabilities + equity), compare against XBRL, send conflicts to a human.
- [ ] Use the two-pass pattern from the WaiverPro agent: deterministic checks first, LLM only for the rest, cited output.
- [ ] Do not label anything "verified" without a human-review gate.

### G. Dashboard and write-up
- [x] Dashboard shows validated results only, not demo values. `validation/ModelExport` run 2026-12-10 reproduces 12/42 and 15/46; the three screens were checked on real output; evidence cards carry the Phase B, rolling, size and label-bias results with their sources. Code: `validation/ModelExport`, `dashboard/EnronDashboard`.
- [x] README leads with the honest numbers, including negative ones (rewritten 2026-12-10; the old Enron demo is kept as Part 2, labelled illustrative).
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

## Phase A results (run 2026-12-09)

Data: Bao et al. JAR 2020 public panel, 146,045 firm-years (1990-2014), 964 fraud firm-years. Walk-forward test years 2003-2014 (373 fraud firm-years): train on 1991 up to test year minus 2, test on the test year. Serial-fraud fix: training labels are blanked for cases that are also frauds in the test year. Preprocessing is label-free and fitted on training rows only (median fill, clip at 1st/99th percentile). All code is C# (`validation/`).

| Method | Top 1% caught | Top 5% caught | Mean AUC |
|---|---|---|---|
| Random picking (simulation, 200,000 draws) | about 3.7 (range 1-8) | about 18.6 (range 11-27) | 0.50 |
| M-score, approximate, same rows (unscorable ranked last) | 5 | 26 | n/a |
| Logistic regression, 14 ratios | 14 | 40 | 0.720 |
| LightGBM, 14 ratios | 11 | 42 | 0.692 |
| LightGBM, 28 raw items + 14 ratios | 13 | 50 | 0.711 |

LightGBM settings were fixed before the run and not tuned on test years: 8 leaves, 100 rows minimum per leaf, learning rate 0.05, 300 trees.

What the numbers say:
- The approximate M-score is not distinguishable from random picking. The learned models are above random, but see the bootstrap section below: at the top 1% the margin is thin once repeated firms are accounted for.
- The three learned models are not separable from each other. Top 1% moves between 11 and 14 and top 5% between 40 and 50. A Python cross-check of LightGBM (28 raw + 14 ratios) gave 12 and 41 for the same intended settings, so implementation details alone move top 5% by about 9 hits. Differences of that size are noise.
- The serial-fraud fix matters for flexible models. LightGBM on 28 raw + 14 ratios without the fix catches 25 / 72 (AUC 0.754) against 13 / 50 (AUC 0.711) with it. The extra is the model recognising the same firms in train and test, not skill. For logistic regression the fix changes almost nothing (14 vs 15).

Known limits:
- The M-score is approximate: SGAI is missing, PP&E is gross, accruals come from the balance sheet. About 24% of firm-years cannot be scored.
- The 373 test fraud firm-years come from fewer cases, because one case can span several years.
- Labels for 2012-2014 are sparse because of enforcement lag (2013: 11, 2014: 4).
- Hit counts are small, so a one-hit difference is not evidence.
- The replication repo's numbers are self-reported and unverified.

Gate 1 status: passed. See the Gate 1 extras section below for Altman and the random-split result.

## Phase B step 1 results (run 2026-12-09, `validation/ModelPhaseB`)

Canonical table from now on: one program, one run, same walk-forward protocol (serial-fraud fix on), with firm-level bootstrap intervals (1,000 resamples of whole firms by gvkey, seed 7). The Phase A table above came from separate programs and is kept as history.

| Model | Top 1% caught | 95% interval | Top 5% caught | 95% interval | NDCG@1% | NDCG@5% |
|---|---|---|---|---|---|---|
| Random picking | 1% | n/a | 5% | n/a | n/a | n/a |
| Logistic, 14 ratios | 12 (3.2%) | 1.4-5.9% | 42 (11.3%) | 7.2-15.5% | 0.024 | 0.064 |
| LightGBM, 28 raw + 14 ratios | 15 (4.0%) | 1.7-7.3% | 46 (12.3%) | 8.3-17.0% | 0.031 | 0.060 |
| LightGBM + 58 trajectory features | 16 (4.3%) | 1.8-7.1% | 51 (13.7%) | 9.4-18.5% | 0.030 | 0.065 |
| Rank-average of logistic and LightGBM | 8 (2.1%) | 0.8-3.7% | 47 (12.6%) | 8.3-17.2% | 0.019 | 0.062 |

Trajectory features: for each of the 28 raw items, the change from t-1 to t and from t-2 to t-1 (scaled by average assets; csho and prcc_f as log change), plus two has-history flags. Rule fixed before the run.

Paired differences (95% interval, percentage points; share of resamples where the first model is better):
- LightGBM raw+ratios minus logistic: top 1% -2.8 to 4.4 (0.58); top 5% -4.6 to 7.2 (0.63).
- Trajectory LightGBM minus plain LightGBM: top 1% -1.9 to 2.2 (0.46); top 5% -2.0 to 4.4 (0.78).
- Trajectory LightGBM minus logistic: top 1% -2.5 to 4.1 (0.64); top 5% -3.7 to 8.9 (0.78).
- Ensemble minus logistic: top 1% -3.5 to 0.6 (0.08); top 5% -3.2 to 6.5 (0.73).

Conclusions:
- All learned models are above random at the top 5% (lower bounds 7.2-9.4% against 5%). At the top 1% the lower bounds (1.4-1.8%) only just clear 1%, so evidence of skill at the very top is thin.
- No model is demonstrably better than another. Every paired interval includes zero.
- Trajectory features fail the adoption rule written in the code (interval entirely above zero at top 5%, not below zero at top 1%). Result: no demonstrated gain. The point estimate is the best in the table, but the data cannot separate it from plain LightGBM.
- The rank-average ensemble probably hurts the very top (top 1% difference -3.5 to 0.6; better in only 8% of resamples). Reported as a negative result.
- Re-running one program reproduces its output exactly (`ModelLgbm` was re-run and matched line for line). But different programs with the same intended settings differ by a few hits: LightGBM gave 13 / 50 in `ModelLgbm` and 15 / 46 here, and logistic gave 14 / 40 in `ModelBaseline` and 12 / 42 here. The cause is not verified. Differences of a few hits should be treated as implementation sensitivity, not evidence.

What the interval does not cover: retraining variance (only test-sample uncertainty is resampled); firms are the resampling unit, which treats a firm's different cases as one cluster.

## Gate 1 extras (run 2026-12-09, `validation/ModelExtras`)

### Altman Z and Z'' (no training, same test years 2003-2014, 373 frauds)

| Score | Top 1% | Top 5% | Mean AUC |
|---|---|---|---|
| Altman Z, low Z = risky (as designed) | 0 | 1 (0.3%) | 0.419 |
| Altman Z'', low Z = risky (as designed) | 0 | 1 (0.3%) | 0.404 |
| Altman Z, reversed (post-hoc, not a model) | 0 | 13 (3.5%) | 0.587 |
| Altman Z'', reversed (post-hoc, not a model) | 0 | 7 (1.9%) | 0.602 |

Altman measures bankruptcy distress, not fraud. As designed it ranks below random, because fraud firms usually look healthy and growing. The reversed direction is a post-hoc flip chosen after seeing the result, so it is reported only to explain the sign, not as a model.

### Random 5-fold split versus honest walk-forward

Random split: rows 1991-2014 split at random into 5 folds, out-of-fold scores, top-k taken within each test year 2003-2014, no serial-fraud fix. Three seeds.

| Model | Honest walk-forward (top 1% / top 5% / AUC) | Random split, three seeds |
|---|---|---|
| Logistic, 14 ratios | 12 / 42 / about 0.72 | 15-18 / 37-42 / 0.72 |
| LightGBM, 28 raw + 14 ratios | 15 / 46 / about 0.71 | 48-65 / 119-140 / 0.81-0.83 |

Inflation gap: a random split makes LightGBM look about 3-4 times better at the top 1% and about 3 times better at the top 5%, with AUC rising from about 0.71 to about 0.82. The simple logistic model barely changes. The flexible model gains from seeing the same firms and neighbouring years in both train and test. This is the central evidence for the project's claim that the evaluation protocol matters.

Caveats: the out-of-fold scores in each test year come from five different fold models, so ranks mix models slightly. Honest walk-forward numbers in this table come from different programs (see the run-to-run noise note in the Phase B section).

## Phase B step 2: rolling window (set up 2026-12-09, `validation/ModelRolling`)

Question: does training only on the most recent 8 years (ending at test year minus 2) beat training on all earlier years, i.e. do old fraud patterns hurt? Fixed in advance: window of 8 years, logistic (14 ratios) and LightGBM (28 raw + 14 ratios), same bootstrap. Rule: keep the rolling window only if its paired interval against the expanding window is entirely above zero at top 5% and not below zero at top 1%; otherwise keep the expanding window.

A Python check of the same logic gave no evidence of drift: logistic rolling minus expanding at top 5% was -2.9 to +0.8 points, LightGBM -1.7 to +4.1, with opposite signs for the two models. C# result below (run 2026-12-10).

## Signal expansion decision (checked 2026-12-09)

Question: can text, 8-K and insider signals be attached to the labelled panel for free?

Findings:
- The panel (`identifiers.csv`) holds only fyear and gvkey. No CIK, ticker or CUSIP.
- The standard gvkey-to-CIK link table is a WRDS (Wharton) product, which needs a WRDS subscription.
- The SEC's free `company_tickers.json` maps current tickers to CIKs. It cannot help here: the panel has no tickers, and the fraud firms are mostly delisted.
- An R teaching package (`farr`) ships a gvkey-CIK link table of 76,346 rows. I did not verify its licence or its coverage of this panel, so it is not used.
- The AAER label file does carry CIK, but only for fraud cases, not for the clean firm-years.

An EDGAR-native panel (keyed by CIK, built from SEC filings) would avoid the problem but is small where it matters: the labelled fraud firm-years with CIK for 2009-2014 are 52, 42, 33, 29, 17 and 4 (177 in total), against 373 in the current test years, and labels stop at 2015.

Decision: no text, 8-K or insider signals in this version. Financial-statement signals are where the evidence is strongest anyway (Dechow et al. 2011 found most predictive power in financial statement variables, with non-financial and market variables adding modestly). Text/8-K/insider work is listed as future work on an EDGAR-native panel, to be considered only if label access beyond 2015 (the USC AAER dataset, access unverified) is confirmed.

Revised scope for the project: honest baseline and inflation evidence (done), bootstrap intervals (done), the decision layer (Phase C), label-bias sensitivity (Phase D), dashboard and write-up (Phase G). India (Phase E) stays conditional on a label count. The extraction agent (Phase F) stays after the decision layer.

## Phase C results (run 2026-12-10, `validation/ModelDecision`)

Rule, fixed in advance: reviewing a flagged firm costs c; catching a fraud avoids a loss L; value of reviewing the top q% = hits x (L/c) - firms reviewed (in units of c). L/c is user-specific, so it is swept (10 to 500), not assumed. Same walk-forward as before, test years 2003-2014, 373 frauds in 68,230 firm-years (base rate 0.55%).

### Precision by score slice (what the next slice of firms is worth)

| Slice | Logistic precision | LightGBM precision |
|---|---|---|
| Top 0.5% | 1.15% | 2.30% |
| 0.5-1% | 2.35% | 2.05% |
| 1-2% | 1.03% | 1.17% |
| 2-3% | 1.32% | 0.29% |
| 3-5% | 1.03% | 1.54% |
| 5-10% | 1.17% | 1.23% |
| 10-20% | 0.94% | 1.06% |
| Bottom 80% | 0.42% | 0.39% |

Cumulative: top 1% = 12 hits at 1.74% precision (logistic), 15 hits at 2.18% (LightGBM). Top 20% captures 39.1% (logistic) and 42.9% (LightGBM) of frauds. The ranking is flat inside the top 20% and drops sharply below it: the model works as a coarse screen (worse 20% versus better 80%), not as a fine ranker.

### Where the model pays (break-even L/c)

- L/c of 50 or less: no cutoff pays for logistic; LightGBM's top 1% is worth +0.89 per 1,000 firm-years, with a bootstrap interval of -5.7 to +9.7, so nothing reliably pays.
- L/c about 100: review the top 10-20%, value +20 (logistic) to +34 (LightGBM) per 1,000 firm-years. Bootstrap intervals include zero (logistic -13.5 to +59.3, 87% of resamples positive; LightGBM -20.4 to +88.5, 90%).
- L/c about 200: review the top 20%, value +228 (logistic) to +269 (LightGBM). Intervals exclude zero. Reviewing every firm gives about +94, so the screen adds roughly +135 to +176.
- L/c about 500: reviewing every firm is optimal; the model adds nothing.
- Useful window for the model, for a two-policy comparison (top 20% versus everyone): between the break-even L/c of the top 20% (about 85-93) and of the bottom 80% (about 240-255). Superseded in part by the Phase G finding below: finer slices show the window for a best-slice policy is about 45-1,240. Reviewing at random pays only above L/c of 183 (one over the base rate).

These break-evens scale with the labelled base rate. The window is the observed one; see Phase D for what changes if many frauds are unlabelled.

### Split-sample check (cutoff chosen on 2003-2008, used on 2009-2014)

The labelled base rate fell from 0.74% (2003-2008) to 0.34% (2009-2014). A cutoff chosen in the first period lost money in the second at L/c of 100 and 200 (logistic -60.9 and -322.5 per 1,000 firm-years, against best-possible +2.0 and +78.2; LightGBM -54.9 and -322.5, against +11.1 and +90.3). The labelled base rate is partly deflated by enforcement lag in recent years, and may partly reflect real change; the data cannot separate the two. Consequence: cutoffs must be re-set every year from the user's own base rate. They are not constants.

### Literature context (abstract-level sources only)

Beneish's M-score cutoffs were tied to relative error costs of 10:1, 20:1 and 40+:1. Beneish and Vorst (2021/2022) compare seven models with a cost-based measure estimated separately for auditors, investors and regulators, and report that even the best models trade false to true positives at rates exceeding 100:1; for regulators several models are economically viable because their false-positive costs are limited by the number of investigations they can start. Our false-to-true ratios are about 42-96 in the top slices and 84-93 over the top 20%, the same order of magnitude. Their full per-user cost estimates were not read.

### What this means for the product

- The dashboard should not show "fraud probability". It should show the break-even table and let the user enter L/c, with "review nobody" as a valid answer.
- A regulator-style user is better modelled as a fixed capacity (top 1%: 12-15 hits, precision 1.7-2.2%, about 3-4 times random), not as a cost threshold.
- Recalibrate cutoffs yearly.

## Phase D plan: label-bias sensitivity

Labels come from SEC enforcement, so an unlabelled firm-year is "not caught", not "clean". Dyck, Morse and Zingales estimate that in normal times only about one-third of corporate frauds are detected (a bound; their definition of fraud is broader than SEC AAERs). If a fraction d of true frauds is ever labelled and detection does not depend on the model score, true precision is observed precision divided by d, and every break-even L/c above shrinks by the factor d. The useful window of about 85-255 becomes about 43-128 at d = 0.5, about 28-85 at d = 0.33 and about 21-64 at d = 0.25. If detection depends on the score (for example, high-scoring firms are scrutinised more), the shift differs in direction and size, so this is a sensitivity analysis and not a correction. The ReturnRisk selective-labeling sweep is the template.

## Phase D results (run 2026-12-10, `validation/ModelLabelBias`)

### Part 1: if only a fraction d of true frauds is ever labelled (analytic)

Window = range of L/c in which the model beats both "review nobody" and "review everyone". A: detection does not depend on the score, so the model sees hidden frauds as well as labelled ones. B: hidden frauds are spread evenly over all firm-years, so the model is blind to them. The real world lies between A and B.

| d | Logistic, A | Logistic, B | LightGBM, A | LightGBM, B |
|---|---|---|---|---|
| 1.00 (as measured) | 94-240 | 94-240 | 85-256 | 85-256 |
| 0.50 | 47-120 | 62-104 | 43-128 | 58-107 |
| 0.33 | 31-80 | 46-66 | 28-85 | 44-67 |
| 0.25 | 23-60 | 37-49 | 21-64 | 36-49 |

True precision of the top 1% would be 3.5-8.7% under A and 2.3-3.8% under B for d between 0.5 and 0.25 (observed 1.7-2.2%). Direction is the robust result: if detection is poor, the window moves down by a factor of about 1.5 to 4, so reviewing is easier to justify than the labelled data alone says. Dyck, Morse and Zingales put normal-times detection at about one-third (a bound, with a broader fraud definition than SEC AAERs), so d is uncertain. This is a sensitivity analysis, not a correction.

### Part 2: positive-label learning curve

Only 50% or 25% of fraud cases kept as training positives (the rest labelled clean in training only), two random draws per level, scored against unchanged test labels. Share of the 373 test frauds caught, with the paired bootstrap interval for the change versus full labels (points):

| Model, keep, draw | Top 1% (change) | Top 5% (change) |
|---|---|---|
| Logistic, full labels | 3.2% | 11.3% |
| keep 50%, draw 1 | 3.2% (-1.6 to +0.7) | 11.0% (-1.3 to +1.5) |
| keep 50%, draw 2 | 1.6% (-3.5 to 0.0) | 11.3% (-2.5 to +1.7) |
| keep 25%, draw 1 | 3.2% (-2.2 to +1.0) | 11.3% (-1.9 to +2.4) |
| keep 25%, draw 2 | 2.4% (-3.2 to +0.5) | 8.3% (-4.6 to -0.7) |
| LightGBM, full labels | 4.0% | 12.3% |
| keep 50%, draw 1 | 2.4% (-3.9 to +0.8) | 12.3% (-3.1 to +2.9) |
| keep 50%, draw 2 | 2.7% (-5.1 to +1.4) | 14.7% (-2.5 to +5.9) |
| keep 25%, draw 1 | 3.5% (-3.1 to +1.6) | 12.9% (-3.5 to +4.6) |
| keep 25%, draw 2 | 3.5% (-4.3 to +2.6) | 13.1% (-3.8 to +5.8) |

Reading:
- Removing half or three quarters of the training frauds does not produce a clear loss. Fifteen of the sixteen paired intervals include zero. The one that does not (logistic, keep 25%, draw 2, top 5%) is about what one significant result in sixteen comparisons would give by chance.
- There is a faint pattern at the very top: all eight top-1% point changes are zero or negative (average about -0.8 points, about 3 frauds out of 373). The data cannot confirm it. Keeping 25% does no worse than keeping 50%, so the curve is not monotone, which says noise dominates.
- Conclusion: no detectable dependence on label count within this range. More labels might help slightly at the very top; the data neither shows nor rules that out. Hidden frauds in the training labels are unlikely to be wrecking the model.

Limits: the learning curve drops whole cases at random, whereas real undetected frauds are probably not random; the hidden frauds are never added back, so this tests missing positives only, not mislabelled negatives' effect on the test labels.

## Phase G finding (2026-12-10, `validation/ModelExport` and `dashboard/EnronDashboard`)

`ModelExport` re-ran the two retained models and reproduced the canonical table exactly (logistic 12 / 42, LightGBM 15 / 46; intervals identical to Phase B). Reading the dashboard's real output turned up a pattern that Phase C's two-policy framing (top 20% versus everyone) hid.

Labelled fraud rate by score band, firms inside each band only, 2003-2014 (base rate 0.55%):

| Band | Firm-years | Logistic | LightGBM | LightGBM break-even L/c |
|---|---|---|---|---|
| Top 1% | 689 | 1.74% (3.2x) | 2.18% (4.0x) | about 46 |
| 1-5% | 2,730 | 1.10% (2.0x) | 1.14% (2.1x) | about 88 |
| 5-10% | 3,409 | 1.17% (2.1x) | 1.23% (2.3x) | about 81 |
| 10-20% | 6,823 | 0.94% (1.7x) | 1.06% (1.9x) | about 95 |
| 20-50% | 20,467 | 0.64% (1.2x) | 0.67% (1.2x) | about 148 |
| 50-80% | 20,472 | 0.43% (0.8x) | 0.31% (0.6x) | about 320 |
| 80-100% | 13,640 | 0.05% (0.1x) | 0.08% (0.1x) | about 1,240 |

The same shape holds in 2003-2008 and 2009-2014 for both models (bottom 20%: 5-7 of 261 frauds early, 2-4 of 112 late).

Corrections to earlier text:
- Phase C said the model is a coarse screen of "worse 20% versus better 80%" with a useful window of about 85-255. That compared only a top-20% policy with the bottom-80% slice. The ranking is a gradient with a very quiet bottom tail: the bottom 20% holds 7-11 of 373 frauds.
- Consequently "above L/c of about 255, review everyone is as good or better" was wrong for a best-slice policy. Skipping only the bottom slice keeps paying until L/c of about 1,240 (LightGBM) to about 1,950 (logistic). Reviewing everyone is best only above that.
- At L/c 200 the best coarse cutoff is the top 50% (+374 per 1,000 firm-years, 95% interval +219 to +548; everyone +93), flat from the top 30% to the top 50%. The top 20% (+269) is not the optimum. Cutoffs are chosen in hindsight on the same years, and the split-sample check in Phase C already showed they drift with the base rate.
- Phase D's windows (85-255 scaled by d) inherit the same two-policy framing; the direction of the label-bias result is unchanged, the numbers are for the top-20% policy only.

Caution, not yet checked: the quiet bottom band may reflect firms the SEC rarely pursues (very small, unusual or thinly reported firms) rather than firms that rarely commit fraud. If so, "skip the bottom 20%" is partly a statement about enforcement, and label bias bites hardest there. Checked in the bottom-band check below.

Dashboard design decisions: verdict and break-even window use a fixed cutoff grid (0.5, 1, 2, 3, 5, 10, 20, 30, 50, 80, 100% of firms) to limit hindsight over-fitting of the cutoff; intervals come from 1,000 firm resamples and are shown for 2003-2014 only; ModelRolling has still not been run, so the rolling-window question is open.

## Phase B step 2 result: rolling window (run 2026-12-10, `validation/ModelRolling`)

| Model | Top 1% caught | 95% interval | Top 5% caught | 95% interval |
|---|---|---|---|---|
| Logistic, expanding window | 12 (3.2%) | 1.4-5.9% | 42 (11.3%) | 7.2-15.5% |
| Logistic, latest 8 years | 13 (3.5%) | 1.5-6.2% | 36 (9.7%) | 6.1-14.5% |
| LightGBM, expanding window | 15 (4.0%) | 1.7-7.3% | 46 (12.3%) | 8.3-17.0% |
| LightGBM, latest 8 years | 11 (2.9%) | 1.2-5.1% | 40 (10.7%) | 6.8-14.6% |

The expanding rows reproduce the canonical table exactly. Paired differences (rolling minus expanding, percentage points; share of resamples where rolling is better): logistic top 1% -1.2 to +1.5 (0.53), top 5% -3.1 to +0.8 (0.11); LightGBM top 1% -3.3 to +1.0 (0.13), top 5% -4.9 to +1.2 (0.11).

Decision by the rule fixed in advance: no interval is entirely above zero, so the rolling window is not adopted. The expanding window stays. Point estimates lean negative at the top 5% for both models, so there is no sign that old fraud patterns hurt; the Python pre-check (no evidence of drift) is confirmed.

## Bottom-band check (run 2026-12-10, `validation/ModelTail`)

Question: is the quiet bottom 20% (fraud rate about one tenth of the base rate) just a size effect? Same walk-forward models as ModelExport; size groups are assets terciles within each test year (409 firm-years with missing or zero assets, no frauds, shown separately). Reading rule fixed in the program header.

1. Size alone predicts labelled fraud: smallest third 49 frauds in 22,611 firm-years (0.22%), middle 114 in 22,608 (0.50%), largest 210 in 22,602 (0.93%). The largest third holds 56% of the frauds.
2. Size mix of the score tiers: the bottom 20% is 77% smallest-third firms for both models. The top 20% is 48% largest-third (logistic) and 68% largest-third (LightGBM).
3. Bottom-band profile (LightGBM, 80-100%): median assets $7M, median sales about $0M, median panel age 6 years. LightGBM's top 1% has median assets about $8.1B; logistic (ratios only) top 1% about $0.1B.
4. Fraud rate by score tier inside size groups (LightGBM; top 20% / middle 60% / bottom 20%): smallest third 0.48% / 0.37% / 0.04%; middle third 1.13% / 0.41% / 0.18%; largest third 1.24% / 0.72% / 0.60%. Logistic: 0.63% / 0.33% / 0.03%; 0.81% / 0.47% / 0.12%; 1.42% / 0.75% / 0.18%.

Reading against the rule fixed in advance:
- The top tier beats the middle tier inside every size group (LightGBM 1.3x, 2.8x, 1.7x; logistic 1.9x, 1.7x, 1.9x), so the lift is not only size. Several cells hold few frauds (3 to 115).
- The bottom tier is quieter than the middle tier inside every group for logistic, and for LightGBM in the smallest and middle thirds. In the largest third LightGBM's bottom tier is not quiet (0.60% against 0.72%, on 3 frauds in 497 firm-years). So the quiet bottom is mostly a statement about tiny, near-zero-sales firms, where revenue-based misstatement is hard and the SEC may rarely look. It does not show that large firms with low scores are safe.
- Consequence for claims: describe the bottom band as "tiny firms with almost no sales", not as a general low-risk list. Label bias bites hardest there.

The size-only comparison is reported in the next section.

## Size-only baseline results (run 2026-12-10, `validation/ModelSize`)

Rule fixed in advance (program header): a model adds value beyond size at a cutoff only if its paired 95% interval against the size rule lies entirely above zero. Size rules rank firms by total assets or by sales, largest first, inside each test year, with no fitting. The program confirmed that its 1,000 firm resamples line up with the ones stored by ModelExport (same weighted fraud counts in every resample), so the differences are paired.

Share of the 373 labelled frauds caught in the top q% of firms each year:

| Rule | Top 1% | Top 5% | Top 10% | Top 20% | Top 30% | Top 50% |
|---|---|---|---|---|---|---|
| Largest assets first | 1.6% | 8.0% | 15.3% | 33.2% | 53.1% | 72.4% |
| Largest sales first | 2.7% | 9.1% | 16.9% | 32.4% | 49.3% | 75.1% |
| Logistic, 14 ratios | 3.2% | 11.3% | 22.0% | 39.1% | 57.1% | 74.5% |
| LightGBM, 28 raw + 14 ratios | 4.0% | 12.3% | 23.6% | 42.9% | 59.5% | 79.9% |
| Random picking | 1% | 5% | 10% | 20% | 30% | 50% |

Paired differences (model minus size rule, percentage points, 95% interval; share of resamples where the model is better):
- Logistic minus assets: top 1% -1.6 to 5.0 (0.83); top 5% -3.9 to 9.6 (0.81); top 10% -1.9 to 15.2 (0.93); top 20% -5.9 to 16.8 (0.83); top 30% -6.4 to 14.8 (0.77); top 50% -7.3 to 11.6 (0.67).
- Logistic minus sales: top 1% -2.9 to 4.2 (0.63); top 5% -4.6 to 8.7 (0.73); top 10% -3.2 to 13.9 (0.87); top 20% -4.0 to 16.1 (0.89); top 30% -2.1 to 18.2 (0.93); top 50% -9.1 to 9.1 (0.46).
- LightGBM minus assets: top 1% -0.7 to 5.4 (0.92); top 5% -0.3 to 8.2 (0.96); **top 10% 0.9 to 15.2 (0.98)**; top 20% -0.7 to 19.5 (0.97); top 30% -3.4 to 15.4 (0.89); top 50% -0.5 to 15.1 (0.97).
- LightGBM minus sales: top 1% -2.2 to 4.8 (0.73); top 5% -1.0 to 7.6 (0.92); top 10% -0.6 to 13.7 (0.96); **top 20% 0.3 to 19.7 (0.98)**; top 30% -0.9 to 20.1 (0.97); top 50% -2.5 to 12.9 (0.90).

Reading against the rule:
- In point estimates both models sit above both size rules at every cutoff up to the top 30% (about 0.5 to 2.4 points at the top 1%, 2 to 4 at the top 5%, 6 to 10 at the top 20%); at the top 50% logistic is level with the sales rule (74.5% against 75.1%).
- Only 2 of 24 paired intervals are entirely above zero (LightGBM against assets at the top 10%, against sales at the top 20%). Neighbouring cutoffs include zero, and with 24 overlapping comparisons two isolated cells are not a demonstrated gain. Verdict: **no demonstrated gain beyond size.** LightGBM leans more consistently above the size rules (share of resamples 0.73-0.98, mostly 0.89 or higher) than logistic (0.46-0.93).
- Size alone is a strong baseline: it recovers roughly 40-70% of the models' lift over random at the top 5% and top 20% (top 20%: size +12 to +13 points over random, models +19 to +23). At the top 1% ranking by assets is no better than random (1.6% against 1%): the very largest firms are not where the labelled frauds are, which is where the models do relatively best.
- This does not say the models learn nothing beyond size: the within-size-group results in the bottom-band check show the top tier above the middle tier in every size group. It says the evidence is too thin to separate the models from a one-column rule on this panel.

Limits: only test-sample uncertainty is resampled (not retraining variance); the size rules are the two most obvious ones, other simple rules (for example accruals-only) were not tested; 24 comparisons were run, uncorrected.

Claim the project can make: the models rank above random, and above size-only rules in point estimates, but a gain beyond size is not demonstrated. The earlier statement that the learned models beat random at the top 5% stands; any statement that they beat simple baselines does not.
