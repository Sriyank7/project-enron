using MongoDB.Driver;
using EnronEarlyWarning.Data.Models;

namespace EnronEarlyWarning.Data;

// ─── MONGODB CONTEXT ────────────────────────────────────────────────────────
public class MongoDbContext
{
    private readonly IMongoDatabase _database;

    public MongoDbContext(string connectionString, string databaseName)
    {
        var client = new MongoClient(connectionString);
        _database = client.GetDatabase(databaseName);
    }

    public IMongoCollection<Company>         Companies         => _database.GetCollection<Company>("companies");
    public IMongoCollection<Financial>       Financials        => _database.GetCollection<Financial>("financials");
    public IMongoCollection<Executive>       Executives        => _database.GetCollection<Executive>("executives");
    public IMongoCollection<RegulatoryEvent> RegulatoryEvents  => _database.GetCollection<RegulatoryEvent>("regulatory_events");
    public IMongoCollection<RiskScore>       RiskScores        => _database.GetCollection<RiskScore>("risk_scores");
}

// ─── REPOSITORY INTERFACES ──────────────────────────────────────────────────
public interface ICompanyRepository
{
    Task<Company?>              GetByIdAsync(string id);
    Task<Company?>              GetByTickerAsync(string ticker);
    Task<List<Company>>         GetAllAsync();
    Task<List<Company>>         GetByStatusAsync(string status);
}

public interface IFinancialRepository
{
    Task<List<Financial>>  GetByCompanyAsync(string companyId);
    Task<Financial?>       GetByPeriodAsync(string companyId, int year, int quarter);
    Task<List<Financial>>  GetRedFlaggedAsync(string severity);
    Task<List<Financial>>  GetDistressZoneAsync();
    Task<List<Financial>>  GetManipulatingAsync();
}

public interface IExecutiveRepository
{
    Task<List<Executive>>  GetByCompanyAsync(string companyId);
    Task<Executive?>       GetByIdAsync(string id);
    Task<List<Executive>>  GetTopSellersAsync(int topN = 10);
    Task<List<InsiderTrade>> GetTradesBefore90DaysAsync(string companyId, string eventDate);
}

public interface IRegulatoryRepository
{
    Task<List<RegulatoryEvent>> GetByCompanyAsync(string companyId);
    Task<List<RegulatoryEvent>> GetBySeverityAsync(int minSeverity);
    Task<List<RegulatoryEvent>> GetByYearAsync(int year);
}

public interface IRiskScoreRepository
{
    Task<RiskScore?>        GetLatestAsync(string companyId);
    Task<List<RiskScore>>   GetHistoryAsync(string companyId);
    Task<List<RiskScore>>   GetWatchlistAsync();
    Task<List<RiskScore>>   GetCriticalAsync();
    Task                    UpsertAsync(RiskScore score);
}
