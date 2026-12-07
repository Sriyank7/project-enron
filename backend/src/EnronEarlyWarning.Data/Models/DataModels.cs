using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace EnronEarlyWarning.Data.Models;

// ─── COMPANY ────────────────────────────────────────────────────────────────
public class Company
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = string.Empty;

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("ticker")]
    public string Ticker { get; set; } = string.Empty;

    [BsonElement("sector")]
    public string Sector { get; set; } = string.Empty;

    [BsonElement("status")]
    public string Status { get; set; } = string.Empty;      // active | distressed | collapsed

    [BsonElement("collapse_date")]
    public string? CollapseDate { get; set; }

    [BsonElement("collapse_reason")]
    public string? CollapseReason { get; set; }

    [BsonElement("subsidiaries")]
    public List<Subsidiary> Subsidiaries { get; set; } = new();

    [BsonElement("subsidiary_count_by_year")]
    public Dictionary<string, int> SubsidiaryCountByYear { get; set; } = new();

    [BsonElement("auditor")]
    public Auditor? Auditor { get; set; }

    [BsonElement("total_investor_losses_usd")]
    public long? TotalInvestorLossesUsd { get; set; }
}

public class Subsidiary
{
    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("jurisdiction")]
    public string Jurisdiction { get; set; } = string.Empty;

    [BsonElement("type")]
    public string Type { get; set; } = string.Empty;

    [BsonElement("purpose")]
    public string Purpose { get; set; } = string.Empty;

    [BsonElement("created_year")]
    public int CreatedYear { get; set; }

    [BsonElement("hidden_debt_usd")]
    public long HiddenDebtUsd { get; set; }

    [BsonElement("flag")]
    public string? Flag { get; set; }
}

public class Auditor
{
    [BsonElement("firm")]
    public string Firm { get; set; } = string.Empty;

    [BsonElement("tenure_years")]
    public int TenureYears { get; set; }

    [BsonElement("annual_fees_usd")]
    public long AnnualFeesUsd { get; set; }

    [BsonElement("audit_fees_usd")]
    public long AuditFeesUsd { get; set; }

    [BsonElement("consulting_fees_usd")]
    public long ConsultingFeesUsd { get; set; }

    [BsonElement("flag")]
    public string? Flag { get; set; }
}

// ─── FINANCIALS ─────────────────────────────────────────────────────────────
public class Financial
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = string.Empty;

    [BsonElement("company_id")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string CompanyId { get; set; } = string.Empty;

    [BsonElement("company_name")]
    public string CompanyName { get; set; } = string.Empty;

    [BsonElement("period")]
    public Period Period { get; set; } = new();

    [BsonElement("income_statement")]
    public IncomeStatement IncomeStatement { get; set; } = new();

    [BsonElement("balance_sheet")]
    public BalanceSheet BalanceSheet { get; set; } = new();

    [BsonElement("cash_flow")]
    public CashFlow CashFlow { get; set; } = new();

    [BsonElement("market_data")]
    public MarketData MarketData { get; set; } = new();

    [BsonElement("computed_scores")]
    public ComputedScores ComputedScores { get; set; } = new();

    [BsonElement("red_flags")]
    public List<RedFlag> RedFlags { get; set; } = new();

    [BsonElement("restated")]
    public bool Restated { get; set; }

    [BsonElement("notes")]
    public string? Notes { get; set; }
}

public class Period
{
    [BsonElement("year")]
    public int Year { get; set; }

    [BsonElement("quarter")]
    public int Quarter { get; set; }

    [BsonElement("label")]
    public string Label { get; set; } = string.Empty;
}

public class IncomeStatement
{
    [BsonElement("revenue_usd")]
    public long RevenueUsd { get; set; }

    [BsonElement("ebitda_usd")]
    public long EbitdaUsd { get; set; }

    [BsonElement("ebit_usd")]
    public long EbitUsd { get; set; }

    [BsonElement("net_income_usd")]
    public long NetIncomeUsd { get; set; }

    [BsonElement("earnings_per_share")]
    public double EarningsPerShare { get; set; }
}

public class BalanceSheet
{
    [BsonElement("total_assets_usd")]
    public long TotalAssetsUsd { get; set; }

    [BsonElement("total_liabilities_usd")]
    public long TotalLiabilitiesUsd { get; set; }

    [BsonElement("equity_usd")]
    public long EquityUsd { get; set; }

    [BsonElement("current_assets_usd")]
    public long CurrentAssetsUsd { get; set; }

    [BsonElement("current_liabilities_usd")]
    public long CurrentLiabilitiesUsd { get; set; }

    [BsonElement("long_term_debt_usd")]
    public long LongTermDebtUsd { get; set; }

    [BsonElement("off_balance_sheet_debt_usd")]
    public long OffBalanceSheetDebtUsd { get; set; }

    [BsonElement("retained_earnings_usd")]
    public long RetainedEarningsUsd { get; set; }

    [BsonElement("working_capital_usd")]
    public long WorkingCapitalUsd { get; set; }
}

public class CashFlow
{
    [BsonElement("operating_cf_usd")]
    public long OperatingCfUsd { get; set; }

    [BsonElement("investing_cf_usd")]
    public long InvestingCfUsd { get; set; }

    [BsonElement("financing_cf_usd")]
    public long FinancingCfUsd { get; set; }

    [BsonElement("free_cash_flow_usd")]
    public long FreeCashFlowUsd { get; set; }
}

public class MarketData
{
    [BsonElement("market_cap_usd")]
    public long MarketCapUsd { get; set; }

    [BsonElement("stock_price_close")]
    public double StockPriceClose { get; set; }
}

public class ComputedScores
{
    [BsonElement("altman_z_score")]
    public double AltmanZScore { get; set; }

    [BsonElement("altman_zone")]
    public string AltmanZone { get; set; } = string.Empty;

    [BsonElement("beneish_m_score")]
    public double BeneishMScore { get; set; }

    [BsonElement("beneish_manipulating")]
    public bool BeneishManipulating { get; set; }

    [BsonElement("piotroski_f_score")]
    public int PiotroskiFScore { get; set; }
}

public class RedFlag
{
    [BsonElement("flag_type")]
    public string FlagType { get; set; } = string.Empty;

    [BsonElement("severity")]
    public string Severity { get; set; } = string.Empty;

    [BsonElement("description")]
    public string Description { get; set; } = string.Empty;
}

// ─── EXECUTIVE ───────────────────────────────────────────────────────────────
public class Executive
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = string.Empty;

    [BsonElement("company_id")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string CompanyId { get; set; } = string.Empty;

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("role")]
    public string Role { get; set; } = string.Empty;

    [BsonElement("tenure")]
    public Tenure Tenure { get; set; } = new();

    [BsonElement("compensation")]
    public List<CompensationRecord> Compensation { get; set; } = new();

    [BsonElement("insider_trades")]
    public List<InsiderTrade> InsiderTrades { get; set; } = new();

    [BsonElement("total_insider_sales_usd")]
    public long TotalInsiderSalesUsd { get; set; }

    [BsonElement("criminal_outcome")]
    public string? CriminalOutcome { get; set; }

    [BsonElement("red_flags")]
    public List<ExecutiveRedFlag> RedFlags { get; set; } = new();
}

public class Tenure
{
    [BsonElement("start_date")]
    public string StartDate { get; set; } = string.Empty;

    [BsonElement("end_date")]
    public string? EndDate { get; set; }

    [BsonElement("departure_reason")]
    public string? DepartureReason { get; set; }
}

public class CompensationRecord
{
    [BsonElement("year")]
    public int Year { get; set; }

    [BsonElement("base_salary_usd")]
    public long BaseSalaryUsd { get; set; }

    [BsonElement("bonus_usd")]
    public long BonusUsd { get; set; }

    [BsonElement("stock_options_exercised")]
    public long StockOptionsExercised { get; set; }

    [BsonElement("total_compensation_usd")]
    public long TotalCompensationUsd { get; set; }
}

public class InsiderTrade
{
    [BsonElement("date")]
    public string Date { get; set; } = string.Empty;

    [BsonElement("type")]
    public string Type { get; set; } = string.Empty;   // BUY | SELL

    [BsonElement("shares")]
    public long Shares { get; set; }

    [BsonElement("price_per_share")]
    public double PricePerShare { get; set; }

    [BsonElement("total_value_usd")]
    public long TotalValueUsd { get; set; }

    [BsonElement("days_before_collapse")]
    public int DaysBeforeCollapse { get; set; }

    [BsonElement("flag")]
    public string? Flag { get; set; }
}

public class ExecutiveRedFlag
{
    [BsonElement("flag_type")]
    public string FlagType { get; set; } = string.Empty;

    [BsonElement("date")]
    public string Date { get; set; } = string.Empty;

    [BsonElement("description")]
    public string Description { get; set; } = string.Empty;
}

// ─── REGULATORY EVENT ────────────────────────────────────────────────────────
public class RegulatoryEvent
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = string.Empty;

    [BsonElement("company_id")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string CompanyId { get; set; } = string.Empty;

    [BsonElement("event_type")]
    public string EventType { get; set; } = string.Empty;

    [BsonElement("regulator")]
    public string Regulator { get; set; } = string.Empty;

    [BsonElement("date")]
    public string Date { get; set; } = string.Empty;

    [BsonElement("description")]
    public string Description { get; set; } = string.Empty;

    [BsonElement("outcome")]
    public string Outcome { get; set; } = string.Empty;

    [BsonElement("amount_fined_usd")]
    public long AmountFinedUsd { get; set; }

    [BsonElement("severity")]
    public int Severity { get; set; }

    [BsonElement("resulted_in_restatement")]
    public bool ResultedInRestatement { get; set; }

    [BsonElement("notes")]
    public string? Notes { get; set; }
}

// ─── RISK SCORE ──────────────────────────────────────────────────────────────
public class RiskScore
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    public string Id { get; set; } = string.Empty;

    [BsonElement("company_id")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string CompanyId { get; set; } = string.Empty;

    [BsonElement("company_name")]
    public string CompanyName { get; set; } = string.Empty;

    [BsonElement("period")]
    public Period Period { get; set; } = new();

    [BsonElement("composite_score")]
    public double CompositeScore { get; set; }

    [BsonElement("risk_level")]
    public string RiskLevel { get; set; } = string.Empty;

    [BsonElement("triggered_alerts")]
    public List<string> TriggeredAlerts { get; set; } = new();

    [BsonElement("recommendation")]
    public string Recommendation { get; set; } = string.Empty;

    [BsonElement("system_note")]
    public string? SystemNote { get; set; }
}
