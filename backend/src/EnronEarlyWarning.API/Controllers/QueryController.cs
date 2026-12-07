using Microsoft.AspNetCore.Mvc;
using EnronEarlyWarning.Data;
using EnronEarlyWarning.Core.Engines;

namespace EnronEarlyWarning.API.Controllers;

[ApiController]
[Route("api/queries")]
public class QueryController : ControllerBase
{
    private readonly QueryService _queries;

    public QueryController(MongoDbContext ctx)
    {
        _queries = new QueryService(ctx);
    }

    /// <summary>Q01 — Revenue vs Cash Flow Divergence</summary>
    [HttpGet("q01/revenue-cf-divergence")]
    public async Task<IActionResult> Q01([FromQuery] string company = "Enron Corporation") =>
        Ok(await _queries.Q01_RevenueCashFlowDivergenceAsync(company));

    /// <summary>Q02 — Off-Balance-Sheet Hidden Debt Exposure</summary>
    [HttpGet("q02/hidden-debt")]
    public async Task<IActionResult> Q02([FromQuery] string company = "Enron Corporation") =>
        Ok(await _queries.Q02_HiddenDebtExposureAsync(company));

    /// <summary>Q03 — Altman Z-Score Trajectory 1996-2001</summary>
    [HttpGet("q03/zscore-trajectory")]
    public async Task<IActionResult> Q03([FromQuery] string company = "Enron Corporation") =>
        Ok(await _queries.Q03_ZScoreTrajectoryAsync(company));

    /// <summary>Q04 — Beneish M-Score Manipulation Detection</summary>
    [HttpGet("q04/mscore-manipulation")]
    public async Task<IActionResult> Q04([FromQuery] string company = "Enron Corporation") =>
        Ok(await _queries.Q04_MScoreManipulationAsync(company));

    /// <summary>Q06 — Red Flag Escalation Timeline</summary>
    [HttpGet("q06/red-flags")]
    public async Task<IActionResult> Q06([FromQuery] string company = "Enron Corporation") =>
        Ok(await _queries.Q06_RedFlagEscalationAsync(company));

    /// <summary>Q07 — Insider Selling Ranked by Executive</summary>
    [HttpGet("q07/insider-selling-ranked")]
    public async Task<IActionResult> Q07() =>
        Ok(await _queries.Q07_InsiderSellingRankedAsync());

    /// <summary>Q11 — Subsidiary Proliferation Rate</summary>
    [HttpGet("q11/subsidiary-proliferation")]
    public async Task<IActionResult> Q11([FromQuery] string ticker = "ENE") =>
        Ok(await _queries.Q11_SubsidiaryProliferationAsync(ticker));

    /// <summary>Q14 — Regulatory Event Escalation by Year</summary>
    [HttpGet("q14/regulatory-escalation")]
    public async Task<IActionResult> Q14() =>
        Ok(await _queries.Q14_RegulatoryEscalationAsync());

    /// <summary>Q16 — Composite Risk Score Timeline</summary>
    [HttpGet("q16/risk-score-timeline")]
    public async Task<IActionResult> Q16([FromQuery] string company = "Enron Corporation") =>
        Ok(await _queries.Q16_RiskScoreTimelineAsync(company));

    /// <summary>Q18 — Multi-Signal Convergence (all signals firing simultaneously)</summary>
    [HttpGet("q18/multi-signal-convergence")]
    public async Task<IActionResult> Q18([FromQuery] string company = "Enron Corporation") =>
        Ok(await _queries.Q18_MultiSignalConvergenceAsync(company));

    /// <summary>Run ALL queries and return combined results</summary>
    [HttpGet("all")]
    public async Task<IActionResult> RunAll(
        [FromQuery] string company = "Enron Corporation",
        [FromQuery] string ticker  = "ENE") =>
        Ok(await _queries.RunAllAsync(company, ticker));
}
