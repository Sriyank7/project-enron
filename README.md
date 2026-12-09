# Project Enron: Corporate Collapse Early Warning System

**C# / .NET, ML.NET, LightGBM, MongoDB**

This project asks one question: **how well can public financial statements rank companies by accounting-fraud risk, when the test is honest?**

It has two parts:

1. **Validation (the main work).** A walk-forward, out-of-time test on the public Bao et al. (JAR 2020) panel: 146,045 firm-years, 1990-2014, 964 fraud firm-years labelled from SEC enforcement releases (AAERs). Everything is in C# under `validation/`.
2. **Enron case-study demo (illustrative).** A MongoDB + ASP.NET Core API and dashboard built around one company. It is a demonstration of the engine on seeded data. **It is not evidence that the method works**; one famous case cannot show that. See "Part 2" below.

Full plan, every result and every caveat: [`docs/RESEARCH.md`](docs/RESEARCH.md). Plain-English explanation and glossary: [`docs/PROJECT_EXPLAINED.md`](docs/PROJECT_EXPLAINED.md).

---

## Headline result

Test years 2003-2014: **373 fraud firm-years among 68,230 firm-years** (base rate 0.55%, about 1 in 180). Each model is trained only on years up to the test year minus 2, so it never sees the future. Training labels of cases that are also frauds in the test year are blanked (serial-fraud fix). Each year, firms are ranked by score and the top 1% and top 5% are checked for known frauds.

| Method | Frauds in top 1% | 95% interval | Frauds in top 5% | 95% interval |
|---|---|---|---|---|
| Random picking | 1% | n/a | 5% | n/a |
| Altman Z (as designed) | 0 | n/a | 1 (0.3%) | n/a |
| Beneish M-score (approximate) | 5 (1.3%) | n/a | 26 (7.0%) | n/a |
| Size only: largest total assets first | 6 (1.6%) | see below | 30 (8.0%) | see below |
| Size only: largest sales first | 10 (2.7%) | see below | 34 (9.1%) | see below |
| Logistic regression, 14 ratios | 12 (3.2%) | 1.4-5.9% | 42 (11.3%) | 7.2-15.5% |
| LightGBM, 28 raw items + 14 ratios | 15 (4.0%) | 1.7-7.3% | 46 (12.3%) | 8.3-17.0% |
| LightGBM + 58 trajectory features | 16 (4.3%) | 1.8-7.1% | 51 (13.7%) | 9.4-18.5% |
| Rank-average of logistic and LightGBM | 8 (2.1%) | 0.8-3.7% | 47 (12.6%) | 8.3-17.2% |

Intervals come from a firm-level bootstrap (whole firms resampled by gvkey, 1,000 resamples). The Altman, M-score and size-only rows come from separate programs; the size rows are compared with the models by paired intervals (see the third bullet below) and the Altman and M-score rows have no intervals; the M-score is an approximation (see limits).

**What this shows**

- The learned models beat random at the top 5% (interval lower bounds 7.2-9.4% against 5%). At the top 1% the lower bounds (1.4-1.8%) only just clear 1%, so evidence of skill at the very top is thin.
- No learned model is demonstrably better than another. Every paired interval includes zero. Trajectory features and the ensemble show **no demonstrated gain**; the ensemble probably hurts the very top. Training on only the latest 8 years instead of all earlier years did not help either (paired intervals include zero, point estimates lower).
- **Size alone gets about half of the way.** Ranking firms by total assets or by sales, largest first, catches 33% and 32% of frauds in the top 20% of firms (random 20%; models 39-43%) and 8-9% in the top 5% (models 11-12%). In point estimates both models are above both size rules up to the top 30%, but in 22 of 24 paired comparisons the 95% interval includes zero, so **no gain beyond size is demonstrated.** The two exceptions are isolated cells (LightGBM against assets at the top 10%, against sales at the top 20%). Ranking by assets is no better than random at the very top 1%.
- The classic scores do not work for this task. Altman Z ranks below random (bankruptcy distress is not fraud). The approximate M-score is not distinguishable from random.
- **The evaluation protocol matters more than the model.** With a random split instead of walk-forward, LightGBM looks 3-4 times better at the top 1% and about 3 times better at the top 5% (AUC 0.71 to about 0.82), because the same firms appear on both sides. The simple logistic model barely changes.
- Plain reading: the model is a graded screen, not a switch. The labelled fraud rate is about 2.2% in the top 1% (4 times the base rate), about 1.1% across the next 19% (2 times), near average in the middle, and about 0.05-0.08% in the bottom 20% (one tenth of the base rate). The bottom band is mostly very small firms with almost no sales (median assets about $7M), and labelled fraud rises with firm size (0.22% in the smallest third of firms, 0.93% in the largest), so part of the score is a size effect. Ranking by size alone reproduces roughly half (about 40-70%) of the models' lift over random at the top 5% and top 20%.

## Is acting on it worth it?

A review costs c; a missed fraud costs L. The value of reviewing the top q% is `hits x (L/c) - firms reviewed`, in units of c. Because only about 1 in 100 flagged firms is a labelled fraud:

- Below L/c of about 45-90, reviewing nobody beats the model (the top 1% breaks even at about 46, the top 20% at about 90).
- From about 45 up to about 1,240, a top slice beats both "review nobody" and "review everyone", and the best slice widens as L/c rises. At L/c 200 the value is flat from the top 30% to the top 50% (about +350 to +374 per 1,000 firm-years against +93 for everyone).
- Reviewing everyone is best only above about 1,240 (LightGBM; about 1,950 for logistic), because the bottom 20% of firms holds only 11 of 373 labelled frauds. These cutoffs are picked in hindsight on the same years.
- Correction: an earlier version of this README said reviewing everyone is as good or better above L/c 255. That compared only against a top-20% policy; skipping just the bottom slice keeps winning well beyond that.
- Cutoffs are not constants. The labelled base rate fell from 0.74% (2003-2008) to 0.34% (2009-2014), and a cutoff fixed on the earlier period lost money in the later one. Cutoffs must be re-set every year.

## Label bias

An unlabelled firm is "not caught", not "clean". If only a fraction d of true frauds is ever labelled, the useful window moves down by about 1.5 to 4 times for d between 0.5 and 0.25 (for the top-20% policy, from 85-255 to roughly 21-128, depending on whether detection depends on the score). This is a sensitivity analysis, not a correction. Removing half or three quarters of the training frauds did not produce a clear loss (fifteen of sixteen paired intervals include zero).

## Limits (read before quoting any number)

- Labels are SEC enforcement actions: they cover caught fraud only, in US-listed companies, 1990-2014.
- The 373 test frauds come from fewer cases (one case spans several years), and labels for 2012-2014 are sparse because enforcement lags.
- Hit counts are small. A difference of a few hits is noise: the same intended settings gave 13/50 in one program and 15/46 in another. Only the single-program table above is quoted.
- Intervals cover test-sample uncertainty only, not retraining variance.
- The M-score here is approximate (SGAI missing, gross PP&E, balance-sheet accruals; about 24% of firm-years unscorable).
- Firm size is a confound: labelled fraud is about four times as common among the largest third of firms as among the smallest, and the model's top tier is rich in large firms. The model still beats the middle tier inside every size group, but on thin cells, and its advantage over a size-only rule is not statistically demonstrated.
- Not a fraud probability and not an accusation. Precision in the top 1% is about 1.7-2.2%: most flagged firms are not labelled frauds.
- No text, insider-trading or 8-K signals: the panel has no free link to SEC filings. Only financial-statement signals are used.

## Reproduce

Needs the .NET SDK and the panel CSV from [JarFraud/FraudDetection](https://github.com/JarFraud/FraudDetection) (`data_FraudDetection_JAR2020.csv`). Each program has the CSV path as a constant at the top of `Program.cs`; edit it, then run `dotnet run` in the folder.

| Folder | What it does |
|---|---|
| `validation/Validation` | Approximate Beneish M-score baseline |
| `validation/ModelBaseline` | Logistic regression, Bao protocol |
| `validation/ModelLgbm` | LightGBM, with and without the serial-fraud fix |
| `validation/ModelPhaseB` | Trajectory features, ensemble, bootstrap (the headline table) |
| `validation/ModelExtras` | Altman Z, random-split inflation |
| `validation/ModelDecision` | Break-even L/c, split-sample check |
| `validation/ModelLabelBias` | Hidden-fraud sensitivity, label learning curve |
| `validation/ModelRolling` | Expanding versus 8-year rolling training window |
| `validation/ModelTail` | Is the quiet bottom 20% a size effect? Fraud rate by size and score tier |
| `validation/ModelSize` | Size-only baseline (rank by assets or sales) with paired intervals against the models |
| `validation/ModelExport` | Re-runs the two retained models and writes `results.json` for the dashboard; checks it reproduces the headline table |

## Dashboard on the validated results

`dashboard/EnronDashboard` is a small ASP.NET Core app with three screens: validated results with intervals, a decision calculator (enter L/c; "review nobody" is a valid answer; optional label-bias assumption), and a backtest by year listing the flagged firms. Every number is read from `results.json`, which `validation/ModelExport` writes; there is no demo or fallback data, and the page warns if the export does not reproduce the headline table.

```
cd validation/ModelExport      && dotnet run     # writes dashboard/EnronDashboard/data/results.json
cd dashboard/EnronDashboard    && dotnet run     # open http://localhost:5100
```

## Not done yet

- Dashboard (below): code written, not yet run on real output.
- India extension (needs enough labelled cases) and an automated statement-extraction agent are future work, not started.

---

# Part 2: Enron case-study demo (illustrative)

The rest of this file documents the MongoDB + .NET demo. Its data is seeded for one company, its composite-score weights were set by hand, and it has **not** been tested on the panel above. Treat the "alert timeline" as an illustration of how the engine would present a case, not as proof it would have given early warning in general.

---

## Tech Stack

| Layer       | Technology                          |
|-------------|-------------------------------------|
| Database    | MongoDB (5 collections)             |
| Backend     | C# .NET 8 Web API                   |
| Scoring     | Altman Z-Score + Beneish M-Score    |
| API Docs    | Swagger UI (auto-generated)         |
| Queries     | 22 MongoDB Aggregation Pipelines    |

---

## Project Structure

```
ProjectEnron/
│
├── database/                        ← PHASE 2: MongoDB seed data
│   ├── data/
│   │   ├── companies.json           ← Enron + 8 subsidiaries incl. LJM Cayman
│   │   ├── financials.json          ← 7 quarterly snapshots 1996-2001
│   │   ├── executives.json          ← 5 executives + all insider trades
│   │   ├── regulatory_events.json   ← 7 events from auditor concern → DOJ
│   │   └── risk_scores.json         ← 6 computed composite scores
│   ├── seed.sh                      ← Mac/Linux import script
│   ├── seed_windows.bat             ← Windows import script
│   └── setup_indexes.js             ← Creates all MongoDB indexes
│
├── backend/                         ← PHASES 3 + 4 + 5: C# .NET API
│   ├── EnronEarlyWarning.sln        ← Open this in Visual Studio
│   └── src/
│       ├── EnronEarlyWarning.API/
│       │   ├── Controllers/
│       │   │   ├── Controllers.cs   ← 10 REST endpoints
│       │   │   └── QueryController.cs ← 10 query endpoints
│       │   ├── Program.cs           ← DI setup + Swagger + MongoDB wiring
│       │   └── appsettings.json     ← MongoDB connection string (edit this)
│       │
│       ├── EnronEarlyWarning.Core/
│       │   └── Engines/
│       │       ├── ScoringEngine.cs ← Altman Z, Beneish M, Composite
│       │       └── QueryService.cs  ← All 22 queries as C# methods
│       │
│       └── EnronEarlyWarning.Data/
│           ├── MongoDbContext.cs    ← MongoDB context + interfaces
│           ├── Models/
│           │   └── DataModels.cs   ← All C# document models
│           └── Repositories/
│               └── Repositories.cs ← 5 repository implementations
│
└── queries/
    └── queries.js                   ← All 22 queries (run in mongosh)
```

---

## STEP 1 — Prerequisites (Install These First)

| Tool | Download Link | Purpose |
|------|--------------|---------|
| MongoDB Community | mongodb.com/try/download/community | The database |
| MongoDB Compass | mongodb.com/try/download/compass | GUI to see your data |
| MongoDB Database Tools | mongodb.com/try/download/database-tools | The mongoimport command |
| .NET 8 SDK | dotnet.microsoft.com/download/dotnet/8.0 | Run the C# backend |
| Visual Studio 2022 (Community) | visualstudio.microsoft.com/downloads | Open the .sln file |

---

## STEP 2 — Seed the Database

### Windows
```
Double-click: database/seed_windows.bat
```

### Mac / Linux
```bash
cd database
chmod +x seed.sh
./seed.sh
```

### Verify it worked
```bash
mongosh mongodb://localhost:27017/enron_early_warning --eval "db.getCollectionNames()"
```
You should see: `[ 'companies', 'executives', 'financials', 'regulatory_events', 'risk_scores' ]`

---

## STEP 3 — Create Indexes

```bash
mongosh "mongodb://localhost:27017/enron_early_warning" database/setup_indexes.js
```

---

## STEP 4 — Open the Backend

1. Open **Visual Studio 2022**
2. Click **Open a project or solution**
3. Select `backend/EnronEarlyWarning.sln`
4. Wait for NuGet packages to restore (watch the bottom status bar)

---

## STEP 5 — Configure MongoDB Connection

Open `backend/src/EnronEarlyWarning.API/appsettings.json`:

```json
{
  "MongoDB": {
    "ConnectionString": "mongodb://localhost:27017",
    "DatabaseName": "enron_early_warning"
  }
}
```

For **MongoDB Atlas** (cloud), replace ConnectionString with your Atlas URI:
```
mongodb+srv://username:password@yourcluster.mongodb.net
```

---

## STEP 6 — Run the API

Press **F5** in Visual Studio (or click the green Run button).

The browser opens at **http://localhost:5000** showing **Swagger UI**.

---

## STEP 7 — Test These Endpoints

| Endpoint | What You'll See |
|----------|----------------|
| `GET /api/casestudy/enron` | Complete case study — best for demo |
| `GET /api/financials/ENE/timeseries` | Z-Score + M-Score across all years |
| `GET /api/executives/ENE/trades` | Every insider trade with dates + values |
| `GET /api/risk/ENE/history` | Risk score evolution LOW → CRITICAL |
| `GET /api/risk/watchlist` | All HIGH + CRITICAL risk companies |
| `POST /api/risk/ENE/recompute?year=1999&quarter=4` | Live scoring recomputation |
| `GET /api/queries/q01/revenue-cf-divergence` | Cash flow vs revenue fraud signal |
| `GET /api/queries/q18/multi-signal-convergence` | All signals firing simultaneously |
| `GET /api/queries/all` | All 22 queries in one call |

---

## STEP 8 — Run the 22 MongoDB Queries Directly

```bash
mongosh "mongodb://localhost:27017/enron_early_warning" queries/queries.js
```

Or paste individual queries into **MongoDB Compass → MongoDB Shell**.

---

## Scoring Engine Summary

### Altman Z-Score (Bankruptcy Predictor)
```
Z = 1.2(WorkingCapital/Assets)  +  1.4(RetainedEarnings/Assets)
  + 3.3(EBIT/Assets)            +  0.6(MarketCap/Liabilities)
  + 1.0(Revenue/Assets)

Z < 1.81  → DISTRESS ZONE — bankruptcy highly likely
1.81-2.99 → GREY ZONE — monitor closely
Z > 2.99  → SAFE ZONE
```

### Beneish M-Score (Earnings Manipulation Detector)
```
M > -1.78 → Earnings manipulation LIKELY (Enron crossed this in 1999)
```

### Composite Risk Score
```
Financial Health  × 40%  (Z-Score + M-Score + Piotroski F-Score)
Executive Behavior × 35%  (insider selling + departures + compensation)
Regulatory Pressure × 25%  (investigation count + severity)

0-40   → LOW
41-65  → MEDIUM
66-80  → HIGH
81-100 → CRITICAL
```

---

## Enron Alert Timeline (illustrative, seeded data)

| Period | Score | Level | Key Signal |
|--------|-------|-------|-----------|
| FY1996 | 12 | LOW | Baseline — healthy |
| FY1997 | 41 | MEDIUM | Z-Score grey zone, CF divergence begins |
| FY1998 | 51 | MEDIUM | M-Score approaching manipulation threshold |
| **FY1999** | **68** | **HIGH** | Z-Score distress zone, M-Score confirmed manipulation |
| **FY2000** | **86** | **CRITICAL** | All signals extreme — $400M insider selling |
| Q3 2001 | 99 | CRITICAL | Terminal — bankruptcy filed Dec 2, 2001 |

**First HIGH alert: FY1999 — 2 years before collapse**
**CRITICAL alert: FY2000 — stock still at $83, 18 months to act**

---

## Dashboard and Recovery Extension

### Dashboard (served by the API)
`backend/src/EnronEarlyWarning.API/wwwroot/` holds the front end. `Program.cs` calls
`UseStaticFiles()`, so once the API is running:

- Dashboard: `http://localhost:5000/dashboard.html` (5 tabs: Overview, Financial Health,
  Executive Behavior, Regulatory, Query Results). It calls `http://localhost:5000/api` and
  falls back to built-in demo data if the API is not reachable.
- Collapse vs recovery comparison: `http://localhost:5000/comparison.html` (standalone page).

### Recovery companies (work in progress)
`database/data/recovery_financials.json` and `database/data/recovery_risk_scores.json` hold the
financial snapshots and risk-score timelines for four turnaround companies (Apple 1997,
Marvel 1996, Ford 2008, Netflix 2011), so the system can be shown working in both directions.

Not finished yet:
- The matching `companies` documents for the four recovery companies do not exist yet, so these
  two files are **not** imported by `seed.sh` / `seed_windows.bat`.
- There is no `GET /api/companies/status/recovered` endpoint yet.
- The comparison view is a separate page, not a tab inside `dashboard.html`.

---

## Common Issues

| Problem | Fix |
|---------|-----|
| `mongoimport not found` | Install MongoDB Database Tools (separate download) |
| `Connection refused port 27017` | Start MongoDB service — check Windows Services or run `mongod` |
| NuGet restore fails | Right-click solution → Restore NuGet Packages |
| Swagger shows 500 error | MongoDB not running or wrong connection string |
| `dotnet not found` | Restart terminal after .NET SDK install |

---

## Project References

- Altman, E.I. (1968). Financial Ratios, Discriminant Analysis and the Prediction of Corporate Bankruptcy. *Journal of Finance*, 23(4), 589–609.
- Beneish, M.D. (1999). The Detection of Earnings Manipulation. *Financial Analysts Journal*, 55(5), 24–36.
- McLean, B. & Elkind, P. (2003). *The Smartest Guys in the Room: The Amazing Rise and Scandalous Fall of Enron*. Portfolio/Penguin.
- US Senate Permanent Subcommittee on Investigations (2002). *The Role of the Board of Directors in Enron's Collapse*.
