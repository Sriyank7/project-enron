using Microsoft.AspNetCore.Mvc;
using EnronEarlyWarning.Data;
using EnronEarlyWarning.Data.Models;
using EnronEarlyWarning.Core.Engines;

namespace EnronEarlyWarning.API.Controllers;

// ════════════════════════════════════════════════════════════════════════════
//  COMPANY CONTROLLER
// ════════════════════════════════════════════════════════════════════════════
[ApiController]
[Route("api/companies")]
public class CompanyController : ControllerBase
{
    private readonly ICompanyRepository _companies;
    public CompanyController(ICompanyRepository companies) => _companies = companies;

    /// <summary>GET /api/companies — All companies</summary>
    [HttpGet]
    public async Task<IActionResult> GetAll() =>
        Ok(await _companies.GetAllAsync());

    /// <summary>GET /api/companies/{ticker} — Company by ticker (e.g. ENE)</summary>
    [HttpGet("{ticker}")]
    public async Task<IActionResult> GetByTicker(string ticker)
    {
        var company = await _companies.GetByTickerAsync(ticker);
        return company is null ? NotFound($"No company found with ticker {ticker}") : Ok(company);
    }

    /// <summary>GET /api/companies/collapsed — All collapsed companies</summary>
    [HttpGet("status/collapsed")]
    public async Task<IActionResult> GetCollapsed() =>
        Ok(await _companies.GetByStatusAsync("collapsed"));

    /// <summary>GET /api/companies/{ticker}/subsidiaries — Subsidiary breakdown</summary>
    [HttpGet("{ticker}/subsidiaries")]
    public async Task<IActionResult> GetSubsidiaries(string ticker)
    {
        var company = await _companies.GetByTickerAsync(ticker);
        if (company is null) return NotFound();
        return Ok(new
        {
            company  = company.Name,
            total    = company.Subsidiaries.Count,
            growth   = company.SubsidiaryCountByYear,
            entities = company.Subsidiaries
        });
    }
}

// ════════════════════════════════════════════════════════════════════════════
//  FINANCIALS CONTROLLER
// ════════════════════════════════════════════════════════════════════════════
[ApiController]
[Route("api/financials")]
public class FinancialsController : ControllerBase
{
    private readonly IFinancialRepository  _financials;
    private readonly ICompanyRepository   _companies;

    public FinancialsController(IFinancialRepository financials, ICompanyRepository companies)
    {
        _financials = financials;
        _companies  = companies;
    }

    /// <summary>GET /api/financials/{ticker}/timeseries — Full financial history</summary>
    [HttpGet("{ticker}/timeseries")]
    public async Task<IActionResult> GetTimeSeries(string ticker)
    {
        var company = await _companies.GetByTickerAsync(ticker);
        if (company is null) return NotFound();
        var data = await _financials.GetByCompanyAsync(company.Id);
        return Ok(new {
            company = company.Name,
            periods = data.Count,
            data    = data.Select(f => new {
                period     = f.Period.Label,
                revenue    = f.IncomeStatement.RevenueUsd,
                netIncome  = f.IncomeStatement.NetIncomeUsd,
                operatingCf = f.CashFlow.OperatingCfUsd,
                freeCashFlow = f.CashFlow.FreeCashFlowUsd,
                hiddenDebt = f.BalanceSheet.OffBalanceSheetDebtUsd,
                zScore     = f.ComputedScores.AltmanZScore,
                zZone      = f.ComputedScores.AltmanZone,
                mScore     = f.ComputedScores.BeneishMScore,
                manipulating = f.ComputedScores.BeneishManipulating,
                redFlagCount = f.RedFlags.Count,
                restated   = f.Restated
            })
        });
    }

    /// <summary>GET /api/financials/{ticker}/period/{year}/{quarter} — Single period</summary>
    [HttpGet("{ticker}/period/{year}/{quarter}")]
    public async Task<IActionResult> GetByPeriod(string ticker, int year, int quarter)
    {
        var company = await _companies.GetByTickerAsync(ticker);
        if (company is null) return NotFound();
        var f = await _financials.GetByPeriodAsync(company.Id, year, quarter);
        return f is null ? NotFound($"No data for {ticker} {year} Q{quarter}") : Ok(f);
    }

    /// <summary>GET /api/financials/distress — All companies in Altman distress zone</summary>
    [HttpGet("distress")]
    public async Task<IActionResult> GetDistress() =>
        Ok(await _financials.GetDistressZoneAsync());

    /// <summary>GET /api/financials/manipulating — All companies with M-Score > -1.78</summary>
    [HttpGet("manipulating")]
    public async Task<IActionResult> GetManipulating() =>
        Ok(await _financials.GetManipulatingAsync());
}

// ════════════════════════════════════════════════════════════════════════════
//  EXECUTIVES CONTROLLER
// ════════════════════════════════════════════════════════════════════════════
[ApiController]
[Route("api/executives")]
public class ExecutivesController : ControllerBase
{
    private readonly IExecutiveRepository _executives;
    private readonly ICompanyRepository   _companies;

    public ExecutivesController(IExecutiveRepository executives, ICompanyRepository companies)
    {
        _executives = executives;
        _companies  = companies;
    }

    /// <summary>GET /api/executives/{ticker} — All executives for a company</summary>
    [HttpGet("{ticker}")]
    public async Task<IActionResult> GetByCompany(string ticker)
    {
        var company = await _companies.GetByTickerAsync(ticker);
        if (company is null) return NotFound();
        return Ok(await _executives.GetByCompanyAsync(company.Id));
    }

    /// <summary>GET /api/executives/{ticker}/trades — All insider trades</summary>
    [HttpGet("{ticker}/trades")]
    public async Task<IActionResult> GetTrades(string ticker)
    {
        var company = await _companies.GetByTickerAsync(ticker);
        if (company is null) return NotFound();
        var execs   = await _executives.GetByCompanyAsync(company.Id);

        var trades = execs
            .SelectMany(e => e.InsiderTrades.Select(t => new {
                executive   = e.Name,
                role        = e.Role,
                date        = t.Date,
                type        = t.Type,
                shares      = t.Shares,
                priceUsd    = t.PricePerShare,
                totalValueUsd = t.TotalValueUsd,
                daysBeforeCollapse = t.DaysBeforeCollapse,
                flag        = t.Flag
            }))
            .OrderBy(t => t.date)
            .ToList();

        return Ok(new {
            company     = company.Name,
            tradeCount  = trades.Count,
            totalSellValue = trades.Where(t => t.type == "SELL").Sum(t => t.totalValueUsd),
            trades
        });
    }

    /// <summary>GET /api/executives/top-sellers — Top N insider sellers across all companies</summary>
    [HttpGet("top-sellers")]
    public async Task<IActionResult> GetTopSellers([FromQuery] int top = 10) =>
        Ok(await _executives.GetTopSellersAsync(top));
}

// ════════════════════════════════════════════════════════════════════════════
//  RISK SCORE CONTROLLER
// ════════════════════════════════════════════════════════════════════════════
[ApiController]
[Route("api/risk")]
public class RiskController : ControllerBase
{
    private readonly IRiskScoreRepository  _riskScores;
    private readonly IFinancialRepository  _financials;
    private readonly IExecutiveRepository  _executives;
    private readonly IRegulatoryRepository _regulatory;
    private readonly ICompanyRepository    _companies;

    public RiskController(
        IRiskScoreRepository  riskScores,
        IFinancialRepository  financials,
        IExecutiveRepository  executives,
        IRegulatoryRepository regulatory,
        ICompanyRepository    companies)
    {
        _riskScores = riskScores;
        _financials = financials;
        _executives = executives;
        _regulatory = regulatory;
        _companies  = companies;
    }

    /// <summary>GET /api/risk/watchlist — All HIGH and CRITICAL companies</summary>
    [HttpGet("watchlist")]
    public async Task<IActionResult> GetWatchlist() =>
        Ok(await _riskScores.GetWatchlistAsync());

    /// <summary>GET /api/risk/critical — CRITICAL companies only</summary>
    [HttpGet("critical")]
    public async Task<IActionResult> GetCritical() =>
        Ok(await _riskScores.GetCriticalAsync());

    /// <summary>GET /api/risk/{ticker}/latest — Latest risk score for a company</summary>
    [HttpGet("{ticker}/latest")]
    public async Task<IActionResult> GetLatest(string ticker)
    {
        var company = await _companies.GetByTickerAsync(ticker);
        if (company is null) return NotFound();
        var score = await _riskScores.GetLatestAsync(company.Id);
        return score is null ? NotFound("No risk score found") : Ok(score);
    }

    /// <summary>GET /api/risk/{ticker}/history — Full risk score timeline</summary>
    [HttpGet("{ticker}/history")]
    public async Task<IActionResult> GetHistory(string ticker)
    {
        var company = await _companies.GetByTickerAsync(ticker);
        if (company is null) return NotFound();
        var history = await _riskScores.GetHistoryAsync(company.Id);
        return Ok(new {
            company  = company.Name,
            ticker   = company.Ticker,
            periods  = history.Count,
            timeline = history.Select(r => new {
                period         = r.Period.Label,
                compositeScore = r.CompositeScore,
                riskLevel      = r.RiskLevel,
                alertCount     = r.TriggeredAlerts.Count,
                recommendation = r.Recommendation
            })
        });
    }

    /// <summary>POST /api/risk/{ticker}/recompute?year={year}&quarter={quarter} — Recompute score</summary>
    [HttpPost("{ticker}/recompute")]
    public async Task<IActionResult> Recompute(string ticker, [FromQuery] int year, [FromQuery] int quarter)
    {
        var company = await _companies.GetByTickerAsync(ticker);
        if (company is null) return NotFound();

        var current = await _financials.GetByPeriodAsync(company.Id, year, quarter);
        if (current is null) return NotFound($"No financial data for {year} Q{quarter}");

        // Get prior period for Beneish
        var prior   = await _financials.GetByPeriodAsync(company.Id,
            quarter == 1 ? year - 1 : year,
            quarter == 1 ? 4 : quarter - 1);

        var executives   = await _executives.GetByCompanyAsync(company.Id);
        var regEvents    = await _regulatory.GetByCompanyAsync(company.Id);
        var yearEvents   = regEvents.Where(r => r.Date.StartsWith(year.ToString())).ToList();
        int activeInvestigations = yearEvents.Count(r => r.Outcome == "investigation" || r.Outcome == "criminal_charges");

        // Compute scores
        var altman   = AltmanEngine.Compute(current);
        var beneish  = prior is not null
            ? BeneishEngine.Compute(current, prior)
            : BeneishResult.Invalid("No prior period available");
        var execResult  = ExecutiveBehaviorEngine.Compute(executives, year);
        var composite   = CompositeScoreEngine.Compute(
            altman, beneish,
            current.ComputedScores.PiotroskiFScore,
            execResult,
            yearEvents.Count,
            activeInvestigations);

        // Persist
        var riskScore = new RiskScore
        {
            CompanyId      = company.Id,
            CompanyName    = company.Name,
            Period         = current.Period,
            CompositeScore = composite.CompositeScore,
            RiskLevel      = composite.RiskLevel,
            TriggeredAlerts = composite.TriggeredAlerts,
            Recommendation  = composite.Recommendation
        };
        await _riskScores.UpsertAsync(riskScore);

        return Ok(new {
            recomputed   = true,
            period       = $"{year} Q{quarter}",
            composite,
            persisted    = true
        });
    }
}

// ════════════════════════════════════════════════════════════════════════════
//  CASE STUDY CONTROLLER
// ════════════════════════════════════════════════════════════════════════════
[ApiController]
[Route("api/casestudy")]
public class CaseStudyController : ControllerBase
{
    private readonly ICompanyRepository    _companies;
    private readonly IFinancialRepository  _financials;
    private readonly IExecutiveRepository  _executives;
    private readonly IRegulatoryRepository _regulatory;
    private readonly IRiskScoreRepository  _riskScores;

    public CaseStudyController(
        ICompanyRepository    companies,
        IFinancialRepository  financials,
        IExecutiveRepository  executives,
        IRegulatoryRepository regulatory,
        IRiskScoreRepository  riskScores)
    {
        _companies  = companies;
        _financials = financials;
        _executives = executives;
        _regulatory = regulatory;
        _riskScores = riskScores;
    }

    /// <summary>GET /api/casestudy/enron — Full Enron case study summary</summary>
    [HttpGet("enron")]
    public async Task<IActionResult> GetEnronCaseStudy()
    {
        var company    = await _companies.GetByTickerAsync("ENE");
        if (company is null) return NotFound("Enron data not found");

        var financials  = await _financials.GetByCompanyAsync(company.Id);
        var executives  = await _executives.GetByCompanyAsync(company.Id);
        var regulatory  = await _regulatory.GetByCompanyAsync(company.Id);
        var riskHistory = await _riskScores.GetHistoryAsync(company.Id);

        var firstHighAlert    = riskHistory.FirstOrDefault(r => r.RiskLevel == "HIGH");
        var firstCritical     = riskHistory.FirstOrDefault(r => r.RiskLevel == "CRITICAL");
        long totalInsiderSales = executives.Sum(e => e.TotalInsiderSalesUsd);

        return Ok(new
        {
            summary = new
            {
                company         = company.Name,
                collapse_date   = company.CollapseDate,
                investor_losses = company.TotalInvestorLossesUsd,
                total_subsidiaries = company.Subsidiaries.Count,
                auditor_tenure  = company.Auditor?.TenureYears
            },
            early_warning = new
            {
                first_high_alert    = firstHighAlert is null ? null : new {
                    period          = firstHighAlert.Period.Label,
                    score           = firstHighAlert.CompositeScore,
                    key_alerts      = firstHighAlert.TriggeredAlerts
                },
                first_critical_alert = firstCritical is null ? null : new {
                    period          = firstCritical.Period.Label,
                    score           = firstCritical.CompositeScore,
                    key_alerts      = firstCritical.TriggeredAlerts
                },
                years_before_collapse_first_flag = firstHighAlert is null ? 0
                    : 2001 - firstHighAlert.Period.Year,
                could_have_exited   = firstCritical is null ? "N/A"
                    : $"{2001 - firstCritical.Period.Year} year(s) before final collapse"
            },
            financial_deterioration = financials.Select(f => new {
                period      = f.Period.Label,
                z_score     = f.ComputedScores.AltmanZScore,
                z_zone      = f.ComputedScores.AltmanZone,
                m_score     = f.ComputedScores.BeneishMScore,
                manipulating = f.ComputedScores.BeneishManipulating,
                hidden_debt = f.BalanceSheet.OffBalanceSheetDebtUsd,
                operating_cf = f.CashFlow.OperatingCfUsd,
                red_flags   = f.RedFlags.Count
            }),
            executive_behavior = new
            {
                total_insider_sales_usd = totalInsiderSales,
                top_sellers = executives
                    .OrderByDescending(e => e.TotalInsiderSalesUsd)
                    .Select(e => new {
                        name  = e.Name,
                        role  = e.Role,
                        total_sold_usd = e.TotalInsiderSalesUsd,
                        criminal_outcome = e.CriminalOutcome
                    })
            },
            regulatory_timeline = regulatory
                .OrderBy(r => r.Date)
                .Select(r => new {
                    date     = r.Date,
                    event_   = r.EventType,
                    regulator = r.Regulator,
                    severity  = r.Severity,
                    outcome  = r.Outcome
                }),
            risk_score_timeline = riskHistory.Select(r => new {
                period    = r.Period.Label,
                score     = r.CompositeScore,
                level     = r.RiskLevel,
                alerts    = r.TriggeredAlerts.Count
            })
        });
    }
}
