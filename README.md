# PROJECT ENRON
## Corporate Collapse Early Warning System
### MongoDB + C# .NET | Business Analytics Project

---

## What This Project Does

A MongoDB-powered intelligence platform that detects financial fraud and corporate
governance failure years before collapse — validated against Enron Corporation (2001).

The system would have flagged Enron as HIGH RISK in 1997 and CRITICAL in 2000,
giving investors 4+ years of warning before the $74 billion collapse in December 2001.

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

## Enron Alert Timeline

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
