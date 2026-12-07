using MongoDB.Driver;
using MongoDB.Bson;
using EnronEarlyWarning.Data.Models;

namespace EnronEarlyWarning.Data.Repositories;

// ─── COMPANY REPOSITORY ──────────────────────────────────────────────────────
public class CompanyRepository : ICompanyRepository
{
    private readonly IMongoCollection<Company> _col;
    public CompanyRepository(MongoDbContext ctx) => _col = ctx.Companies;

    public async Task<Company?> GetByIdAsync(string id) =>
        await _col.Find(c => c.Id == id).FirstOrDefaultAsync();

    public async Task<Company?> GetByTickerAsync(string ticker) =>
        await _col.Find(c => c.Ticker == ticker.ToUpper()).FirstOrDefaultAsync();

    public async Task<List<Company>> GetAllAsync() =>
        await _col.Find(_ => true).ToListAsync();

    public async Task<List<Company>> GetByStatusAsync(string status) =>
        await _col.Find(c => c.Status == status).ToListAsync();
}

// ─── FINANCIAL REPOSITORY ────────────────────────────────────────────────────
public class FinancialRepository : IFinancialRepository
{
    private readonly IMongoCollection<Financial> _col;
    public FinancialRepository(MongoDbContext ctx) => _col = ctx.Financials;

    public async Task<List<Financial>> GetByCompanyAsync(string companyId) =>
        await _col.Find(f => f.CompanyId == companyId)
                  .SortBy(f => f.Period.Year).ThenBy(f => f.Period.Quarter)
                  .ToListAsync();

    public async Task<Financial?> GetByPeriodAsync(string companyId, int year, int quarter) =>
        await _col.Find(f => f.CompanyId == companyId &&
                             f.Period.Year == year &&
                             f.Period.Quarter == quarter)
                  .FirstOrDefaultAsync();

    public async Task<List<Financial>> GetRedFlaggedAsync(string severity)
    {
        var filter = Builders<Financial>.Filter.ElemMatch(
            f => f.RedFlags,
            rf => rf.Severity == severity
        );
        return await _col.Find(filter)
                         .SortByDescending(f => f.Period.Year)
                         .ToListAsync();
    }

    public async Task<List<Financial>> GetDistressZoneAsync() =>
        await _col.Find(f => f.ComputedScores.AltmanZone == "DISTRESS")
                  .SortBy(f => f.ComputedScores.AltmanZScore)
                  .ToListAsync();

    public async Task<List<Financial>> GetManipulatingAsync() =>
        await _col.Find(f => f.ComputedScores.BeneishManipulating == true)
                  .SortByDescending(f => f.ComputedScores.BeneishMScore)
                  .ToListAsync();
}

// ─── EXECUTIVE REPOSITORY ────────────────────────────────────────────────────
public class ExecutiveRepository : IExecutiveRepository
{
    private readonly IMongoCollection<Executive> _col;
    public ExecutiveRepository(MongoDbContext ctx) => _col = ctx.Executives;

    public async Task<List<Executive>> GetByCompanyAsync(string companyId) =>
        await _col.Find(e => e.CompanyId == companyId)
                  .SortByDescending(e => e.TotalInsiderSalesUsd)
                  .ToListAsync();

    public async Task<Executive?> GetByIdAsync(string id) =>
        await _col.Find(e => e.Id == id).FirstOrDefaultAsync();

    public async Task<List<Executive>> GetTopSellersAsync(int topN = 10) =>
        await _col.Find(_ => true)
                  .SortByDescending(e => e.TotalInsiderSalesUsd)
                  .Limit(topN)
                  .ToListAsync();

    public async Task<List<InsiderTrade>> GetTradesBefore90DaysAsync(string companyId, string eventDate)
    {
        // Return all SELL trades where days_before_collapse is within 90-day window
        var executives = await GetByCompanyAsync(companyId);
        return executives
            .SelectMany(e => e.InsiderTrades)
            .Where(t => t.Type == "SELL" && t.DaysBeforeCollapse <= 90)
            .OrderBy(t => t.DaysBeforeCollapse)
            .ToList();
    }
}

// ─── REGULATORY REPOSITORY ───────────────────────────────────────────────────
public class RegulatoryRepository : IRegulatoryRepository
{
    private readonly IMongoCollection<RegulatoryEvent> _col;
    public RegulatoryRepository(MongoDbContext ctx) => _col = ctx.RegulatoryEvents;

    public async Task<List<RegulatoryEvent>> GetByCompanyAsync(string companyId) =>
        await _col.Find(r => r.CompanyId == companyId)
                  .SortByDescending(r => r.Severity)
                  .ToListAsync();

    public async Task<List<RegulatoryEvent>> GetBySeverityAsync(int minSeverity) =>
        await _col.Find(r => r.Severity >= minSeverity)
                  .SortByDescending(r => r.Severity)
                  .ToListAsync();

    public async Task<List<RegulatoryEvent>> GetByYearAsync(int year)
    {
        // Filter by year prefix in date string
        var filter = Builders<RegulatoryEvent>.Filter.Regex(
            r => r.Date, new BsonRegularExpression($"^{year}")
        );
        return await _col.Find(filter).SortByDescending(r => r.Severity).ToListAsync();
    }
}

// ─── RISK SCORE REPOSITORY ───────────────────────────────────────────────────
public class RiskScoreRepository : IRiskScoreRepository
{
    private readonly IMongoCollection<RiskScore> _col;
    public RiskScoreRepository(MongoDbContext ctx) => _col = ctx.RiskScores;

    public async Task<RiskScore?> GetLatestAsync(string companyId) =>
        await _col.Find(r => r.CompanyId == companyId)
                  .SortByDescending(r => r.Period.Year)
                  .ThenByDescending(r => r.Period.Quarter)
                  .FirstOrDefaultAsync();

    public async Task<List<RiskScore>> GetHistoryAsync(string companyId) =>
        await _col.Find(r => r.CompanyId == companyId)
                  .SortBy(r => r.Period.Year).ThenBy(r => r.Period.Quarter)
                  .ToListAsync();

    public async Task<List<RiskScore>> GetWatchlistAsync() =>
        await _col.Find(r => r.RiskLevel == "HIGH" || r.RiskLevel == "CRITICAL")
                  .SortByDescending(r => r.CompositeScore)
                  .ToListAsync();

    public async Task<List<RiskScore>> GetCriticalAsync() =>
        await _col.Find(r => r.RiskLevel == "CRITICAL")
                  .SortByDescending(r => r.CompositeScore)
                  .ToListAsync();

    public async Task UpsertAsync(RiskScore score)
    {
        var filter = Builders<RiskScore>.Filter.And(
            Builders<RiskScore>.Filter.Eq(r => r.CompanyId, score.CompanyId),
            Builders<RiskScore>.Filter.Eq(r => r.Period.Year, score.Period.Year),
            Builders<RiskScore>.Filter.Eq(r => r.Period.Quarter, score.Period.Quarter)
        );
        var options = new ReplaceOptions { IsUpsert = true };
        await _col.ReplaceOneAsync(filter, score, options);
    }
}
