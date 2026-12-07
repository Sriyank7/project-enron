using EnronEarlyWarning.Data;
using EnronEarlyWarning.Data.Repositories;

var builder = WebApplication.CreateBuilder(args);

// ─── CONFIGURATION ────────────────────────────────────────────────────────
var mongoConnectionString = builder.Configuration["MongoDB:ConnectionString"]
    ?? "mongodb://localhost:27017";
var mongoDatabaseName = builder.Configuration["MongoDB:DatabaseName"]
    ?? "enron_early_warning";

// ─── SERVICES ─────────────────────────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new()
    {
        Title       = "Project Enron — Early Warning API",
        Version     = "v1",
        Description = "Corporate Collapse Early Warning System — MongoDB + C# .NET\n\n" +
                      "Detects financial distress and governance failure using:\n" +
                      "• Altman Z-Score (bankruptcy prediction)\n" +
                      "• Beneish M-Score (earnings manipulation detection)\n" +
                      "• Executive Behavior Analysis\n\n" +
                      "Validated against the Enron Corporation collapse (2001)."
    });
});

// ─── CORS (for dashboard) ─────────────────────────────────────────────────
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader());
});

// ─── MONGODB CONTEXT + REPOSITORIES ──────────────────────────────────────
builder.Services.AddSingleton(_ => new MongoDbContext(mongoConnectionString, mongoDatabaseName));
builder.Services.AddScoped<ICompanyRepository,    CompanyRepository>();
builder.Services.AddScoped<IFinancialRepository,  FinancialRepository>();
builder.Services.AddScoped<IExecutiveRepository,  ExecutiveRepository>();
builder.Services.AddScoped<IRegulatoryRepository, RegulatoryRepository>();
builder.Services.AddScoped<IRiskScoreRepository,  RiskScoreRepository>();

// ─── BUILD ────────────────────────────────────────────────────────────────
var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Enron Early Warning API v1");
    c.RoutePrefix = string.Empty;  // Swagger UI at root
    c.DocumentTitle = "Project Enron API";
});

app.UseStaticFiles();  // ← serves wwwroot/dashboard.html at /dashboard.html

app.UseCors();
app.UseAuthorization();
app.MapControllers();

// ─── STARTUP BANNER ───────────────────────────────────────────────────────
Console.WriteLine("");
Console.WriteLine("╔══════════════════════════════════════════════════════════╗");
Console.WriteLine("║     PROJECT ENRON — Early Warning System                 ║");
Console.WriteLine("║     Corporate Collapse Intelligence Platform              ║");
Console.WriteLine("╠══════════════════════════════════════════════════════════╣");
Console.WriteLine($"║  MongoDB:    {mongoConnectionString,-42} ║");
Console.WriteLine($"║  Database:   {mongoDatabaseName,-42} ║");
Console.WriteLine("║  Swagger UI: http://localhost:5000                        ║");
Console.WriteLine("║  Dashboard:  http://localhost:5000/dashboard.html         ║");
Console.WriteLine("╚══════════════════════════════════════════════════════════╝");
Console.WriteLine("");

app.Run();
