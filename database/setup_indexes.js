// ============================================================
// Project Enron — MongoDB Index & Validation Setup
// Run this in mongosh after seeding
// ============================================================
// Usage: mongosh "your-connection-string/enron_early_warning" setup_indexes.js
// ============================================================

const db_name = "enron_early_warning";
use(db_name);

print("\n=== Creating Indexes ===\n");

// companies — index on status and ticker
db.companies.createIndex({ "ticker": 1 }, { unique: true });
db.companies.createIndex({ "status": 1 });
db.companies.createIndex({ "subsidiaries.type": 1 });
print("✅ companies indexes created");

// financials — compound index for time-series queries
db.financials.createIndex({ "company_id": 1, "period.year": -1, "period.quarter": -1 });
db.financials.createIndex({ "computed_scores.altman_z_score": 1 });
db.financials.createIndex({ "computed_scores.beneish_m_score": 1 });
db.financials.createIndex({ "computed_scores.beneish_manipulating": 1 });
db.financials.createIndex({ "red_flags.severity": 1 });
db.financials.createIndex({ "period.year": 1 });
print("✅ financials indexes created");

// executives — index on company and trading
db.executives.createIndex({ "company_id": 1 });
db.executives.createIndex({ "insider_trades.date": -1 });
db.executives.createIndex({ "insider_trades.type": 1 });
db.executives.createIndex({ "total_insider_sales_usd": -1 });
db.executives.createIndex({ "tenure.departure_reason": 1 });
print("✅ executives indexes created");

// regulatory_events — index on severity and type
db.regulatory_events.createIndex({ "company_id": 1, "date": -1 });
db.regulatory_events.createIndex({ "severity": -1 });
db.regulatory_events.createIndex({ "event_type": 1 });
db.regulatory_events.createIndex({ "outcome": 1 });
db.regulatory_events.createIndex({ "resulted_in_restatement": 1 });
print("✅ regulatory_events indexes created");

// risk_scores — compound index for dashboard queries
db.risk_scores.createIndex({ "company_id": 1, "period.year": -1, "period.quarter": -1 });
db.risk_scores.createIndex({ "composite_score": -1 });
db.risk_scores.createIndex({ "risk_level": 1 });
db.risk_scores.createIndex({ "period.year": 1, "risk_level": 1 });
print("✅ risk_scores indexes created");

print("\n=== Verifying Collections ===\n");

const collections = ["companies", "financials", "executives", "regulatory_events", "risk_scores"];
collections.forEach(col => {
  const count = db[col].countDocuments();
  print(`  ${col}: ${count} document(s)`);
});

print("\n=== Sample Verification Queries ===\n");

// Verify Z-Score trajectory
print("Z-Score Timeline:");
db.financials.find(
  { "company_name": "Enron Corporation" },
  { "period.year": 1, "period.quarter": 1, "computed_scores.altman_z_score": 1, "computed_scores.altman_zone": 1, "_id": 0 }
).sort({ "period.year": 1 }).forEach(doc => {
  print(`  ${doc.period.year} Q${doc.period.quarter}: Z=${doc.computed_scores.altman_z_score} [${doc.computed_scores.altman_zone}]`);
});

print("\nRisk Score Timeline:");
db.risk_scores.find(
  { "company_name": "Enron Corporation" },
  { "period.label": 1, "composite_score": 1, "risk_level": 1, "_id": 0 }
).sort({ "period.year": 1 }).forEach(doc => {
  print(`  ${doc.period.label}: Score=${doc.composite_score} [${doc.risk_level}]`);
});

print("\n=== Setup Complete ✅ ===\n");
print("Database is ready. Proceed to Phase 3 — C# .NET Backend.\n");
