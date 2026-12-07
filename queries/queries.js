// ============================================================
// PROJECT ENRON — MongoDB Query Library
// 20+ Aggregation Queries for Business Intelligence
//
// HOW TO USE:
//   mongosh "mongodb://localhost:27017/enron_early_warning" queries.js
//   OR paste individual queries into MongoDB Compass
//
// Each query is labeled with:
//   QUERY #  — name
//   BUSINESS QUESTION — what it answers
//   ENRON FINDING     — what the data reveals
// ============================================================

const db_name = "enron_early_warning";
use(db_name);

// ─── SEPARATOR HELPER ─────────────────────────────────────────────────────
function header(num, title, question) {
  print("\n" + "═".repeat(60));
  print(`  QUERY ${num} — ${title}`);
  print(`  ${question}`);
  print("═".repeat(60));
}

// ════════════════════════════════════════════════════════════════
// SECTION 1: FINANCIAL HEALTH QUERIES
// ════════════════════════════════════════════════════════════════

// ─────────────────────────────────────────────────────────────────
// QUERY 01 — Revenue vs Cash Flow Divergence
// BUSINESS QUESTION: When did reported revenue decouple from real cash?
// ENRON FINDING: Divergence began 1997; by 2000 revenue was $100B but
//               operating CF was only 4.7% of revenue. By 1999 CF went negative.
// ─────────────────────────────────────────────────────────────────
header("01", "Revenue vs Cash Flow Divergence", "When did reported revenue decouple from real cash generation?");

db.financials.aggregate([
  { $match: { company_name: "Enron Corporation" } },
  { $sort:  { "period.year": 1, "period.quarter": 1 } },
  { $project: {
    _id: 0,
    period:       "$period.label",
    revenue_B:    { $round: [{ $divide: ["$income_statement.revenue_usd", 1000000000] }, 2] },
    operating_cf_B: { $round: [{ $divide: ["$cash_flow.operating_cf_usd", 1000000000] }, 2] },
    cf_as_pct_revenue: {
      $round: [{
        $multiply: [
          { $divide: ["$cash_flow.operating_cf_usd", "$income_statement.revenue_usd"] },
          100
        ]
      }, 1]
    },
    free_cash_flow_B: { $round: [{ $divide: ["$cash_flow.free_cash_flow_usd", 1000000000] }, 2] },
    verdict: {
      $cond: {
        if: { $lt: ["$cash_flow.operating_cf_usd", 0] },
        then: "🔴 NEGATIVE CF — FRAUD SIGNAL",
        else: {
          $cond: {
            if: { $lt: [{ $divide: ["$cash_flow.operating_cf_usd", "$income_statement.revenue_usd"] }, 0.03] },
            then: "🟡 DANGEROUSLY LOW",
            else: "🟢 NORMAL"
          }
        }
      }
    }
  }}
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 02 — Off-Balance-Sheet Debt Exposure Over Time
// BUSINESS QUESTION: How much hidden debt was Enron accumulating?
// ENRON FINDING: $0 hidden in 1997 → $11.8B by 2000. If consolidated,
//               Enron's equity would have been negative from 1999 onwards.
// ─────────────────────────────────────────────────────────────────
header("02", "Off-Balance-Sheet Debt Exposure", "How much hidden debt was accumulating in SPE shell entities?");

db.financials.aggregate([
  { $match: { company_name: "Enron Corporation" } },
  { $sort:  { "period.year": 1 } },
  { $project: {
    _id: 0,
    period:           "$period.label",
    reported_debt_B:  { $round: [{ $divide: ["$balance_sheet.long_term_debt_usd", 1000000000] }, 2] },
    hidden_spe_debt_B: { $round: [{ $divide: ["$balance_sheet.off_balance_sheet_debt_usd", 1000000000] }, 2] },
    total_real_debt_B: {
      $round: [{
        $divide: [{
          $add: ["$balance_sheet.long_term_debt_usd", "$balance_sheet.off_balance_sheet_debt_usd"]
        }, 1000000000]
      }, 2]
    },
    hidden_as_pct_assets: {
      $round: [{
        $multiply: [{
          $divide: ["$balance_sheet.off_balance_sheet_debt_usd", "$balance_sheet.total_assets_usd"]
        }, 100]
      }, 1]
    },
    equity_if_consolidated_B: {
      $round: [{
        $divide: [{
          $subtract: [
            "$balance_sheet.equity_usd",
            "$balance_sheet.off_balance_sheet_debt_usd"
          ]
        }, 1000000000]
      }, 2]
    }
  }}
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 03 — Altman Z-Score Trajectory
// BUSINESS QUESTION: When did Enron cross into the bankruptcy danger zone?
// ENRON FINDING: Safe in 1996 (3.21) → Grey zone 1997 → Distress 1999 →
//               Terminal 0.34 by Q3 2001. 4 years of warning.
// ─────────────────────────────────────────────────────────────────
header("03", "Altman Z-Score Trajectory", "When did Enron cross into the bankruptcy danger zone?");

db.financials.aggregate([
  { $match: { company_name: "Enron Corporation" } },
  { $sort:  { "period.year": 1, "period.quarter": 1 } },
  { $project: {
    _id: 0,
    period:    "$period.label",
    z_score:   "$computed_scores.altman_z_score",
    zone:      "$computed_scores.altman_zone",
    risk_flag: {
      $switch: {
        branches: [
          { case: { $lt: ["$computed_scores.altman_z_score", 1.0] }, then: "🔴 TERMINAL" },
          { case: { $lt: ["$computed_scores.altman_z_score", 1.81] }, then: "🔴 DISTRESS ZONE" },
          { case: { $lt: ["$computed_scores.altman_z_score", 2.99] }, then: "🟡 GREY ZONE" }
        ],
        default: "🟢 SAFE ZONE"
      }
    }
  }}
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 04 — Beneish M-Score Manipulation Detection
// BUSINESS QUESTION: When did earnings manipulation become statistically likely?
// ENRON FINDING: M-Score crossed -1.78 threshold in 1999. By 2001 it was
//               -0.72 — extreme manipulation signal.
// ─────────────────────────────────────────────────────────────────
header("04", "Beneish M-Score Manipulation Detection", "When did earnings manipulation become statistically likely?");

db.financials.aggregate([
  { $match: { company_name: "Enron Corporation" } },
  { $sort:  { "period.year": 1 } },
  { $project: {
    _id: 0,
    period:      "$period.label",
    m_score:     "$computed_scores.beneish_m_score",
    threshold:   -1.78,
    manipulating: "$computed_scores.beneish_manipulating",
    verdict: {
      $cond: {
        if:   "$computed_scores.beneish_manipulating",
        then: "⚠️  MANIPULATION LIKELY — Report to regulators",
        else: "✅ Below manipulation threshold"
      }
    },
    restated: "$restated"
  }}
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 05 — Debt Growth vs Revenue Growth Comparison
// BUSINESS QUESTION: Was Enron taking on debt faster than it was growing?
// ENRON FINDING: Debt grew 205% while revenue grew 660% — but revenue was
//               fictitious (mark-to-market). Real debt load was catastrophic.
// ─────────────────────────────────────────────────────────────────
header("05", "Debt vs Revenue Growth Rate", "Was Enron taking on debt faster than it was legitimately growing?");

db.financials.aggregate([
  { $match: { company_name: "Enron Corporation" } },
  { $sort:  { "period.year": 1 } },
  { $group: {
    _id: null,
    periods: {
      $push: {
        year:     "$period.year",
        revenue:  "$income_statement.revenue_usd",
        ltDebt:   "$balance_sheet.long_term_debt_usd",
        totalDebt: {
          $add: ["$balance_sheet.long_term_debt_usd", "$balance_sheet.off_balance_sheet_debt_usd"]
        }
      }
    }
  }},
  { $project: {
    _id: 0,
    baseline_1996: { $arrayElemAt: ["$periods", 0] },
    peak_2000:     { $arrayElemAt: ["$periods", 4] },
    revenue_growth_pct: {
      $round: [{
        $multiply: [{
          $divide: [
            { $subtract: [
              { $arrayElemAt: ["$periods.revenue", 4] },
              { $arrayElemAt: ["$periods.revenue", 0] }
            ]},
            { $arrayElemAt: ["$periods.revenue", 0] }
          ]
        }, 100]
      }, 1]
    },
    total_debt_growth_pct: {
      $round: [{
        $multiply: [{
          $divide: [
            { $subtract: [
              { $arrayElemAt: ["$periods.totalDebt", 4] },
              { $arrayElemAt: ["$periods.totalDebt", 0] }
            ]},
            { $arrayElemAt: ["$periods.totalDebt", 0] }
          ]
        }, 100]
      }, 1]
    }
  }}
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 06 — Red Flag Count and Severity Escalation
// BUSINESS QUESTION: How did the volume and severity of financial red flags change?
// ENRON FINDING: 0 flags in 1996 → 2 flags in 1997 → 5 CRITICAL flags in 2001.
// ─────────────────────────────────────────────────────────────────
header("06", "Red Flag Escalation Timeline", "How did financial red flags accumulate over time?");

db.financials.aggregate([
  { $match: { company_name: "Enron Corporation" } },
  { $sort:  { "period.year": 1 } },
  { $project: {
    _id: 0,
    period:      "$period.label",
    total_flags: { $size: "$red_flags" },
    critical_flags: {
      $size: {
        $filter: {
          input: "$red_flags",
          as:    "flag",
          cond:  { $eq: ["$$flag.severity", "CRITICAL"] }
        }
      }
    },
    high_flags: {
      $size: {
        $filter: {
          input: "$red_flags",
          as:    "flag",
          cond:  { $eq: ["$$flag.severity", "HIGH"] }
        }
      }
    },
    flag_types: "$red_flags.flag_type",
    restated:   "$restated"
  }}
]).forEach(d => printjson(d));


// ════════════════════════════════════════════════════════════════
// SECTION 2: EXECUTIVE BEHAVIOR QUERIES
// ════════════════════════════════════════════════════════════════

// ─────────────────────────────────────────────────────────────────
// QUERY 07 — Total Insider Selling Ranked by Executive
// BUSINESS QUESTION: Who sold the most and when?
// ENRON FINDING: Lou Pai sold $270M — more than anyone. Ken Lay sold
//               $107M while publicly urging employees to buy stock.
// ─────────────────────────────────────────────────────────────────
header("07", "Insider Selling Ranked by Executive", "Who sold how much, and when?");

db.executives.aggregate([
  { $match: { company_id: { $exists: true } } },
  { $project: {
    _id: 0,
    name:  1,
    role:  1,
    total_sold_M: {
      $round: [{ $divide: ["$total_insider_sales_usd", 1000000] }, 1]
    },
    number_of_sell_trades: {
      $size: {
        $filter: {
          input: "$insider_trades",
          as:    "t",
          cond:  { $eq: ["$$t.type", "SELL"] }
        }
      }
    },
    earliest_sell: {
      $min: {
        $map: {
          input: { $filter: { input: "$insider_trades", as: "t", cond: { $eq: ["$$t.type", "SELL"] } } },
          as:    "t",
          in:    "$$t.date"
        }
      }
    },
    criminal_outcome: 1
  }},
  { $sort: { total_sold_M: -1 } }
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 08 — Insider Trades Timeline (Chronological)
// BUSINESS QUESTION: How did insider selling accelerate as collapse approached?
// ENRON FINDING: Selling began cautiously in 1999 and reached a frenzy in
//               early 2001 — months before the SEC investigation.
// ─────────────────────────────────────────────────────────────────
header("08", "Insider Trade Timeline", "How did selling accelerate as collapse approached?");

db.executives.aggregate([
  { $unwind: "$insider_trades" },
  { $match:  { "insider_trades.type": "SELL" } },
  { $project: {
    _id: 0,
    executive:  "$name",
    role:       "$role",
    date:       "$insider_trades.date",
    shares:     "$insider_trades.shares",
    value_M:    { $round: [{ $divide: ["$insider_trades.total_value_usd", 1000000] }, 1] },
    days_before_collapse: "$insider_trades.days_before_collapse",
    flag:       "$insider_trades.flag"
  }},
  { $sort: { date: 1 } }
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 09 — Compensation vs EPS Divergence
// BUSINESS QUESTION: Were executives paid more as performance worsened?
// ENRON FINDING: CEO compensation grew 167% from 1996-2000 while
//               free cash flow was negative every single year.
// ─────────────────────────────────────────────────────────────────
header("09", "Compensation vs EPS Divergence", "Were executives rewarded even as the company deteriorated?");

db.executives.aggregate([
  { $unwind: "$compensation" },
  { $group: {
    _id:  "$compensation.year",
    avg_total_comp_M: {
      $avg: { $divide: ["$compensation.total_compensation_usd", 1000000] }
    },
    total_exec_comp_M: {
      $sum: { $divide: ["$compensation.total_compensation_usd", 1000000] }
    },
    executives_counted: { $sum: 1 }
  }},
  { $sort: { _id: 1 } },
  { $lookup: {
    from:         "financials",
    localField:   "_id",
    foreignField: "period.year",
    as:           "fin"
  }},
  { $project: {
    _id: 0,
    year:              "$_id",
    avg_comp_per_exec_M: { $round: ["$avg_total_comp_M", 1] },
    total_exec_comp_M: { $round: ["$total_exec_comp_M", 1] },
    eps: { $round: [{ $arrayElemAt: ["$fin.income_statement.earnings_per_share", 0] }, 2] },
    free_cf_B: {
      $round: [{
        $divide: [{ $arrayElemAt: ["$fin.cash_flow.free_cash_flow_usd", 0] }, 1000000000]
      }, 2]
    },
    divergence_signal: {
      $cond: {
        if: {
          $and: [
            { $gt: ["$avg_total_comp_M", 4] },
            { $lt: [{ $arrayElemAt: ["$fin.cash_flow.free_cash_flow_usd", 0] }, 0] }
          ]
        },
        then: "⚠️  PAYING EXECS WELL WHILE FCF NEGATIVE",
        else: "✅ Aligned"
      }
    }
  }}
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 10 — High-Value Sells Within 200 Days of Collapse
// BUSINESS QUESTION: Who sold large blocks in the final 200 days?
// ENRON FINDING: 4 executives made major sales in this window — total $170M+
//               while the company was already in terminal distress.
// ─────────────────────────────────────────────────────────────────
header("10", "Large Insider Sales Within 200 Days of Collapse", "Who sold major blocks in the final countdown?");

db.executives.aggregate([
  { $unwind: "$insider_trades" },
  { $match: {
    "insider_trades.type": "SELL",
    "insider_trades.days_before_collapse": { $lte: 200 },
    "insider_trades.total_value_usd":      { $gte: 10000000 }
  }},
  { $project: {
    _id: 0,
    executive: "$name",
    role:      "$role",
    date:      "$insider_trades.date",
    value_M:   { $round: [{ $divide: ["$insider_trades.total_value_usd", 1000000] }, 1] },
    days_before_collapse: "$insider_trades.days_before_collapse",
    flag:      "$insider_trades.flag"
  }},
  { $sort: { value_M: -1 } }
]).forEach(d => printjson(d));


// ════════════════════════════════════════════════════════════════
// SECTION 3: CORPORATE STRUCTURE QUERIES
// ════════════════════════════════════════════════════════════════

// ─────────────────────────────────────────────────────────────────
// QUERY 11 — Subsidiary Proliferation Rate
// BUSINESS QUESTION: How fast was Enron creating new entities?
// ENRON FINDING: Grew from 30 entities in 1990 to 3,134 in 2001.
//               The acceleration from 1998 onwards directly tracks SPE creation.
// ─────────────────────────────────────────────────────────────────
header("11", "Subsidiary Proliferation Rate", "How fast was Enron creating new legal entities?");

db.companies.aggregate([
  { $match: { ticker: "ENE" } },
  { $project: {
    _id: 0,
    company: "$name",
    growth_timeline: {
      $objectToArray: "$subsidiary_count_by_year"
    }
  }},
  { $unwind: "$growth_timeline" },
  { $project: {
    year:  "$growth_timeline.k",
    count: "$growth_timeline.v",
    flag: {
      $cond: {
        if:   { $gte: ["$growth_timeline.v", 1000] },
        then: "🔴 ANOMALOUS — SPE proliferation",
        else: {
          $cond: {
            if:   { $gte: ["$growth_timeline.v", 400] },
            then: "🟡 ELEVATED",
            else: "🟢 NORMAL"
          }
        }
      }
    }
  }},
  { $sort: { year: 1 } }
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 12 — Special Purpose Entity Deep Dive
// BUSINESS QUESTION: What was the true purpose and risk of each SPE?
// ENRON FINDING: LJM Cayman alone hid $700M. CFO Fastow personally
//               managed and profited from entities he was supposed to oversee.
// ─────────────────────────────────────────────────────────────────
header("12", "Special Purpose Entity Analysis", "What hidden debt and conflicts existed in each SPE?");

db.companies.aggregate([
  { $match: { ticker: "ENE" } },
  { $unwind: "$subsidiaries" },
  { $match: { "subsidiaries.type": "Special Purpose Entity" } },
  { $project: {
    _id: 0,
    entity:      "$subsidiaries.name",
    jurisdiction: "$subsidiaries.jurisdiction",
    purpose:     "$subsidiaries.purpose",
    created:     "$subsidiaries.created_year",
    hidden_debt_M: {
      $round: [{ $divide: ["$subsidiaries.hidden_debt_usd", 1000000] }, 0]
    },
    risk_flag:   "$subsidiaries.flag"
  }},
  { $sort: { hidden_debt_M: -1 } }
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 13 — Auditor Independence Risk
// BUSINESS QUESTION: Was Arthur Andersen's independence compromised?
// ENRON FINDING: Andersen earned $52M/year — consulting fees ($27M)
//               EXCEEDED audit fees ($25M). Classic independence failure.
// ─────────────────────────────────────────────────────────────────
header("13", "Auditor Independence Analysis", "Were consulting fees compromising audit independence?");

db.companies.aggregate([
  { $match: { ticker: "ENE" } },
  { $project: {
    _id: 0,
    auditor:             "$auditor.firm",
    tenure_years:        "$auditor.tenure_years",
    total_fees_M:        { $divide: ["$auditor.annual_fees_usd", 1000000] },
    audit_fees_M:        { $divide: ["$auditor.audit_fees_usd", 1000000] },
    consulting_fees_M:   { $divide: ["$auditor.consulting_fees_usd", 1000000] },
    consulting_exceeds_audit: {
      $gt: ["$auditor.consulting_fees_usd", "$auditor.audit_fees_usd"]
    },
    independence_flag: "$auditor.flag"
  }}
]).forEach(d => printjson(d));


// ════════════════════════════════════════════════════════════════
// SECTION 4: REGULATORY & RISK SCORE QUERIES
// ════════════════════════════════════════════════════════════════

// ─────────────────────────────────────────────────────────────────
// QUERY 14 — Regulatory Event Escalation by Year
// BUSINESS QUESTION: How did regulatory pressure build over time?
// ENRON FINDING: 0 events 1990-1996 → 2 events 1997-1999 → 5 events 2000-2002.
//               Clustering of events is itself a predictive signal.
// ─────────────────────────────────────────────────────────────────
header("14", "Regulatory Event Escalation by Year", "How did regulatory pressure build as fraud deepened?");

db.regulatory_events.aggregate([
  { $project: {
    year:     { $substr: ["$date", 0, 4] },
    severity: 1,
    outcome:  1,
    event_type: 1
  }},
  { $group: {
    _id: "$year",
    event_count:   { $sum: 1 },
    avg_severity:  { $avg: "$severity" },
    max_severity:  { $max: "$severity" },
    criminal_events: {
      $sum: { $cond: [{ $eq: ["$outcome", "criminal_charges"] }, 1, 0] }
    },
    investigations: {
      $sum: { $cond: [{ $eq: ["$outcome", "investigation"] }, 1, 0] }
    }
  }},
  { $sort: { _id: 1 } },
  { $project: {
    _id: 0,
    year:          "$_id",
    event_count:   1,
    avg_severity:  { $round: ["$avg_severity", 1] },
    max_severity:  1,
    criminal_events: 1,
    pressure_level: {
      $cond: {
        if:   { $gte: ["$max_severity", 9] },
        then: "🔴 CRITICAL",
        else: {
          $cond: {
            if:   { $gte: ["$avg_severity", 6] },
            then: "🟡 HIGH",
            else: "🟢 LOW"
          }
        }
      }
    }
  }}
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 15 — Events That Resulted in Restatement
// BUSINESS QUESTION: Which regulatory events forced Enron to admit its numbers were wrong?
// ENRON FINDING: The November 2001 restatement wiped $591M from reported earnings
//               and exposed $11.8B in hidden debt — triggering the final collapse.
// ─────────────────────────────────────────────────────────────────
header("15", "Events That Triggered Restatements", "Which regulatory events forced Enron to admit its numbers were wrong?");

db.regulatory_events.aggregate([
  { $match: { resulted_in_restatement: true } },
  { $project: {
    _id: 0,
    date:       1,
    event_type: 1,
    regulator:  1,
    outcome:    1,
    severity:   1,
    notes:      1
  }},
  { $sort: { date: 1 } }
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 16 — Composite Risk Score Timeline
// BUSINESS QUESTION: How did the overall risk score evolve year by year?
// ENRON FINDING: 12 (LOW) in 1996 → 86 (CRITICAL) in 2000 → 99 in 2001.
//               A 7x increase in composite risk over 5 years.
// ─────────────────────────────────────────────────────────────────
header("16", "Composite Risk Score Timeline", "How did the overall risk score evolve — and when did it cross each threshold?");

db.risk_scores.aggregate([
  { $match: { company_name: "Enron Corporation" } },
  { $sort:  { "period.year": 1 } },
  { $project: {
    _id: 0,
    period:          "$period.label",
    composite_score: 1,
    risk_level:      1,
    alert_count:     { $size: "$triggered_alerts" },
    top_alert:       { $arrayElemAt: ["$triggered_alerts", 0] },
    recommendation:  1
  }}
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 17 — Critical Alert Drill-Down
// BUSINESS QUESTION: What specific signals triggered CRITICAL ratings?
// ENRON FINDING: In FY2000, 6 simultaneous CRITICAL alerts fired —
//               the single highest-density risk signal in the dataset.
// ─────────────────────────────────────────────────────────────────
header("17", "CRITICAL Alert Drill-Down", "What specific signals triggered the highest risk ratings?");

db.risk_scores.aggregate([
  { $match: { risk_level: "CRITICAL" } },
  { $sort:  { composite_score: -1 } },
  { $project: {
    _id: 0,
    period:          "$period.label",
    composite_score: 1,
    triggered_alerts: 1,
    recommendation:  1,
    system_note:     1
  }}
]).forEach(d => printjson(d));


// ════════════════════════════════════════════════════════════════
// SECTION 5: ADVANCED CROSS-COLLECTION QUERIES
// ════════════════════════════════════════════════════════════════

// ─────────────────────────────────────────────────────────────────
// QUERY 18 — Multi-Signal Convergence (The "Perfect Storm" Query)
// BUSINESS QUESTION: In which period did ALL fraud signals fire simultaneously?
// ENRON FINDING: FY2000 — Z-Score distress + M-Score manipulation + Insider
//               selling peak + Regulatory pressure + SPE debt critical.
//               All 5 dimensions in the red at the same time.
// ─────────────────────────────────────────────────────────────────
header("18", "Multi-Signal Convergence", "In which period did ALL fraud signals fire simultaneously?");

db.financials.aggregate([
  { $match: { company_name: "Enron Corporation" } },
  { $lookup: {
    from:         "risk_scores",
    localField:   "period.year",
    foreignField: "period.year",
    as:           "risk"
  }},
  { $project: {
    _id: 0,
    period:         "$period.label",
    z_distress:     { $eq: ["$computed_scores.altman_zone", "DISTRESS"] },
    m_manipulating: "$computed_scores.beneish_manipulating",
    cf_negative:    { $lt: ["$cash_flow.operating_cf_usd", 0] },
    hidden_debt:    { $gt: ["$balance_sheet.off_balance_sheet_debt_usd", 0] },
    has_red_flags:  { $gt: [{ $size: "$red_flags" }, 0] },
    composite_score: { $arrayElemAt: ["$risk.composite_score", 0] },
    risk_level:     { $arrayElemAt: ["$risk.risk_level", 0] },
    signals_firing: {
      $add: [
        { $cond: [{ $eq: ["$computed_scores.altman_zone", "DISTRESS"] }, 1, 0] },
        { $cond: ["$computed_scores.beneish_manipulating", 1, 0] },
        { $cond: [{ $lt: ["$cash_flow.operating_cf_usd", 0] }, 1, 0] },
        { $cond: [{ $gt: ["$balance_sheet.off_balance_sheet_debt_usd", 0] }, 1, 0] },
        { $cond: [{ $gt: [{ $size: "$red_flags" }, 2] }, 1, 0] }
      ]
    }
  }},
  { $sort: { signals_firing: -1, period: 1 } }
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 19 — Whistleblower Event Cross-Reference
// BUSINESS QUESTION: What was the financial state when the whistleblower spoke?
// ENRON FINDING: Sherron Watkins sent her memo in Aug 2001 when the company
//               was already at Z-Score 0.34 and composite risk 99/100.
// ─────────────────────────────────────────────────────────────────
header("19", "Whistleblower Event Context", "What was the financial state when the whistleblower raised the alarm?");

db.regulatory_events.aggregate([
  { $match: { "whistleblower.existed": true } },
  { $lookup: {
    from:         "financials",
    localField:   "company_id",
    foreignField: "company_id",
    as:           "latest_financials"
  }},
  { $project: {
    _id: 0,
    event_date:   "$date",
    event_type:   1,
    whistleblower: 1,
    severity:     1,
    outcome:      1,
    notes:        1
  }},
  { $sort: { event_date: 1 } }
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 20 — Executive Departure Timing vs Financial Health
// BUSINESS QUESTION: Did executives leave before or after the worst was known?
// ENRON FINDING: Skilling resigned August 14, 2001 — when Z-Score was
//               already in terminal range. Fastow fired October 24, 2001
//               — 38 days before bankruptcy.
// ─────────────────────────────────────────────────────────────────
header("20", "Executive Departure Timing vs Financial Health", "Did executives leave before or after the worst was publicly known?");

db.executives.aggregate([
  { $match: { "tenure.end_date": { $exists: true, $ne: null } } },
  { $project: {
    _id: 0,
    name:             1,
    role:             1,
    departure_date:   "$tenure.end_date",
    departure_reason: "$tenure.departure_reason",
    total_sold_before_leaving_M: {
      $round: [{ $divide: ["$total_insider_sales_usd", 1000000] }, 1]
    },
    criminal_outcome: 1
  }},
  { $sort: { departure_date: 1 } }
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 21 — Operating Margin Anomaly Detection
// BUSINESS QUESTION: Was Enron's margin physically possible for an energy trader?
// ENRON FINDING: FY2000 operating margin was 1.38% on $100.8B revenue.
//               Industry average for legitimate trading firms: 8-12%.
//               This alone should have triggered immediate investigation.
// ─────────────────────────────────────────────────────────────────
header("21", "Operating Margin Anomaly", "Was Enron's margin physically possible for a legitimate trading business?");

db.financials.aggregate([
  { $match: { company_name: "Enron Corporation" } },
  { $sort:  { "period.year": 1 } },
  { $project: {
    _id: 0,
    period:         "$period.label",
    revenue_B:      { $round: [{ $divide: ["$income_statement.revenue_usd", 1000000000] }, 1] },
    ebit_M:         { $round: [{ $divide: ["$income_statement.ebit_usd", 1000000] }, 0] },
    operating_margin_pct: {
      $round: [{
        $multiply: [{
          $divide: ["$income_statement.ebit_usd", "$income_statement.revenue_usd"]
        }, 100]
      }, 2]
    },
    industry_avg_margin: "8-12%",
    verdict: {
      $cond: {
        if: { $lt: [{ $divide: ["$income_statement.ebit_usd", "$income_statement.revenue_usd"] }, 0.02] },
        then: "🔴 IMPOSSIBLE — Below minimum viable trading margin",
        else: "🟢 Within normal range"
      }
    }
  }}
]).forEach(d => printjson(d));


// ─────────────────────────────────────────────────────────────────
// QUERY 22 — MASTER SUMMARY: Full Case Study in One Query
// BUSINESS QUESTION: Complete picture — everything in one output.
// ENRON FINDING: The definitive cross-collection summary of the entire fraud.
// ─────────────────────────────────────────────────────────────────
header("22", "MASTER SUMMARY — Complete Case Study", "The full Enron early warning picture in a single query.");

db.risk_scores.aggregate([
  { $match: { company_name: "Enron Corporation" } },
  { $sort:  { "period.year": 1 } },
  { $lookup: {
    from:         "financials",
    localField:   "period.year",
    foreignField: "period.year",
    as:           "fin"
  }},
  { $project: {
    _id: 0,
    period:          "$period.label",
    composite_score: 1,
    risk_level:      1,
    z_score:         { $arrayElemAt: ["$fin.computed_scores.altman_z_score", 0] },
    z_zone:          { $arrayElemAt: ["$fin.computed_scores.altman_zone", 0] },
    m_score:         { $arrayElemAt: ["$fin.computed_scores.beneish_m_score", 0] },
    manipulating:    { $arrayElemAt: ["$fin.computed_scores.beneish_manipulating", 0] },
    hidden_debt_B:   {
      $round: [{
        $divide: [{ $arrayElemAt: ["$fin.balance_sheet.off_balance_sheet_debt_usd", 0] }, 1000000000]
      }, 2]
    },
    operating_cf_B:  {
      $round: [{
        $divide: [{ $arrayElemAt: ["$fin.cash_flow.operating_cf_usd", 0] }, 1000000000]
      }, 2]
    },
    alert_count:     { $size: "$triggered_alerts" },
    action_required: "$recommendation"
  }}
]).forEach(d => printjson(d));

print("\n" + "═".repeat(60));
print("  ALL 22 QUERIES COMPLETE");
print("  Project Enron — Early Warning System");
print("═".repeat(60) + "\n");
