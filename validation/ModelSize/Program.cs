using System.Globalization;
using System.Text.Json;

// Size-only baseline. ModelTail showed that labelled fraud rises with firm size (0.22% in the smallest third of
// firms, 0.93% in the largest) and that the model's top tier is full of large firms. So the model must be compared with
// a rule that uses NOTHING but size: rank firms by total assets (or by sales), largest first, inside each test year.
//
// Same test years, same firm-level bootstrap draws as ModelExport (seed 7). The program checks that its resamples
// line up with the ones stored in results.json (same weighted fraud counts), then computes PAIRED differences
// between each model and each size rule. No training, no scores to fit: only ranking by one raw column.
//
// Reading rule, fixed in advance: a model is shown to add value beyond size at a given cutoff only if its paired
// 95% interval against the size rule lies entirely above zero there. Intervals that include zero mean
// "no demonstrated gain over ranking by size alone".
const string CsvPath = @"C:\Users\SRIya\Documents\EnronData\data_FraudDetection_JAR2020.csv";
const string ResultsPath = @"C:\Users\SRIya\Documents\ProjectEnron\dashboard\EnronDashboard\data\results.json";
const int Boot = 1000, BootSeed = 7, Y0 = 2003, Y1 = 2014;

string[] raw = { "act", "ap", "at", "ceq", "che", "cogs", "csho", "dlc", "dltis", "dltt", "dp", "ib", "invt", "ivao", "ivst", "lct", "lt", "ni", "ppegt", "pstk", "re", "rect", "sale", "sstk", "txp", "txt", "xint", "prcc_f" };
int atPos = Array.IndexOf(raw, "at"), salePos = Array.IndexOf(raw, "sale");

var lines = File.ReadAllLines(CsvPath);
var header = lines[0].Split(',');
int Idx(string n) => Array.IndexOf(header, n);
int iYear = Idx("fyear"), iGv = Idx("gvkey"), iLab = Idx("misstate");
int[] iRaw = raw.Select(Idx).ToArray();
static float P(string s) => s.Length == 0 ? float.NaN : float.Parse(s, CultureInfo.InvariantCulture);

var rows = new List<Obs>();
for (int r = 1; r < lines.Length; r++)
{
    if (lines[r].Length == 0) continue;
    var f = lines[r].Split(',');
    rows.Add(new Obs(int.Parse(f[iYear], CultureInfo.InvariantCulture), int.Parse(f[iGv], CultureInfo.InvariantCulture), (int)P(f[iLab]), iRaw.Select(i => P(f[i])).ToArray()));
}
Console.WriteLine($"Rows: {rows.Count}, frauds: {rows.Count(o => o.Label == 1)}");

// ---------- stored model results ----------
using var doc = JsonDocument.Parse(File.ReadAllText(ResultsPath));
var root = doc.RootElement;
double[] bootQs = root.GetProperty("bootQs").EnumerateArray().Select(e => e.GetDouble()).ToArray();
double[] qs = root.GetProperty("qs").EnumerateArray().Select(e => e.GetDouble()).ToArray();
int[] bootFr = root.GetProperty("boot").GetProperty("fr").EnumerateArray().Select(e => e.GetInt32()).ToArray();
int totalFrauds = root.GetProperty("meta").GetProperty("frauds").GetInt32();
var modelBoot = new Dictionary<string, int[][]>();
var modelPoint = new Dictionary<string, double[]>();
foreach (var m in root.GetProperty("models").EnumerateArray())
{
    var id = m.GetProperty("id").GetString()!;
    modelBoot[id] = m.GetProperty("bootHits").EnumerateArray().Select(rw => rw.EnumerateArray().Select(e => e.GetInt32()).ToArray()).ToArray();
    var pt = new double[bootQs.Length];
    foreach (var yp in m.GetProperty("curves").EnumerateObject())
    {
        var arr = yp.Value.EnumerateArray().Select(e => e.GetInt32()).ToArray();
        for (int a = 0; a < bootQs.Length; a++) pt[a] += arr[Array.IndexOf(qs, bootQs[a])];
    }
    modelPoint[id] = pt;
}

// ---------- size rankings (largest first; missing last; ties keep file order) ----------
var sizeNames = new[] { "assets", "sales" };
var sizeScore = new Dictionary<string, double[]>();
foreach (var (nm, pos) in new[] { ("assets", atPos), ("sales", salePos) })
{
    var s = new double[rows.Count];
    for (int i = 0; i < rows.Count; i++) s[i] = float.IsNaN(rows[i].Raw[pos]) ? double.NegativeInfinity : rows[i].Raw[pos];
    sizeScore[nm] = s;
}
var years = Enumerable.Range(Y0, Y1 - Y0 + 1).ToArray();
var orders = new Dictionary<string, Dictionary<int, int[]>>();
foreach (var nm in sizeNames)
{
    orders[nm] = new Dictionary<int, int[]>();
    foreach (var y in years)
        orders[nm][y] = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year == y).OrderByDescending(i => sizeScore[nm][i]).ToArray();
}

// ---------- same firm bootstrap as ModelExport ----------
var gcode = new int[rows.Count];
var gmap = new Dictionary<int, int>();
for (int i = 0; i < rows.Count; i++)
{
    if (rows[i].Year < Y0 || rows[i].Year > Y1) continue;
    if (!gmap.TryGetValue(rows[i].Gv, out var c)) { c = gmap.Count; gmap[rows[i].Gv] = c; }
    gcode[i] = c;
}
int G = gmap.Count;
var rng = new Random(BootSeed);
var sizeBoot = sizeNames.ToDictionary(n => n, n => new double[Boot][]);
bool aligned = true;
for (int b = 0; b < Boot; b++)
{
    var cnt = new int[G];
    for (int g = 0; g < G; g++) cnt[rng.Next(G)]++;
    var w = new double[rows.Count];
    for (int i = 0; i < rows.Count; i++)
        if (rows[i].Year >= Y0 && rows[i].Year <= Y1) w[i] = cnt[gcode[i]];
    foreach (var nm in sizeNames)
    {
        var (h, fr) = WeightedHits(orders[nm], rows, w, bootQs);
        sizeBoot[nm][b] = h;
        if ((int)Math.Round(fr) != bootFr[b]) aligned = false;
    }
}
Console.WriteLine($"Resamples line up with results.json (same weighted fraud counts in all {Boot}): {aligned}");
if (!aligned) Console.WriteLine("WARNING: resamples differ from ModelExport. Paired differences below are NOT valid.");

// ---------- point estimates ----------
double[] showQ = { 1, 5, 10, 20, 30, 50 };
int[] qi = showQ.Select(q => Array.IndexOf(bootQs, q)).ToArray();
var ones = new double[rows.Count];
Array.Fill(ones, 1.0);
Console.WriteLine();
Console.WriteLine($"=== Share of the {totalFrauds} labelled frauds caught in the top q% of firms each year (point estimates, 2003-2014) ===");
Console.WriteLine("rule".PadRight(22) + string.Join("", showQ.Select(q => $"top {q}%".PadLeft(10))));
foreach (var nm in sizeNames)
{
    var (h, _) = WeightedHits(orders[nm], rows, ones, bootQs);
    Console.WriteLine(($"largest {nm} first").PadRight(22) + string.Join("", qi.Select(i => $"{100 * h[i] / totalFrauds:F1}%".PadLeft(10))));
}
foreach (var id in new[] { "logit14", "lgbmB" })
    Console.WriteLine(id.PadRight(22) + string.Join("", qi.Select(i => $"{100 * modelPoint[id][i] / totalFrauds:F1}%".PadLeft(10))));
Console.WriteLine("random picking".PadRight(22) + string.Join("", showQ.Select(q => $"{q:F1}%".PadLeft(10))));

// ---------- paired differences: model minus size rule, in percentage points of frauds caught ----------
Console.WriteLine();
Console.WriteLine("=== Paired differences (model minus size rule), percentage points of frauds caught: 95% interval [share of resamples where the model is better] ===");
foreach (var id in new[] { "logit14", "lgbmB" })
    foreach (var nm in sizeNames)
    {
        Console.WriteLine($"{id} minus largest-{nm}-first:");
        for (int k = 0; k < showQ.Length; k++)
        {
            var d = new double[Boot];
            for (int b = 0; b < Boot; b++) d[b] = 100.0 * (modelBoot[id][b][qi[k]] - sizeBoot[nm][b][qi[k]]) / bootFr[b];
            var s = d.OrderBy(v => v).ToArray();
            double lo = Pct(s, 0.025), hi = Pct(s, 0.975);
            string verdict = lo > 0 ? "model above size" : hi < 0 ? "model BELOW size" : "includes zero";
            Console.WriteLine($"  top {showQ[k],2}%: {lo,6:F1} to {hi,5:F1} pts [{d.Count(v => v > 0) / (double)Boot:F2}]  {verdict}");
        }
    }

// ---------- helpers ----------
static double Pct(double[] sorted, double qq)
{
    double ps = qq * (sorted.Length - 1);
    int lo = (int)Math.Floor(ps), hi = (int)Math.Ceiling(ps);
    return sorted[lo] + (sorted[hi] - sorted[lo]) * (ps - lo);
}

// Weighted frauds caught inside the top q% of firms (q in qList), pooled over test years. Same logic as ModelExport.
static (double[] H, double Fr) WeightedHits(Dictionary<int, int[]> order, List<Obs> rs, double[] w, double[] qList)
{
    var H = new double[qList.Length];
    double fr = 0;
    foreach (var kv in order)
    {
        var o = kv.Value;
        double nb = 0;
        foreach (var i in o) nb += w[i];
        var k = qList.Select(q => Math.Ceiling(q / 100.0 * nb - 1e-9)).ToArray();
        double cum = 0;
        foreach (var i in o)
        {
            double wi = w[i];
            if (wi <= 0) continue;
            double before = cum;
            cum += wi;
            if (rs[i].Label == 1)
            {
                fr += wi;
                for (int a = 0; a < qList.Length; a++) H[a] += Math.Max(0, Math.Min(wi, k[a] - before));
            }
        }
    }
    return (H, fr);
}

record Obs(int Year, int Gv, int Label, float[] Raw);
