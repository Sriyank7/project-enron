using MongoDB.Driver;
using MongoDB.Bson;
using EnronEarlyWarning.Data;
using EnronEarlyWarning.Data.Models;

namespace EnronEarlyWarning.Core.Engines;

/// <summary>
/// Runs all 22 business intelligence aggregation queries.
/// Each method maps directly to the matching query in queries.js.
/// </summary>
public class QueryService
{
    private readonly MongoDbContext _ctx;
    public QueryService(MongoDbContext ctx) => _ctx = ctx;

    // ── Q01: Revenue vs Cash Flow Divergence ─────────────────────────────
    public async Task<List<BsonDocument>> Q01_RevenueCashFlowDivergenceAsync(string companyName)
    {
        var pipeline = new[]
        {
            new BsonDocument("$match",  new BsonDocument("company_name", companyName)),
            new BsonDocument("$sort",   new BsonDocument { { "period.year", 1 }, { "period.quarter", 1 } }),
            new BsonDocument("$project", new BsonDocument
            {
                { "_id", 0 },
                { "period",          "$period.label" },
                { "revenue_B",       new BsonDocument("$round", new BsonArray {
                    new BsonDocument("$divide", new BsonArray { "$income_statement.revenue_usd", 1_000_000_000 }), 2 }) },
                { "operating_cf_B",  new BsonDocument("$round", new BsonArray {
                    new BsonDocument("$divide", new BsonArray { "$cash_flow.operating_cf_usd", 1_000_000_000 }), 2 }) },
                { "free_cash_flow_B", new BsonDocument("$round", new BsonArray {
                    new BsonDocument("$divide", new BsonArray { "$cash_flow.free_cash_flow_usd", 1_000_000_000 }), 2 }) },
                { "cf_as_pct_revenue", new BsonDocument("$round", new BsonArray {
                    new BsonDocument("$multiply", new BsonArray {
                        new BsonDocument("$divide", new BsonArray { "$cash_flow.operating_cf_usd", "$income_statement.revenue_usd" }),
                        100 }), 1 }) }
            })
        };
        return await _ctx.Financials.Aggregate<BsonDocument>(pipeline).ToListAsync();
    }

    // ── Q02: Off-Balance-Sheet Debt Exposure ─────────────────────────────
    public async Task<List<BsonDocument>> Q02_HiddenDebtExposureAsync(string companyName)
    {
        var pipeline = new[]
        {
            new BsonDocument("$match", new BsonDocument("company_name", companyName)),
            new BsonDocument("$sort",  new BsonDocument("period.year", 1)),
            new BsonDocument("$project", new BsonDocument
            {
                { "_id", 0 },
                { "period",            "$period.label" },
                { "reported_debt_B",   new BsonDocument("$round", new BsonArray {
                    new BsonDocument("$divide", new BsonArray { "$balance_sheet.long_term_debt_usd", 1_000_000_000 }), 2 }) },
                { "hidden_spe_debt_B", new BsonDocument("$round", new BsonArray {
                    new BsonDocument("$divide", new BsonArray { "$balance_sheet.off_balance_sheet_debt_usd", 1_000_000_000 }), 2 }) },
                { "hidden_as_pct_assets", new BsonDocument("$round", new BsonArray {
                    new BsonDocument("$multiply", new BsonArray {
                        new BsonDocument("$divide", new BsonArray {
                            "$balance_sheet.off_balance_sheet_debt_usd",
                            "$balance_sheet.total_assets_usd" }), 100 }), 1 }) },
                { "equity_if_consolidated_B", new BsonDocument("$round", new BsonArray {
                    new BsonDocument("$divide", new BsonArray {
                        new BsonDocument("$subtract", new BsonArray {
                            "$balance_sheet.equity_usd",
                            "$balance_sheet.off_balance_sheet_debt_usd" }), 1_000_000_000 }), 2 }) }
            })
        };
        return await _ctx.Financials.Aggregate<BsonDocument>(pipeline).ToListAsync();
    }

    // ── Q03: Altman Z-Score Trajectory ───────────────────────────────────
    public async Task<List<BsonDocument>> Q03_ZScoreTrajectoryAsync(string companyName)
    {
        var pipeline = new[]
        {
            new BsonDocument("$match", new BsonDocument("company_name", companyName)),
            new BsonDocument("$sort",  new BsonDocument { { "period.year", 1 }, { "period.quarter", 1 } }),
            new BsonDocument("$project", new BsonDocument
            {
                { "_id", 0 },
                { "period",  "$period.label" },
                { "z_score", "$computed_scores.altman_z_score" },
                { "zone",    "$computed_scores.altman_zone" }
            })
        };
        return await _ctx.Financials.Aggregate<BsonDocument>(pipeline).ToListAsync();
    }

    // ── Q04: Beneish M-Score Manipulation ────────────────────────────────
    public async Task<List<BsonDocument>> Q04_MScoreManipulationAsync(string companyName)
    {
        var pipeline = new[]
        {
            new BsonDocument("$match", new BsonDocument("company_name", companyName)),
            new BsonDocument("$sort",  new BsonDocument("period.year", 1)),
            new BsonDocument("$project", new BsonDocument
            {
                { "_id", 0 },
                { "period",       "$period.label" },
                { "m_score",      "$computed_scores.beneish_m_score" },
                { "threshold",    -1.78 },
                { "manipulating", "$computed_scores.beneish_manipulating" },
                { "restated",     "$restated" }
            })
        };
        return await _ctx.Financials.Aggregate<BsonDocument>(pipeline).ToListAsync();
    }

    // ── Q06: Red Flag Escalation ─────────────────────────────────────────
    public async Task<List<BsonDocument>> Q06_RedFlagEscalationAsync(string companyName)
    {
        var pipeline = new[]
        {
            new BsonDocument("$match", new BsonDocument("company_name", companyName)),
            new BsonDocument("$sort",  new BsonDocument("period.year", 1)),
            new BsonDocument("$project", new BsonDocument
            {
                { "_id", 0 },
                { "period",       "$period.label" },
                { "total_flags",  new BsonDocument("$size", "$red_flags") },
                { "critical_flags", new BsonDocument("$size", new BsonDocument("$filter", new BsonDocument
                    { { "input", "$red_flags" }, { "as", "f" }, { "cond", new BsonDocument("$eq", new BsonArray { "$$f.severity", "CRITICAL" }) } })) },
                { "flag_types",   "$red_flags.flag_type" }
            })
        };
        return await _ctx.Financials.Aggregate<BsonDocument>(pipeline).ToListAsync();
    }

    // ── Q07: Insider Selling Ranked ───────────────────────────────────────
    public async Task<List<BsonDocument>> Q07_InsiderSellingRankedAsync()
    {
        var pipeline = new[]
        {
            new BsonDocument("$project", new BsonDocument
            {
                { "_id", 0 },
                { "name", 1 },
                { "role", 1 },
                { "total_sold_M", new BsonDocument("$round", new BsonArray {
                    new BsonDocument("$divide", new BsonArray { "$total_insider_sales_usd", 1_000_000 }), 1 }) },
                { "criminal_outcome", 1 }
            }),
            new BsonDocument("$sort", new BsonDocument("total_sold_M", -1))
        };
        return await _ctx.Executives.Aggregate<BsonDocument>(pipeline).ToListAsync();
    }

    // ── Q11: Subsidiary Proliferation ────────────────────────────────────
    public async Task<List<BsonDocument>> Q11_SubsidiaryProliferationAsync(string ticker)
    {
        var pipeline = new[]
        {
            new BsonDocument("$match", new BsonDocument("ticker", ticker)),
            new BsonDocument("$project", new BsonDocument
            {
                { "_id", 0 },
                { "growth_timeline", new BsonDocument("$objectToArray", "$subsidiary_count_by_year") }
            }),
            new BsonDocument("$unwind", "$growth_timeline"),
            new BsonDocument("$project", new BsonDocument
            {
                { "_id", 0 },
                { "year",  "$growth_timeline.k" },
                { "count", "$growth_timeline.v" }
            }),
            new BsonDocument("$sort", new BsonDocument("year", 1))
        };
        return await _ctx.Companies.Aggregate<BsonDocument>(pipeline).ToListAsync();
    }

    // ── Q14: Regulatory Escalation by Year ───────────────────────────────
    public async Task<List<BsonDocument>> Q14_RegulatoryEscalationAsync()
    {
        var pipeline = new[]
        {
            new BsonDocument("$project", new BsonDocument
            {
                { "year",     new BsonDocument("$substr", new BsonArray { "$date", 0, 4 }) },
                { "severity", 1 },
                { "outcome",  1 }
            }),
            new BsonDocument("$group", new BsonDocument
            {
                { "_id",          "$year" },
                { "event_count",  new BsonDocument("$sum", 1) },
                { "avg_severity", new BsonDocument("$avg", "$severity") },
                { "max_severity", new BsonDocument("$max", "$severity") }
            }),
            new BsonDocument("$sort", new BsonDocument("_id", 1)),
            new BsonDocument("$project", new BsonDocument
            {
                { "_id", 0 },
                { "year",         "$_id" },
                { "event_count",  1 },
                { "avg_severity", new BsonDocument("$round", new BsonArray { "$avg_severity", 1 }) },
                { "max_severity", 1 }
            })
        };
        return await _ctx.RegulatoryEvents.Aggregate<BsonDocument>(pipeline).ToListAsync();
    }

    // ── Q16: Composite Risk Score Timeline ───────────────────────────────
    public async Task<List<BsonDocument>> Q16_RiskScoreTimelineAsync(string companyName)
    {
        var pipeline = new[]
        {
            new BsonDocument("$match", new BsonDocument("company_name", companyName)),
            new BsonDocument("$sort",  new BsonDocument("period.year", 1)),
            new BsonDocument("$project", new BsonDocument
            {
                { "_id", 0 },
                { "period",          "$period.label" },
                { "composite_score", 1 },
                { "risk_level",      1 },
                { "alert_count",     new BsonDocument("$size", "$triggered_alerts") },
                { "top_alert",       new BsonDocument("$arrayElemAt", new BsonArray { "$triggered_alerts", 0 }) }
            })
        };
        return await _ctx.RiskScores.Aggregate<BsonDocument>(pipeline).ToListAsync();
    }

    // ── Q18: Multi-Signal Convergence ─────────────────────────────────────
    public async Task<List<BsonDocument>> Q18_MultiSignalConvergenceAsync(string companyName)
    {
        var pipeline = new[]
        {
            new BsonDocument("$match", new BsonDocument("company_name", companyName)),
            new BsonDocument("$project", new BsonDocument
            {
                { "_id", 0 },
                { "period",         "$period.label" },
                { "z_distress",     new BsonDocument("$eq", new BsonArray { "$computed_scores.altman_zone", "DISTRESS" }) },
                { "m_manipulating", "$computed_scores.beneish_manipulating" },
                { "cf_negative",    new BsonDocument("$lt", new BsonArray { "$cash_flow.operating_cf_usd", 0 }) },
                { "hidden_debt",    new BsonDocument("$gt", new BsonArray { "$balance_sheet.off_balance_sheet_debt_usd", 0 }) },
                { "signals_firing", new BsonDocument("$add", new BsonArray
                    {
                        new BsonDocument("$cond", new BsonArray { new BsonDocument("$eq", new BsonArray { "$computed_scores.altman_zone", "DISTRESS" }), 1, 0 }),
                        new BsonDocument("$cond", new BsonArray { "$computed_scores.beneish_manipulating", 1, 0 }),
                        new BsonDocument("$cond", new BsonArray { new BsonDocument("$lt", new BsonArray { "$cash_flow.operating_cf_usd", 0 }), 1, 0 }),
                        new BsonDocument("$cond", new BsonArray { new BsonDocument("$gt", new BsonArray { "$balance_sheet.off_balance_sheet_debt_usd", 0 }), 1, 0 }),
                        new BsonDocument("$cond", new BsonArray { new BsonDocument("$gt", new BsonArray { new BsonDocument("$size", "$red_flags"), 2 }), 1, 0 })
                    }) }
            }),
            new BsonDocument("$sort", new BsonDocument("signals_firing", -1))
        };
        return await _ctx.Financials.Aggregate<BsonDocument>(pipeline).ToListAsync();
    }

    // ── RUN ALL — convenience method ──────────────────────────────────────
    public async Task<Dictionary<string, object>> RunAllAsync(string companyName = "Enron Corporation", string ticker = "ENE")
    {
        return new Dictionary<string, object>
        {
            ["Q01_RevenueCashFlowDivergence"] = await Q01_RevenueCashFlowDivergenceAsync(companyName),
            ["Q02_HiddenDebtExposure"]        = await Q02_HiddenDebtExposureAsync(companyName),
            ["Q03_ZScoreTrajectory"]          = await Q03_ZScoreTrajectoryAsync(companyName),
            ["Q04_MScoreManipulation"]        = await Q04_MScoreManipulationAsync(companyName),
            ["Q06_RedFlagEscalation"]         = await Q06_RedFlagEscalationAsync(companyName),
            ["Q07_InsiderSellingRanked"]      = await Q07_InsiderSellingRankedAsync(),
            ["Q11_SubsidiaryProliferation"]   = await Q11_SubsidiaryProliferationAsync(ticker),
            ["Q14_RegulatoryEscalation"]      = await Q14_RegulatoryEscalationAsync(),
            ["Q16_RiskScoreTimeline"]         = await Q16_RiskScoreTimelineAsync(companyName),
            ["Q18_MultiSignalConvergence"]    = await Q18_MultiSignalConvergenceAsync(companyName),
        };
    }
}
