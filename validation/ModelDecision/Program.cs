using System.Globalization;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.LightGbm;

// Phase C: decision layer. Turns out-of-time scores into "investigate or not" using precision by score slice.
// Everything below is fixed in advance. Do not change it after seeing results.
//   Cost model (units of one review cost c): reviewing a flagged firm costs c; catching a fraud avoids a loss L.
//   Value of reviewing the top q% = hits * (L/c) - firms reviewed.  Break-even precision for a slice = c / L.
//   L/c is user-specific and unknown, so it is swept over a grid. Nothing here claims a true L/c.
//   Models: logit14 and lgbmB (same walk-forward as Phase A/B, serial-fraud fix on).
const string CsvPath = @"C:\Users\SRIya\Documents\EnronData\data_FraudDetection_JAR2020.csv";
const int Leaves = 8, MinLeaf = 100, Trees = 300;
const double Lr = 0.05;
const int Boot = 1000, BootSeed = 7;

string[] raw = { "act","ap","at","ceq","che","cogs","csho","dlc","dltis","dltt","dp","ib","invt","ivao","ivst","lct","lt","ni","ppegt","pstk","re","rect","sale","sstk","txp","txt","xint","prcc_f" };
string[] rat = { "dch_wc","ch_rsst","dch_rec","dch_inv","soft_assets","ch_cs","ch_cm","ch_roa","issue","bm","dpi","reoa","EBIT","ch_fcf" };

var lines = File.ReadAllLines(CsvPath);
var header = lines[0].Split(',');
int Idx(string n) => Array.IndexOf(header, n);
int iYear = Idx("fyear"), iGv = Idx("gvkey"), iCase = Idx("p_aaer"), iLab = Idx("misstate");
int[] iRaw = raw.Select(Idx).ToArray();
int[] iRat = rat.Select(Idx).ToArray();

static float P(string s) => s.Length == 0 ? float.NaN : float.Parse(s, CultureInfo.InvariantCulture);

var rows = new List<Obs>();
for (int r = 1; r < lines.Length; r++)
{
    if (lines[r].Length == 0) continue;
    var f = lines[r].Split(',');
    rows.Add(new Obs(
        int.Parse(f[iYear], CultureInfo.InvariantCulture),
        int.Parse(f[iGv], CultureInfo.InvariantCulture),
        (int)P(f[iLab]),
        f[iCase].Length == 0 ? double.NaN : double.Parse(f[iCase], CultureInfo.InvariantCulture),
        iRaw.Select(i => P(f[i])).ToArray(),
        iRat.Select(i => P(f[i])).ToArray()));
}
Console.WriteLine($"Rows: {rows.Count}, frauds: {rows.Count(o => o.Label == 1)}");

float[] Feat(int i, bool useRaw) => useRaw
    ? rows[i].Raw.Concat(rows[i].Rat).ToArray()
    : (float[])rows[i].Rat.Clone();

// ---------- walk-forward (Bao protocol, serial-fraud fix ON) ----------
var modelDefs = new (string Name, bool Logistic, bool UseRaw, int Win)[]
{
    ("logit14", true, false, 0), ("lgbmB", false, true, 0),
};
var scores = modelDefs.ToDictionary(m => m.Name, m => new double[rows.Count]);

for (int y = 2003; y <= 2014; y++)
{
    var teIdx = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year == y).ToArray();
    var testCases = new HashSet<double>(teIdx.Where(i => rows[i].Label == 1 && !double.IsNaN(rows[i].CaseId)).Select(i => rows[i].CaseId));

    foreach (var (name, logistic, useRaw, win) in modelDefs)
    {
        int firstYear = win == 0 ? 1991 : Math.Max(1991, y - 1 - win);   // win years ending at y-2
        var trIdx = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year >= firstYear && rows[i].Year <= y - 2).ToArray();
        var yTr = trIdx.Select(i => rows[i].Label == 1 && !testCases.Contains(rows[i].CaseId)).ToArray();
        var xTr = trIdx.Select(i => Feat(i, useRaw)).ToArray();
        var xTe = teIdx.Select(i => Feat(i, useRaw)).ToArray();
        Preprocess(xTr, xTe, standardize: logistic);
        var sc = FitAndScore(xTr, yTr, xTe, logistic);
        for (int j = 0; j < teIdx.Length; j++) scores[name][teIdx[j]] = sc[j];
    }
    Console.WriteLine($"year {y} done");
}

var names = new[] { "logit14", "lgbmB" };
double[] fracs = { 0.005, 0.01, 0.02, 0.03, 0.05, 0.10, 0.20, 1.0 };
double[] lossRatios = { 10, 25, 50, 100, 200, 500 };   // L/c grid

// ---------- ranking inside each test year ----------
var orders = new Dictionary<string, Dictionary<int, int[]>>();
foreach (var nm in names)
{
    orders[nm] = new Dictionary<int, int[]>();
    for (int y = 2003; y <= 2014; y++)
        orders[nm][y] = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year == y).OrderByDescending(i => scores[nm][i]).ToArray();
}

var gcode = new int[rows.Count];
var gmap = new Dictionary<int, int>();
for (int i = 0; i < rows.Count; i++)
{
    if (rows[i].Year < 2003 || rows[i].Year > 2014) continue;
    if (!gmap.TryGetValue(rows[i].Gv, out var c)) { c = gmap.Count; gmap[rows[i].Gv] = c; }
    gcode[i] = c;
}
int G = gmap.Count;
var ones = new double[rows.Count];
for (int i = 0; i < rows.Count; i++) ones[i] = 1.0;

var best = new Dictionary<string, int[]>();   // best cutoff index per L/c (-1 = investigate nobody)

foreach (var nm in names)
{
    var (H, R, fr, tot) = Cum(orders[nm], rows, ones, 2003, 2014, fracs);
    double baseRate = fr / tot;
    Console.WriteLine();
    Console.WriteLine($"=============== {nm}: {fr:F0} frauds in {tot:F0} firm-years, base rate {100 * baseRate:F2}% ===============");

    Console.WriteLine("Cumulative view (investigate the top q% in every year):");
    Console.WriteLine("top q%    reviewed  hits  captured  precision  false:true");
    for (int a = 0; a < fracs.Length; a++)
        Console.WriteLine($"{100 * fracs[a],6:F1}%  {R[a],8:F0}  {H[a],4:F0}  {100 * H[a] / fr,6:F1}%  {100 * H[a] / R[a],7:F2}%  {(R[a] - H[a]) / Math.Max(H[a], 1e-9),8:F1}");

    Console.WriteLine();
    Console.WriteLine("Slice view (what the NEXT slice of firms is worth):");
    Console.WriteLine("slice               firms  hits  precision  lift  false:true  break-even L/c");
    for (int a = 0; a < fracs.Length; a++)
    {
        double lo = a == 0 ? 0 : fracs[a - 1];
        double h = H[a] - (a == 0 ? 0 : H[a - 1]), r = R[a] - (a == 0 ? 0 : R[a - 1]);
        double p = h / r;
        Console.WriteLine($"{100 * lo,5:F1}-{100 * fracs[a],5:F1}%  {r,9:F0}  {h,4:F0}  {100 * p,7:F2}%  {p / baseRate,4:F1}  {(r - h) / Math.Max(h, 1e-9),9:F1}  {1 / Math.Max(p, 1e-9),9:F0}");
    }

    Console.WriteLine();
    Console.WriteLine($"Net value per 1,000 firm-years, in review-cost units (0 = do nothing). Random picking pays only if L/c > {1 / baseRate:F0}.");
    best[nm] = new int[lossRatios.Length];
    for (int k = 0; k < lossRatios.Length; k++)
    {
        double lc = lossRatios[k];
        int bi = -1; double bv = 0;
        for (int a = 0; a < fracs.Length; a++)
        {
            double v = H[a] * lc - R[a];
            if (v > bv) { bv = v; bi = a; }
        }
        best[nm][k] = bi;
        if (bi < 0) Console.WriteLine($"  L/c = {lc,4:F0}: investigate nobody (every cutoff loses money)");
        else Console.WriteLine($"  L/c = {lc,4:F0}: best cutoff top {100 * fracs[bi]:F1}%, value {1000 * bv / tot:F2} (top 5% gives {1000 * (H[4] * lc - R[4]) / tot:F2}; random picking of the same size gives {1000 * (baseRate * lc - 1) * R[bi] / tot:F2})");
    }
}

// ---------- bootstrap: uncertainty of the value at each point-estimate best cutoff ----------
var rng = new Random(BootSeed);
var boots = names.ToDictionary(n => n, n => lossRatios.Select(_ => new List<double>()).ToArray());
for (int b = 0; b < Boot; b++)
{
    var cnt = new int[G];
    for (int g = 0; g < G; g++) cnt[rng.Next(G)]++;
    var w = new double[rows.Count];
    for (int i = 0; i < rows.Count; i++)
        if (rows[i].Year >= 2003 && rows[i].Year <= 2014) w[i] = cnt[gcode[i]];
    foreach (var nm in names)
    {
        var (H, R, fr, tot) = Cum(orders[nm], rows, w, 2003, 2014, fracs);
        for (int k = 0; k < lossRatios.Length; k++)
            if (best[nm][k] >= 0)
                boots[nm][k].Add(1000 * (H[best[nm][k]] * lossRatios[k] - R[best[nm][k]]) / tot);
    }
}
Console.WriteLine();
Console.WriteLine($"=== Bootstrap ({Boot} resamples of firms): value per 1,000 firm-years at the point-estimate best cutoff ===");
Console.WriteLine("(the cutoff was picked on the same data, so these intervals are optimistic)");
foreach (var nm in names)
    for (int k = 0; k < lossRatios.Length; k++)
    {
        if (best[nm][k] < 0) { Console.WriteLine($"{nm,-8} L/c = {lossRatios[k],4:F0}: nothing pays, no interval"); continue; }
        var v = boots[nm][k].OrderBy(x => x).ToArray();
        Console.WriteLine($"{nm,-8} L/c = {lossRatios[k],4:F0}, top {100 * fracs[best[nm][k]]:F1}%: {Pct(v, 0.025):F2} to {Pct(v, 0.975):F2} | share of resamples with value > 0: {v.Count(x => x > 0) / (double)v.Length:F2}");
    }

// ---------- split sample: choose the cutoff on 2003-2008, evaluate on 2009-2014 ----------
Console.WriteLine();
Console.WriteLine("=== Split sample: cutoff chosen on 2003-2008 only, then used on 2009-2014 (value per 1,000 firm-years) ===");
foreach (var nm in names)
{
    var (Ha, Ra, fa, ta) = Cum(orders[nm], rows, ones, 2003, 2008, fracs);
    var (Hb, Rb, fb, tb) = Cum(orders[nm], rows, ones, 2009, 2014, fracs);
    Console.WriteLine($"{nm}: base rate 2003-2008 {100 * fa / ta:F2}%, 2009-2014 {100 * fb / tb:F2}%");
    foreach (double lc in lossRatios)
    {
        int bi = -1; double bv = 0;
        for (int a = 0; a < fracs.Length; a++)
        {
            double v = Ha[a] * lc - Ra[a];
            if (v > bv) { bv = v; bi = a; }
        }
        double bestLater = 0;
        for (int a = 0; a < fracs.Length; a++) bestLater = Math.Max(bestLater, Hb[a] * lc - Rb[a]);
        if (bi < 0) { Console.WriteLine($"  L/c = {lc,4:F0}: chose nobody; best possible later {1000 * bestLater / tb:F2}"); continue; }
        Console.WriteLine($"  L/c = {lc,4:F0}: chose top {100 * fracs[bi]:F1}% -> later value {1000 * (Hb[bi] * lc - Rb[bi]) / tb:F2} (it looked like {1000 * bv / ta:F2} when chosen; best possible later {1000 * bestLater / tb:F2})");
    }
}

// ---------- helpers ----------
double[] FitAndScore(float[][] xTr, bool[] yTr, float[][] xTe, bool logistic)
{
    int nf = xTr[0].Length;
    var ml = new MLContext(seed: 1);
    var def = SchemaDefinition.Create(typeof(Example));
    def["Features"].ColumnType = new VectorDataViewType(NumberDataViewType.Single, nf);
    var trainData = ml.Data.LoadFromEnumerable(xTr.Select((x, i) => new Example { Label = yTr[i], Features = x }), def);
    var testData = ml.Data.LoadFromEnumerable(xTe.Select(x => new Example { Label = false, Features = x }), def);
    ITransformer model;
    if (logistic)
        model = ml.BinaryClassification.Trainers.LbfgsLogisticRegression(labelColumnName: "Label", featureColumnName: "Features").Fit(trainData);
    else
        model = ml.BinaryClassification.Trainers.LightGbm(new LightGbmBinaryTrainer.Options
        {
            LabelColumnName = "Label", FeatureColumnName = "Features",
            NumberOfLeaves = Leaves, MinimumExampleCountPerLeaf = MinLeaf, LearningRate = Lr,
            NumberOfIterations = Trees, NumberOfThreads = 1, Seed = 1,
        }).Fit(trainData);
    return ml.Data.CreateEnumerable<Prediction>(model.Transform(testData), reuseRowObject: false).Select(p => (double)p.Score).ToArray();
}

static void Preprocess(float[][] train, float[][] test, bool standardize)
{
    int nf = train[0].Length;
    for (int j = 0; j < nf; j++)
    {
        var vals = train.Select(q => q[j]).Where(v => !float.IsNaN(v)).OrderBy(v => v).ToArray();
        float med = (float)QuantileF(vals, 0.5);
        float lo = (float)QuantileF(vals, 0.01), hi = (float)QuantileF(vals, 0.99);
        foreach (var set in new[] { train, test })
            foreach (var q in set)
            {
                float v = float.IsNaN(q[j]) ? med : q[j];
                q[j] = Math.Min(Math.Max(v, lo), hi);
            }
        if (standardize)
        {
            double mean = train.Average(q => (double)q[j]);
            double sd = Math.Sqrt(train.Average(q => ((double)q[j] - mean) * ((double)q[j] - mean)));
            if (sd < 1e-12) sd = 1;
            foreach (var set in new[] { train, test })
                foreach (var q in set) q[j] = (float)((q[j] - mean) / sd);
        }
    }
}

static double QuantileF(float[] sorted, double qq)
{
    double ps = qq * (sorted.Length - 1);
    int lo = (int)Math.Floor(ps), hi = (int)Math.Ceiling(ps);
    return sorted[lo] + (sorted[hi] - sorted[lo]) * (ps - lo);
}

static double Pct(double[] sorted, double qq)
{
    double ps = qq * (sorted.Length - 1);
    int lo = (int)Math.Floor(ps), hi = (int)Math.Ceiling(ps);
    return sorted[lo] + (sorted[hi] - sorted[lo]) * (ps - lo);
}

// Weighted cumulative hits and reviewed firms at each cutoff fraction, pooled over years y0..y1.
// Ranking never changes in a bootstrap; only the weights do (w[i] = times row i appears in the resample).
static (double[] H, double[] R, double Fr, double Tot) Cum(Dictionary<int, int[]> order, List<Obs> rs, double[] w, int y0, int y1, double[] fr)
{
    var hits = new double[fr.Length];
    var rev = new double[fr.Length];
    double frauds = 0, tot = 0;
    foreach (var kv in order)
    {
        if (kv.Key < y0 || kv.Key > y1) continue;
        var o = kv.Value;
        double nb = 0;
        foreach (var i in o) nb += w[i];
        tot += nb;
        var ks = fr.Select(f => (int)Math.Ceiling(f * nb - 1e-9)).ToArray();
        for (int a = 0; a < fr.Length; a++) rev[a] += ks[a];
        double cum = 0;
        foreach (var i in o)
        {
            double wi = w[i];
            if (wi <= 0) continue;
            double before = cum;
            cum += wi;
            if (rs[i].Label == 1)
            {
                frauds += wi;
                for (int a = 0; a < fr.Length; a++) hits[a] += Math.Max(0, Math.Min(wi, ks[a] - before));
            }
        }
    }
    return (hits, rev, frauds, tot);
}

record Obs(int Year, int Gv, int Label, double CaseId, float[] Raw, float[] Rat);

class Example
{
    public bool Label { get; set; }
    public float[] Features { get; set; } = Array.Empty<float>();
}

class Prediction
{
    public float Score { get; set; }
}
