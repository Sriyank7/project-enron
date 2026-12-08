using System.Globalization;

var path = args.Length > 0 ? args[0]
    : @"C:\Users\SRIya\Documents\EnronData\data_FraudDetection_JAR2020.csv";

var lines = File.ReadLines(path).ToList();
var header = lines[0].Split(',');
int Col(string name)
{
    int i = Array.IndexOf(header, name);
    if (i < 0) throw new InvalidOperationException($"Column '{name}' not found.");
    return i;
}
int iYear = Col("fyear"), iFirm = Col("gvkey"), iLabel = Col("misstate");
string[] items = { "rect", "sale", "cogs", "act", "ppegt", "at", "dp", "lct", "dltt", "che", "dlc", "txp" };
var iItem = items.ToDictionary(name => name, name => Col(name));

var rows = new Dictionary<(int Firm, int Year), Row>();
foreach (var line in lines.Skip(1))
{
    var f = line.Split(',');
    double V(string name) => double.Parse(f[iItem[name]], CultureInfo.InvariantCulture);
    var r = new Row(int.Parse(f[iFirm]), int.Parse(f[iYear]), int.Parse(f[iLabel]),
        V("rect"), V("sale"), V("cogs"), V("act"), V("ppegt"), V("at"),
        V("dp"), V("lct"), V("dltt"), V("che"), V("dlc"), V("txp"));
    rows[(r.Firm, r.Year)] = r;
}

var scored = new List<Scored>();
int noPrior = 0, unusable = 0;
foreach (var c in rows.Values)
{
    if (!rows.TryGetValue((c.Firm, c.Year - 1), out var p)) { noPrior++; continue; }
    var x = Indices(c, p);
    if (x is null) { unusable++; continue; }
    scored.Add(new Scored(c.Year, c.Label, x));
}
Console.WriteLine($"Rows {rows.Count} | no prior year {noPrior} | unusable {unusable} | scored {scored.Count}");

// Clip each index at its 1st and 99th percentile within each year (no labels used).
foreach (var g in scored.GroupBy(s => s.Year))
{
    var list = g.ToList();
    for (int j = 0; j < 7; j++)
    {
        var sorted = list.Select(s => s.X[j]).OrderBy(v => v).ToArray();
        double lo = Quantile(sorted, 0.01), hi = Quantile(sorted, 0.99);
        foreach (var row in list) row.X[j] = Math.Clamp(row.X[j], lo, hi);
    }
}

Console.WriteLine("Year  Scored Fraud |  Top1%: k hits capture |  Top5%: k hits capture");
int pooledFraud = 0, pooledH1 = 0, pooledH5 = 0;
for (int y = 2003; y <= 2014; y++)
{
    var ranked = scored.Where(s => s.Year == y)
        .Select(s => (s.Label, M: MScore(s.X)))
        .OrderByDescending(t => t.M).ToList();
    int n = ranked.Count, frauds = ranked.Count(t => t.Label == 1);
    int k1 = (int)Math.Round(n * 0.01), k5 = (int)Math.Round(n * 0.05);
    int h1 = ranked.Take(k1).Count(t => t.Label == 1);
    int h5 = ranked.Take(k5).Count(t => t.Label == 1);
    Console.WriteLine($"{y}  {n,6} {frauds,5} | {k1,4} {h1,3} {Pct(h1, frauds)} | {k5,4} {h5,3} {Pct(h5, frauds)}");
    pooledFraud += frauds; pooledH1 += h1; pooledH5 += h5;
}
Console.WriteLine($"Pooled 2003-2014: frauds {pooledFraud} | top1% hits {pooledH1} ({Pct(pooledH1, pooledFraud)}) | top5% hits {pooledH5} ({Pct(pooledH5, pooledFraud)})");
Console.WriteLine("Random picking would capture 1.0% and 5.0%.");

static string Pct(int hits, int total) => total == 0 ? "  n/a" : $"{100.0 * hits / total,5:F1}%";

static double Quantile(double[] sorted, double q)
{
    double pos = q * (sorted.Length - 1);
    int lo = (int)Math.Floor(pos), hi = (int)Math.Ceiling(pos);
    return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
}

// Order: DSRI, GMI, AQI, SGI, DEPI, LVGI, TATA. SGAI is not in the data; fixing it at 1 only adds a constant, so ranking is unchanged.
static double MScore(double[] x) =>
    -4.84 + 0.920 * x[0] + 0.528 * x[1] + 0.404 * x[2] + 0.892 * x[3] + 0.115 * x[4]
    - 0.172 * 1.0 + 4.679 * x[6] - 0.327 * x[5];

static double[]? Indices(Row c, Row p)
{
    if (c.Sale <= 0 || p.Sale <= 0 || c.At <= 0 || p.At <= 0 || p.Rect <= 0) return null;
    if (c.Dp <= 0 || p.Dp <= 0 || c.Ppegt + c.Dp <= 0 || p.Ppegt + p.Dp <= 0) return null;
    double gmC = (c.Sale - c.Cogs) / c.Sale, gmP = (p.Sale - p.Cogs) / p.Sale;
    double aqC = 1 - (c.Act + c.Ppegt) / c.At, aqP = 1 - (p.Act + p.Ppegt) / p.At;
    double lvC = (c.Lct + c.Dltt) / c.At, lvP = (p.Lct + p.Dltt) / p.At;
    if (gmC == 0 || aqP == 0 || lvP == 0) return null;

    double dsri = (c.Rect / c.Sale) / (p.Rect / p.Sale);
    double gmi = gmP / gmC;
    double aqi = aqC / aqP;
    double sgi = c.Sale / p.Sale;
    double depi = (p.Dp / (p.Ppegt + p.Dp)) / (c.Dp / (c.Ppegt + c.Dp));
    double lvgi = lvC / lvP;
    double dWc = (c.Act - p.Act) - (c.Che - p.Che)
               - ((c.Lct - p.Lct) - (c.Dlc - p.Dlc) - (c.Txp - p.Txp));
    double tata = (dWc - c.Dp) / c.At;

    var x = new[] { dsri, gmi, aqi, sgi, depi, lvgi, tata };
    return x.All(double.IsFinite) ? x : null;
}

record Row(int Firm, int Year, int Label, double Rect, double Sale, double Cogs, double Act,
           double Ppegt, double At, double Dp, double Lct, double Dltt, double Che, double Dlc, double Txp);
record Scored(int Year, int Label, double[] X);