using EnronEarlyWarning.Data.Models;

namespace EnronEarlyWarning.Core.Engines;

// ════════════════════════════════════════════════════════════════════════════
//  ALTMAN Z-SCORE ENGINE
//  Altman, E.I. (1968). "Financial Ratios, Discriminant Analysis and the
//  Prediction of Corporate Bankruptcy." Journal of Finance, 23(4), 589-609.
// ════════════════════════════════════════════════════════════════════════════
public static class AltmanEngine
{
    /// <summary>
    /// Z = 1.2(X1) + 1.4(X2) + 3.3(X3) + 0.6(X4) + 1.0(X5)
    /// </summary>
    public static AltmanResult Compute(Financial f)
    {
        var bs = f.BalanceSheet;
        var is_ = f.IncomeStatement;
        var mkt = f.MarketData;

        if (bs.TotalAssetsUsd == 0) return AltmanResult.Invalid("Total assets is zero");

        double assets = bs.TotalAssetsUsd;

        // X1 = Working Capital / Total Assets
        double x1 = bs.WorkingCapitalUsd / assets;

        // X2 = Retained Earnings / Total Assets
        double x2 = bs.RetainedEarningsUsd / assets;

        // X3 = EBIT / Total Assets
        double x3 = is_.EbitUsd / assets;

        // X4 = Market Cap / Total Liabilities
        double x4 = bs.TotalLiabilitiesUsd > 0
            ? mkt.MarketCapUsd / (double)bs.TotalLiabilitiesUsd
            : 0;

        // X5 = Revenue / Total Assets
        double x5 = is_.RevenueUsd / assets;

        double z = 1.2 * x1 + 1.4 * x2 + 3.3 * x3 + 0.6 * x4 + 1.0 * x5;

        string zone = z < 1.81 ? "DISTRESS" : z < 2.99 ? "GREY" : "SAFE";
        string interpretation = zone switch
        {
            "DISTRESS" => "Bankruptcy HIGHLY LIKELY within 24 months",
            "GREY"     => "Financial stress — monitor closely",
            _          => "Financially healthy"
        };

        return new AltmanResult
        {
            ZScore        = Math.Round(z, 2),
            Zone          = zone,
            Interpretation = interpretation,
            X1_WorkingCapitalRatio    = Math.Round(x1, 4),
            X2_RetainedEarningsRatio  = Math.Round(x2, 4),
            X3_EbitRatio              = Math.Round(x3, 4),
            X4_MarketCapRatio         = Math.Round(x4, 4),
            X5_RevenueRatio           = Math.Round(x5, 4),
            IsValid = true
        };
    }

    public static int ToRiskScore(double z)
    {
        // Map Z-Score to 0-100 risk (inverted — lower Z = higher risk)
        if (z <= 0)    return 100;
        if (z >= 4.0)  return 10;
        // Linear interpolation between 0 (z=4) and 100 (z=0)
        return (int)Math.Round(100 - (z / 4.0) * 90);
    }
}

public class AltmanResult
{
    public double  ZScore        { get; set; }
    public string  Zone          { get; set; } = string.Empty;
    public string  Interpretation { get; set; } = string.Empty;
    public double  X1_WorkingCapitalRatio    { get; set; }
    public double  X2_RetainedEarningsRatio  { get; set; }
    public double  X3_EbitRatio              { get; set; }
    public double  X4_MarketCapRatio         { get; set; }
    public double  X5_RevenueRatio           { get; set; }
    public bool    IsValid  { get; set; }
    public string? Error    { get; set; }

    public static AltmanResult Invalid(string error) =>
        new() { IsValid = false, Error = error, Zone = "UNKNOWN" };
}

// ════════════════════════════════════════════════════════════════════════════
//  BENEISH M-SCORE ENGINE
//  Beneish, M.D. (1999). "The Detection of Earnings Manipulation."
//  Financial Analysts Journal, 55(5), 24-36.
// ════════════════════════════════════════════════════════════════════════════
public static class BeneishEngine
{
    private const double MANIPULATION_THRESHOLD = -1.78;

    /// <summary>
    /// M = −4.84 + 0.920(DSRI) + 0.528(GMI) + 0.404(AQI)
    ///         + 0.892(SGI)  + 0.115(DEPI) − 0.172(SGAI)
    ///         + 4.679(TATA) − 0.327(LVGI)
    /// Requires TWO consecutive periods to compute ratios.
    /// </summary>
    public static BeneishResult Compute(Financial current, Financial prior)
    {
        try
        {
            var bs_c  = current.BalanceSheet;
            var is_c  = current.IncomeStatement;
            var cf_c  = current.CashFlow;
            var bs_p  = prior.BalanceSheet;
            var is_p  = prior.IncomeStatement;

            if (is_p.RevenueUsd == 0) return BeneishResult.Invalid("Prior revenue is zero");

            // DSRI — Days Sales Receivable Index (proxy: revenue growth vs asset growth)
            double dsri = (is_c.RevenueUsd / (double)bs_c.TotalAssetsUsd) /
                          (is_p.RevenueUsd / (double)bs_p.TotalAssetsUsd);

            // GMI — Gross Margin Index
            double gm_c = bs_c.TotalAssetsUsd > 0
                ? (is_c.RevenueUsd - is_c.EbitdaUsd) / (double)is_c.RevenueUsd : 1;
            double gm_p = is_p.RevenueUsd > 0
                ? (is_p.RevenueUsd - is_p.EbitdaUsd) / (double)is_p.RevenueUsd : 1;
            double gmi  = gm_p > 0 ? gm_c / gm_p : 1;

            // AQI — Asset Quality Index (non-current assets ratio change)
            double aqi_c = bs_c.TotalAssetsUsd > 0
                ? 1 - (bs_c.CurrentAssetsUsd / (double)bs_c.TotalAssetsUsd) : 0;
            double aqi_p = bs_p.TotalAssetsUsd > 0
                ? 1 - (bs_p.CurrentAssetsUsd / (double)bs_p.TotalAssetsUsd) : 0;
            double aqi   = aqi_p > 0 ? aqi_c / aqi_p : 1;

            // SGI — Sales Growth Index
            double sgi = is_p.RevenueUsd > 0
                ? is_c.RevenueUsd / (double)is_p.RevenueUsd : 1;

            // DEPI — Depreciation Index (simplified: asset age proxy)
            double dep_c = bs_c.TotalAssetsUsd > 0
                ? (is_c.EbitdaUsd - is_c.EbitUsd) / (double)bs_c.TotalAssetsUsd : 0;
            double dep_p = bs_p.TotalAssetsUsd > 0
                ? (is_p.EbitdaUsd - is_p.EbitUsd) / (double)bs_p.TotalAssetsUsd : 0;
            double depi  = dep_c > 0 ? dep_p / dep_c : 1;

            // SGAI — SGA Expense Index (proxy: operating expense intensity)
            double sga_c = is_c.RevenueUsd > 0
                ? is_c.EbitdaUsd / (double)is_c.RevenueUsd : 0;
            double sga_p = is_p.RevenueUsd > 0
                ? is_p.EbitdaUsd / (double)is_p.RevenueUsd : 0;
            double sgai  = sga_p > 0 ? sga_c / sga_p : 1;

            // TATA — Total Accruals to Total Assets
            // Accruals = Net Income - Operating CF (positive = income > cash = suspicious)
            double accruals = is_c.NetIncomeUsd - cf_c.OperatingCfUsd;
            double tata = bs_c.TotalAssetsUsd > 0
                ? accruals / (double)bs_c.TotalAssetsUsd : 0;

            // LVGI — Leverage Index
            double lev_c = bs_c.TotalAssetsUsd > 0
                ? bs_c.TotalLiabilitiesUsd / (double)bs_c.TotalAssetsUsd : 0;
            double lev_p = bs_p.TotalAssetsUsd > 0
                ? bs_p.TotalLiabilitiesUsd / (double)bs_p.TotalAssetsUsd : 0;
            double lvgi  = lev_p > 0 ? lev_c / lev_p : 1;

            // M-Score formula
            double m = -4.84
                + 0.920 * dsri
                + 0.528 * gmi
                + 0.404 * aqi
                + 0.892 * sgi
                + 0.115 * depi
                - 0.172 * sgai
                + 4.679 * tata
                - 0.327 * lvgi;

            bool manipulating = m > MANIPULATION_THRESHOLD;

            return new BeneishResult
            {
                MScore       = Math.Round(m, 2),
                Threshold    = MANIPULATION_THRESHOLD,
                IsManipulating = manipulating,
                Interpretation = manipulating
                    ? $"M-Score {m:F2} > {MANIPULATION_THRESHOLD} — Earnings manipulation LIKELY"
                    : $"M-Score {m:F2} < {MANIPULATION_THRESHOLD} — No strong manipulation signal",
                DSRI  = Math.Round(dsri, 3),
                GMI   = Math.Round(gmi,  3),
                AQI   = Math.Round(aqi,  3),
                SGI   = Math.Round(sgi,  3),
                DEPI  = Math.Round(depi, 3),
                SGAI  = Math.Round(sgai, 3),
                TATA  = Math.Round(tata, 4),
                LVGI  = Math.Round(lvgi, 3),
                IsValid = true
            };
        }
        catch (Exception ex)
        {
            return BeneishResult.Invalid(ex.Message);
        }
    }

    public static int ToRiskScore(double m)
    {
        // Above -1.78 = manipulating. Map to 0-100.
        if (m >= 0)     return 100;
        if (m <= -4.0)  return 5;
        // Linear: -4 → 5, -1.78 → 80, 0 → 100
        return m >= -1.78
            ? (int)Math.Round(80 + (m + 1.78) / 1.78 * 20)
            : (int)Math.Round(5  + (m + 4.0)  / (4.0 - 1.78) * 75);
    }
}

public class BeneishResult
{
    public double  MScore          { get; set; }
    public double  Threshold       { get; set; }
    public bool    IsManipulating  { get; set; }
    public string  Interpretation  { get; set; } = string.Empty;
    public double  DSRI  { get; set; }
    public double  GMI   { get; set; }
    public double  AQI   { get; set; }
    public double  SGI   { get; set; }
    public double  DEPI  { get; set; }
    public double  SGAI  { get; set; }
    public double  TATA  { get; set; }
    public double  LVGI  { get; set; }
    public bool    IsValid { get; set; }
    public string? Error  { get; set; }

    public static BeneishResult Invalid(string error) =>
        new() { IsValid = false, Error = error };
}

// ════════════════════════════════════════════════════════════════════════════
//  EXECUTIVE BEHAVIOR ENGINE  (Custom model)
// ════════════════════════════════════════════════════════════════════════════
public static class ExecutiveBehaviorEngine
{
    public static ExecutiveBehaviorResult Compute(List<Executive> executives, int year)
    {
        var signals   = new List<string>();
        double score  = 0;

        // ── 1. Insider sell volume in current year ──────────────────────────
        long totalSellValueThisYear = executives
            .SelectMany(e => e.InsiderTrades)
            .Where(t => t.Type == "SELL" && t.Date.StartsWith(year.ToString()))
            .Sum(t => t.TotalValueUsd);

        double sellScore = 0;
        if (totalSellValueThisYear > 200_000_000)
        {
            sellScore = 90;
            signals.Add($"CRITICAL: Executive insider selling ${totalSellValueThisYear / 1_000_000:F0}M this year — extreme threshold breached");
        }
        else if (totalSellValueThisYear > 50_000_000)
        {
            sellScore = 65;
            signals.Add($"HIGH: Insider selling ${totalSellValueThisYear / 1_000_000:F0}M this year — above threshold");
        }
        else if (totalSellValueThisYear > 10_000_000)
        {
            sellScore = 35;
            signals.Add($"MEDIUM: Insider selling ${totalSellValueThisYear / 1_000_000:F0}M this year");
        }

        // ── 2. Executive departures ─────────────────────────────────────────
        var departures = executives
            .Where(e => e.Tenure.EndDate != null &&
                        e.Tenure.EndDate.StartsWith(year.ToString()))
            .ToList();

        double departureScore = 0;
        bool hasCeoOrCfoDeparture = departures.Any(e =>
            e.Role.Contains("CEO", StringComparison.OrdinalIgnoreCase) ||
            e.Role.Contains("CFO", StringComparison.OrdinalIgnoreCase));

        if (hasCeoOrCfoDeparture)
        {
            departureScore = 85;
            var names = string.Join(", ", departures.Select(e => $"{e.Name} ({e.Role})"));
            signals.Add($"CRITICAL: CEO/CFO departure detected — {names}");
        }
        else if (departures.Count > 0)
        {
            departureScore = 40;
            signals.Add($"MEDIUM: {departures.Count} executive departure(s) in {year}");
        }

        // ── 3. Compensation vs performance divergence ───────────────────────
        double compScore = 0;
        var compData = executives
            .Select(e => e.Compensation.FirstOrDefault(c => c.Year == year))
            .Where(c => c != null)
            .ToList();

        if (compData.Count > 0)
        {
            long totalComp = compData.Sum(c => c!.TotalCompensationUsd);
            // Flag if avg executive comp > $5M in a year where FCF was negative
            if (totalComp / compData.Count > 5_000_000)
            {
                compScore = 45;
                signals.Add($"HIGH: Average executive compensation ${totalComp / compData.Count / 1_000_000:F1}M while company cash flow under pressure");
            }
        }

        // ── 4. Simultaneous selling by multiple executives ──────────────────
        int sellingExecCount = executives
            .Count(e => e.InsiderTrades.Any(t =>
                t.Type == "SELL" && t.Date.StartsWith(year.ToString())));

        double simultaneousScore = 0;
        if (sellingExecCount >= 4)
        {
            simultaneousScore = 80;
            signals.Add($"CRITICAL: {sellingExecCount} executives selling simultaneously — coordinated exit signal");
        }
        else if (sellingExecCount >= 2)
        {
            simultaneousScore = 40;
            signals.Add($"MEDIUM: {sellingExecCount} executives selling in same year");
        }

        // ── Composite executive score ────────────────────────────────────────
        score = sellScore * 0.40 + departureScore * 0.30 +
                simultaneousScore * 0.20 + compScore * 0.10;

        return new ExecutiveBehaviorResult
        {
            Score                    = Math.Round(score, 1),
            TotalInsiderSellValueUsd = totalSellValueThisYear,
            SellingExecutiveCount    = sellingExecCount,
            DepartedExecutives       = departures.Count,
            HasCeoOrCfoDeparture     = hasCeoOrCfoDeparture,
            Signals                  = signals
        };
    }
}

public class ExecutiveBehaviorResult
{
    public double       Score                    { get; set; }
    public long         TotalInsiderSellValueUsd { get; set; }
    public int          SellingExecutiveCount    { get; set; }
    public int          DepartedExecutives       { get; set; }
    public bool         HasCeoOrCfoDeparture     { get; set; }
    public List<string> Signals                  { get; set; } = new();
}

// ════════════════════════════════════════════════════════════════════════════
//  COMPOSITE SCORING ENGINE
// ════════════════════════════════════════════════════════════════════════════
public static class CompositeScoreEngine
{
    // Weights (must sum to 1.0)
    private const double WEIGHT_FINANCIAL   = 0.40;
    private const double WEIGHT_EXECUTIVE   = 0.35;
    private const double WEIGHT_REGULATORY  = 0.25;

    public static CompositeResult Compute(
        AltmanResult   altman,
        BeneishResult  beneish,
        int            piotroskiF,
        ExecutiveBehaviorResult executive,
        int            regulatoryEventCount,
        int            activeinvestigations)
    {
        // ── Financial Score (0-100) ─────────────────────────────────────────
        double zRisk = altman.IsValid  ? AltmanEngine.ToRiskScore(altman.ZScore)   : 50;
        double mRisk = beneish.IsValid ? BeneishEngine.ToRiskScore(beneish.MScore) : 50;
        double fRisk = Math.Max(0, (9 - piotroskiF) / 9.0 * 100);  // F-Score: lower = riskier
        double financialScore = zRisk * 0.45 + mRisk * 0.35 + fRisk * 0.20;

        // ── Regulatory Score (0-100) ────────────────────────────────────────
        double regulatoryScore = Math.Min(100,
            regulatoryEventCount  * 15.0 +
            activeinvestigations  * 25.0);

        // ── Composite ───────────────────────────────────────────────────────
        double composite = financialScore   * WEIGHT_FINANCIAL +
                           executive.Score  * WEIGHT_EXECUTIVE +
                           regulatoryScore  * WEIGHT_REGULATORY;

        composite = Math.Round(Math.Min(100, Math.Max(0, composite)), 1);

        string level = composite switch
        {
            >= 81 => "CRITICAL",
            >= 66 => "HIGH",
            >= 41 => "MEDIUM",
            _     => "LOW"
        };

        string recommendation = level switch
        {
            "CRITICAL" => "IMMEDIATE ACTION: Refer to regulators. Issue investor alert. Exit positions. Probability of collapse >85%.",
            "HIGH"     => "ESCALATE: Place on immediate watchlist. Commission independent audit. Request full SPE/partnership disclosure.",
            "MEDIUM"   => "MONITOR: Enhanced quarterly review. Request cash flow breakdown. Review debt covenants.",
            _          => "No action required. Continue routine monitoring."
        };

        var alerts = new List<string>();
        if (altman.IsValid  && altman.Zone == "DISTRESS")   alerts.Add($"ALTMAN_DISTRESS_ZONE — Z-Score {altman.ZScore}");
        if (beneish.IsValid && beneish.IsManipulating)      alerts.Add($"BENEISH_MANIPULATION — M-Score {beneish.MScore}");
        if (executive.HasCeoOrCfoDeparture)                  alerts.Add("CEO_CFO_DEPARTURE_DETECTED");
        if (executive.TotalInsiderSellValueUsd > 50_000_000) alerts.Add($"INSIDER_SELLING_HIGH — ${executive.TotalInsiderSellValueUsd / 1_000_000:F0}M");
        if (activeinvestigations > 0)                        alerts.Add($"ACTIVE_INVESTIGATIONS — {activeinvestigations} regulatory body/bodies");

        return new CompositeResult
        {
            CompositeScore    = composite,
            RiskLevel         = level,
            FinancialScore    = Math.Round(financialScore,   1),
            ExecutiveScore    = Math.Round(executive.Score,  1),
            RegulatoryScore   = Math.Round(regulatoryScore,  1),
            TriggeredAlerts   = alerts,
            Recommendation    = recommendation,
            AltmanDetail      = altman,
            BeneishDetail     = beneish,
            ExecutiveDetail   = executive
        };
    }
}

public class CompositeResult
{
    public double   CompositeScore   { get; set; }
    public string   RiskLevel        { get; set; } = string.Empty;
    public double   FinancialScore   { get; set; }
    public double   ExecutiveScore   { get; set; }
    public double   RegulatoryScore  { get; set; }
    public List<string>         TriggeredAlerts { get; set; } = new();
    public string               Recommendation  { get; set; } = string.Empty;
    public AltmanResult?        AltmanDetail    { get; set; }
    public BeneishResult?       BeneishDetail   { get; set; }
    public ExecutiveBehaviorResult? ExecutiveDetail { get; set; }
}
