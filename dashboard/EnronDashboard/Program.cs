// Validated-results dashboard. Serves wwwroot/index.html and two JSON files from ./data:
//   results.json  - produced by validation/ModelExport (every number on screen comes from here)
//   evidence.json - numbers copied from docs/RESEARCH.md for things ModelExport does not recompute
// There is no demo or fallback data: if results.json is missing the page says so.
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

string DataPath(string file) => Path.Combine(app.Environment.ContentRootPath, "data", file);

IResult ServeJson(string file, string hint) =>
    File.Exists(DataPath(file))
        ? Results.File(DataPath(file), "application/json")
        : Results.Problem(title: $"{file} not found", detail: hint, statusCode: 404);

app.MapGet("/api/results", () => ServeJson("results.json", "Run validation/ModelExport (dotnet run) first; it writes dashboard/EnronDashboard/data/results.json."));
app.MapGet("/api/evidence", () => ServeJson("evidence.json", "data/evidence.json is missing from the repo."));

app.Run("http://localhost:5100");
