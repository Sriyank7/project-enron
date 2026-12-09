using System.Globalization;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.LightGbm;

// Phase D: label-bias sensitivity.
// Everything below is fixed in advance. Do not change it after seeing results.
// Part 1 (analytic): if only a fraction d of true frauds is ever labelled, how do true precision and the useful L/c window move?
//   Case A: detection does not depend on the score (the model sees hidden frauds as well as labelled ones): true precision = observed / d.
//   Case B: hidden frauds are spread evenly over all firm-years (the model is blind to them): true precision = observed + base rate x (1/d - 1).
//   The real world lies somewhere between A and B. This is a sensitivity analysis, not a correction.
// Part 2 (experiment): positive-label learning curve. Randomly keep only 50% or 25% of the fraud CASES in the TRAINING data
//   (labelled 0, like undetected frauds), retrain, and score against the unchanged test labels. Two random draws per level.
//   If capture barely moves, the model is not starved of labels, and its labelled-fraud skill is not fragile to hidden fraud.
const string CsvPath = @"C:\Users\SRIya\Documents\EnronData\data_FraudDetection_JAR2020.csv";
const int Leaves = 8, MinLeaf = 100, Trees = 300;
const double Lr = 0.05;
const int Boot = 500, BootSeed = 7;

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
var modelDefs = new (string Name, bool Logistic, bool UseRaw)[] { ("logit14", true, false), ("lgbmB", false, true) };
var allCases = rows.Where(o => o.Label == 1 && !double.IsNaN(o.CaseId)).Select(o => o.CaseId).Distinct().OrderBy(x => x).ToArray();

// keep < 1: each fraud case is kept as a training positive with probability 'keep'; the rest are labelled 0 in training only.
Dictionary<string, double[]> RunWalkForward(double keep, int seed)
{
    var dropped = new HashSet<double>();
    if (keep < 1.0)
    {
        var rnd = new Random(seed);
        foreach (var cs in allCases) if (rnd.NextDouble() >= keep) dropped.Add(cs);
    }
    var sc = modelDefs.ToDictionary(m => m.Name, m => new double[rows.Count]);
    for (int yr = 2003; yr <= 2014; yr++)
    {
        var trIdx = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year >= 1991 && rows[i].Year <= yr - 2).ToArray();
        var teIdx = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year == yr).ToArray();
        var testCases = new HashSet<double>(teIdx.Where(i => rows[i].Label == 1 && !double.IsNaN(rows[i].CaseId)).Select(i => rows[i].CaseId));
        var yTr = trIdx.Select(i => rows[i].Label == 1 && !testCases.Contains(rows[i].CaseId) && !dropped.Contains(rows[i].CaseId)).ToArray();
        foreach (var (name, logistic, useRaw) in modelDefs)
        {
            var xTr = trIdx.Select(i => Feat(i, useRaw)).ToArray();
            var xTe = teIdx.Select(i => Feat(i, useRaw)).ToArray();
            Preprocess(xTr, xTe, standardize: logistic);
            var s = FitAndScore(xTr, yTr, xTe, logistic);
            for (int j = 0; j < teIdx.Length; j++) sc[name][teIdx[j]] = s[j];
        }
    }
    return sc;
}

var runs = new (string Key, double Keep, int Seed)[]
{
    ("full", 1.0, 0), ("keep50_s1", 0.5, 1), ("keep50_s2", 0.5, 2), ("keep25_s1", 0.25, 1), ("keep25_s2", 0.25, 2),
};
var names = new[] { "logit14", "lgbmB" };
var orders = new Dictionary<string, Dictionary<string, Dictionary<int, int[]>>>();
foreach (var (key, keep, seed) in runs)
{
    Console.WriteLine($"run {key} (keep {keep:F2} of fraud cases in training) ...");
    var sc = RunWalkForward(keep, seed);
    orders[key] = new Dictionary<string, Dictionary<int, int[]>>();
    foreach (var nm in names)
    {
        orders[key][nm] = new Dictionary<int, int[]>();
        for (int yr = 2003; yr <= 2014; yr++)
            orders[key][nm][yr] = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year == yr).OrderByDescending(i => sc[nm][i]).ToArray();
    }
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

// ---------- Part 1: label bias, analytic ----------
Console.WriteLine();
Console.WriteLine("=== Part 1: if only a fraction d of true frauds is ever labelled (full-label walk-forward scores) ===");
Console.WriteLine("Window = range of L/c where the model beats both 'review nobody' and 'review everyone'.");
double[] detRates = { 1.0, 0.5, 1.0 / 3.0, 0.25 };
foreach (var nm in names)
{
    var (H, R, fr, tot) = Cum(orders["full"][nm], rows, ones, 2003, 2014, new[] { 0.01, 0.20, 1.0 });
    double baseRate = fr / tot;
    double p1 = H[0] / R[0], p20 = H[1] / R[1], p80 = (H[2] - H[1]) / (R[2] - R[1]);
    Console.WriteLine($"{nm}: observed precision top 1% {100 * p1:F2}%, top 20% {100 * p20:F2}%, bottom 80% {100 * p80:F2}%, base rate {100 * baseRate:F2}%");
    foreach (double d in detRates)
    {
        double extra = baseRate * (1 / d - 1);
        Console.WriteLine($"  d = {d:F2}  A (model sees hidden frauds): top 1% {100 * p1 / d:F2}%, window {1 / (p20 / d):F0}-{1 / (p80 / d):F0}   |   B (model blind to them): top 1% {100 * (p1 + extra):F2}%, window {1 / (p20 + extra):F0}-{1 / (p80 + extra):F0}");
    }
}

// ---------- Part 2: positive-label learning curve ----------
var rng = new Random(BootSeed);
var rates = new Dictionary<(string, string), List<(double T1, double T5)>>();
foreach (var (key, _, _) in runs) foreach (var nm in names) rates[(key, nm)] = new List<(double, double)>();
for (int b = 0; b < Boot; b++)
{
    var cnt = new int[G];
    for (int g = 0; g < G; g++) cnt[rng.Next(G)]++;
    var w = new double[rows.Count];
    for (int i = 0; i < rows.Count; i++)
        if (rows[i].Year >= 2003 && rows[i].Year <= 2014) w[i] = cnt[gcode[i]];
    foreach (var (key, _, _) in runs)
        foreach (var nm in names)
        {
            var (H, R, fr, tot) = Cum(orders[key][nm], rows, w, 2003, 2014, new[] { 0.01, 0.05 });
            rates[(key, nm)].Add((H[0] / fr, H[1] / fr));
        }
}

Console.WriteLine();
Console.WriteLine("=== Part 2: positive-label learning curve. Share of the 373 test frauds caught; paired difference vs full labels (points, 95% interval) ===");
foreach (var nm in names)
{
    var (Hf, Rf, frf, totf) = Cum(orders["full"][nm], rows, ones, 2003, 2014, new[] { 0.01, 0.05 });
    Console.WriteLine($"{nm}: FULL labels: top 1% {100 * Hf[0] / frf:F1}%, top 5% {100 * Hf[1] / frf:F1}%");
    foreach (var (key, keep, seed) in runs)
    {
        if (key == "full") continue;
        var (H, R, fr, tot) = Cum(orders[key][nm], rows, ones, 2003, 2014, new[] { 0.01, 0.05 });
        var d1 = Enumerable.Range(0, Boot).Select(b => (rates[(key, nm)][b].T1 - rates[("full", nm)][b].T1) * 100).OrderBy(x => x).ToArray();
        var d5 = Enumerable.Range(0, Boot).Select(b => (rates[(key, nm)][b].T5 - rates[("full", nm)][b].T5) * 100).OrderBy(x => x).ToArray();
        Console.WriteLine($"  keep {keep:F2}, draw {seed}: top 1% {100 * H[0] / fr:F1}% (diff {Pct(d1, 0.025):F1} to {Pct(d1, 0.975):F1})   top 5% {100 * H[1] / fr:F1}% (diff {Pct(d5, 0.025):F1} to {Pct(d5, 0.975):F1})");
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
