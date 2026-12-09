using System.Globalization;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.LightGbm;

// Phase B step 1: trajectory features + rank-average ensemble + cluster-bootstrap intervals.
// Everything below is fixed in advance. Do not change it after seeing results.
//   Models: logit14 (logistic, 14 ratios) | lgbmB (LightGBM, 28 raw + 14 ratios)
//           lgbmC (LightGBM, 28 raw + 14 ratios + 58 trajectory features) | ensemble = rank-average(logit14, lgbmB)
//   Adoption rule for trajectories: keep lgbmC only if the 95% paired interval for (lgbmC - lgbmB) is entirely above 0
//   for top 5% AND not below 0 for top 1%. Otherwise report "no demonstrated gain".
const string CsvPath = @"C:\Users\SRIya\Documents\EnronData\data_FraudDetection_JAR2020.csv";
const int Leaves = 8, MinLeaf = 100, Trees = 300;
const double Lr = 0.05;
const int Boot = 1000, BootSeed = 7;

string[] raw = { "act", "ap", "at", "ceq", "che", "cogs", "csho", "dlc", "dltis", "dltt", "dp", "ib", "invt", "ivao", "ivst", "lct", "lt", "ni", "ppegt", "pstk", "re", "rect", "sale", "sstk", "txp", "txt", "xint", "prcc_f" };
string[] rat = { "dch_wc", "ch_rsst", "dch_rec", "dch_inv", "soft_assets", "ch_cs", "ch_cm", "ch_roa", "issue", "bm", "dpi", "reoa", "EBIT", "ch_fcf" };
bool[] logItems = raw.Select(n => n == "csho" || n == "prcc_f").ToArray();
int atPos = Array.IndexOf(raw, "at");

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

// ---------- trajectory features (rule fixed in advance) ----------
// For each of the 28 raw items: change from t-1 to t, and change from t-2 to t-1.
// Dollar items: (x_t - x_prev) / average total assets of the two years. csho and prcc_f: log(x_t / x_prev).
// Plus two flags: has a prior year, has a second prior year. Missing history -> NaN (median-filled later).
var index = new Dictionary<long, int>();
for (int i = 0; i < rows.Count; i++) index[(long)rows[i].Gv * 10000 + rows[i].Year] = i;
int PrevRow(int i, int k) => index.TryGetValue((long)rows[i].Gv * 10000 + rows[i].Year - k, out var j) ? j : -1;

float[] Delta(int curIdx, int prevIdx)
{
    var d = new float[raw.Length];
    for (int j = 0; j < raw.Length; j++)
    {
        if (curIdx < 0 || prevIdx < 0) { d[j] = float.NaN; continue; }
        float c = rows[curIdx].Raw[j], p = rows[prevIdx].Raw[j];
        if (logItems[j]) d[j] = (c > 0 && p > 0) ? (float)Math.Log(c / p) : float.NaN;
        else
        {
            double avg = ((double)rows[curIdx].Raw[atPos] + rows[prevIdx].Raw[atPos]) / 2.0;
            d[j] = avg > 0 ? (float)((c - p) / avg) : float.NaN;
        }
    }
    return d;
}

var traj = new float[rows.Count][];
for (int i = 0; i < rows.Count; i++)
{
    int p1 = PrevRow(i, 1), p2 = PrevRow(i, 2);
    var t = new float[raw.Length * 2 + 2];
    Array.Copy(Delta(i, p1), 0, t, 0, raw.Length);
    Array.Copy(Delta(p1, p2), 0, t, raw.Length, raw.Length);
    t[raw.Length * 2] = p1 >= 0 ? 1f : 0f;
    t[raw.Length * 2 + 1] = p2 >= 0 ? 1f : 0f;
    traj[i] = t;
}

float[] Feat(int i, string model) => model switch
{
    "logit14" => (float[])rows[i].Rat.Clone(),
    "lgbmB" => rows[i].Raw.Concat(rows[i].Rat).ToArray(),
    _ => rows[i].Raw.Concat(rows[i].Rat).Concat(traj[i]).ToArray(),
};

// ---------- walk-forward (Bao protocol, serial-fraud fix ON) ----------
var modelDefs = new (string Name, bool Logistic)[] { ("logit14", true), ("lgbmB", false), ("lgbmC", false) };
var scores = modelDefs.ToDictionary(m => m.Name, m => new double[rows.Count]);

for (int y = 2003; y <= 2014; y++)
{
    var trIdx = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year >= 1991 && rows[i].Year <= y - 2).ToArray();
    var teIdx = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year == y).ToArray();
    var testCases = new HashSet<double>(teIdx.Where(i => rows[i].Label == 1 && !double.IsNaN(rows[i].CaseId)).Select(i => rows[i].CaseId));
    var yTr = trIdx.Select(i => rows[i].Label == 1 && !testCases.Contains(rows[i].CaseId)).ToArray();

    foreach (var (name, logistic) in modelDefs)
    {
        var xTr = trIdx.Select(i => Feat(i, name)).ToArray();
        var xTe = teIdx.Select(i => Feat(i, name)).ToArray();
        Preprocess(xTr, xTe, standardize: logistic);
        var sc = FitAndScore(xTr, yTr, xTe, logistic);
        for (int j = 0; j < teIdx.Length; j++) scores[name][teIdx[j]] = sc[j];
    }
    Console.WriteLine($"year {y} done");
}

// ensemble = rank-average of logit14 and lgbmB inside each test year
var ens = new double[rows.Count];
for (int y = 2003; y <= 2014; y++)
{
    var ids = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year == y).ToArray();
    var ra = Ranks(ids.Select(i => scores["logit14"][i]).ToArray());
    var rb = Ranks(ids.Select(i => scores["lgbmB"][i]).ToArray());
    for (int j = 0; j < ids.Length; j++) ens[ids[j]] = (ra[j] + rb[j]) / 2.0;
}
scores["ensemble"] = ens;
var names = new[] { "logit14", "lgbmB", "lgbmC", "ensemble" };

// ---------- evaluation ----------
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

Console.WriteLine();
Console.WriteLine("=== Point estimates, test years 2003-2014 (random picking: 1% and 5%) ===");
var ones = new double[rows.Count];
for (int i = 0; i < rows.Count; i++) ones[i] = 1.0;
foreach (var nm in names)
{
    var (h1, h5, fr) = CaptureW(orders[nm], rows, ones);
    Console.WriteLine($"{nm,-9} frauds {fr:F0} | top1% {h1:F0} ({100 * h1 / fr:F1}%) | top5% {h5:F0} ({100 * h5 / fr:F1}%) | NDCG@1% {Ndcg(orders[nm], rows, 0.01):F3} | NDCG@5% {Ndcg(orders[nm], rows, 0.05):F3}");
}

// ---------- cluster bootstrap: resample whole firms (gvkey) with replacement ----------
var rng = new Random(BootSeed);
var res = names.ToDictionary(n => n, n => new double[Boot, 2]);
for (int b = 0; b < Boot; b++)
{
    var cnt = new int[G];
    for (int g = 0; g < G; g++) cnt[rng.Next(G)]++;
    var w = new double[rows.Count];
    for (int i = 0; i < rows.Count; i++)
        if (rows[i].Year >= 2003 && rows[i].Year <= 2014) w[i] = cnt[gcode[i]];
    foreach (var nm in names)
    {
        var (h1, h5, fr) = CaptureW(orders[nm], rows, w);
        res[nm][b, 0] = h1 / fr;
        res[nm][b, 1] = h5 / fr;
    }
}

double[] Col(string nm, int c) => Enumerable.Range(0, Boot).Select(b => res[nm][b, c]).ToArray();
double[] Diff(string a, string b2, int c) => Enumerable.Range(0, Boot).Select(b => (res[a][b, c] - res[b2][b, c]) * 100).ToArray();

Console.WriteLine();
Console.WriteLine($"=== 95% cluster-bootstrap intervals ({Boot} resamples of firms) - share of frauds caught ===");
foreach (var nm in names)
{
    var c1 = Col(nm, 0).OrderBy(v => v).ToArray();
    var c5 = Col(nm, 1).OrderBy(v => v).ToArray();
    Console.WriteLine($"{nm,-9} top1% {100 * Pct(c1, 0.025):F1} to {100 * Pct(c1, 0.975):F1}%   top5% {100 * Pct(c5, 0.025):F1} to {100 * Pct(c5, 0.975):F1}%");
}

Console.WriteLine();
Console.WriteLine("=== Paired differences (A minus B), percentage points ===");
foreach (var (a, b2) in new[] { ("lgbmB", "logit14"), ("lgbmC", "lgbmB"), ("lgbmC", "logit14"), ("ensemble", "logit14") })
    foreach (var (c, label) in new[] { (0, "top1%"), (1, "top5%") })
    {
        var d = Diff(a, b2, c);
        var s = d.OrderBy(v => v).ToArray();
        Console.WriteLine($"{a} - {b2} {label}: {Pct(s, 0.025):F1} to {Pct(s, 0.975):F1} pts | share of resamples where A > B: {d.Count(v => v > 0) / (double)Boot:F2}");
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
            LabelColumnName = "Label",
            FeatureColumnName = "Features",
            NumberOfLeaves = Leaves,
            MinimumExampleCountPerLeaf = MinLeaf,
            LearningRate = Lr,
            NumberOfIterations = Trees,
            NumberOfThreads = 1,
            Seed = 1,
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

static double[] Ranks(double[] s)
{
    int n = s.Length;
    var idx = Enumerable.Range(0, n).OrderBy(i => s[i]).ToArray();
    var rk = new double[n];
    for (int a = 0; a < n;)
    {
        int b = a;
        while (b + 1 < n && s[idx[b + 1]] == s[idx[a]]) b++;
        double avg = (a + b) / 2.0 + 1;
        for (int k = a; k <= b; k++) rk[idx[k]] = avg;
        a = b + 1;
    }
    return rk;
}

// Weighted top-1% / top-5% hits, pooled over test years. w[i] = how many times row i appears in the resample.
// The ranking never changes; only the weights do, so no re-sorting is needed.
static (double H1, double H5, double Fr) CaptureW(Dictionary<int, int[]> order, List<Obs> rs, double[] w)
{
    double h1 = 0, h5 = 0, fr = 0;
    foreach (var kv in order)
    {
        var o = kv.Value;
        double nb = 0;
        foreach (var i in o) nb += w[i];
        int k1 = (int)Math.Ceiling(0.01 * nb - 1e-9), k5 = (int)Math.Ceiling(0.05 * nb - 1e-9);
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
                h1 += Math.Max(0, Math.Min(wi, k1 - before));
                h5 += Math.Max(0, Math.Min(wi, k5 - before));
            }
        }
    }
    return (h1, h5, fr);
}

static double Ndcg(Dictionary<int, int[]> order, List<Obs> rs, double frac)
{
    var vals = new List<double>();
    foreach (var kv in order)
    {
        var o = kv.Value;
        int k = (int)Math.Ceiling(frac * o.Length - 1e-9);
        double dcg = 0;
        for (int r = 0; r < k; r++) if (rs[o[r]].Label == 1) dcg += 1.0 / Math.Log2(r + 2);
        int npos = o.Count(i => rs[i].Label == 1);
        double ideal = 0;
        for (int r = 0; r < Math.Min(k, npos); r++) ideal += 1.0 / Math.Log2(r + 2);
        if (ideal > 0) vals.Add(dcg / ideal);
    }
    return vals.Average();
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