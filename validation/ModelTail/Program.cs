using System.Globalization;
using System.Text.Json;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.LightGbm;

// Bottom-band check. Re-runs logit14 and lgbmB under the SAME protocol as ModelExport / ModelPhaseB, then asks:
// is the "quiet bottom 20%" just a size effect (tiny or thinly reported firms the SEC rarely pursues)?
//   1. Fraud rate by firm size alone (assets terciles within each year), no model.
//   2. Fraud rate by score tier (top 20% / middle 60% / bottom 20%) INSIDE each size group.
//   3. Size mix of each tier, and a profile of each score band (assets, sales, missing items, panel age).
// Reading rule fixed in advance: if the bottom-20% fraud rate stays well below the middle tier inside every size
// group, the quiet tail is not just a size effect. If it vanishes inside size groups, it is.
// Nothing is written to disk; the output is printed.
//   Models:   logit14 = logistic regression, 14 ratios | lgbmB = LightGBM, 28 raw items + 14 ratios
//   Protocol: walk-forward 2003-2014, train 1991..(year-2), serial-fraud fix on, label-free preprocessing.
//   Check:    the top 1% / top 5% hit counts must equal the canonical table in docs/RESEARCH.md
//             (logit14 12 / 42, lgbmB 15 / 46). The result is written to meta.reproducesCanonical.
// Trajectory features and the ensemble are not exported: they failed the adoption rule (Phase B).
const string CsvPath = @"C:\Users\SRIya\Documents\EnronData\data_FraudDetection_JAR2020.csv";
const int Leaves = 8, MinLeaf = 100, Trees = 300;
const double Lr = 0.05;
const int Boot = 1000, BootSeed = 7;
const int Y0 = 2003, Y1 = 2014;

string[] raw = { "act", "ap", "at", "ceq", "che", "cogs", "csho", "dlc", "dltis", "dltt", "dp", "ib", "invt", "ivao", "ivst", "lct", "lt", "ni", "ppegt", "pstk", "re", "rect", "sale", "sstk", "txp", "txt", "xint", "prcc_f" };
string[] rat = { "dch_wc", "ch_rsst", "dch_rec", "dch_inv", "soft_assets", "ch_cs", "ch_cm", "ch_roa", "issue", "bm", "dpi", "reoa", "EBIT", "ch_fcf" };

// Fine grid (percent of firms reviewed) for point estimates; coarse grid for bootstrap intervals.
double[] qs = new[] { 0.5 }.Concat(Enumerable.Range(1, 100).Select(v => (double)v)).ToArray();
double[] bootQs = { 0.5, 1, 2, 3, 5, 10, 20, 30, 50, 80, 100 };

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

float[] Feat(int i, string model) => model == "logit14"
    ? (float[])rows[i].Rat.Clone()
    : rows[i].Raw.Concat(rows[i].Rat).ToArray();

// ---------- walk-forward (identical to ModelPhaseB for these two models) ----------
var modelDefs = new (string Name, string Label, bool Logistic)[]
{
    ("logit14", "Logistic regression, 14 ratios", true),
    ("lgbmB", "LightGBM, 28 raw items + 14 ratios", false),
};
var scores = modelDefs.ToDictionary(m => m.Name, m => new double[rows.Count]);

for (int y = Y0; y <= Y1; y++)
{
    var trIdx = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year >= 1991 && rows[i].Year <= y - 2).ToArray();
    var teIdx = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year == y).ToArray();
    var testCases = new HashSet<double>(teIdx.Where(i => rows[i].Label == 1 && !double.IsNaN(rows[i].CaseId)).Select(i => rows[i].CaseId));
    var yTr = trIdx.Select(i => rows[i].Label == 1 && !testCases.Contains(rows[i].CaseId)).ToArray();

    foreach (var (name, _, logistic) in modelDefs)
    {
        var xTr = trIdx.Select(i => Feat(i, name)).ToArray();
        var xTe = teIdx.Select(i => Feat(i, name)).ToArray();
        Preprocess(xTr, xTe, standardize: logistic);
        var sc = FitAndScore(xTr, yTr, xTe, logistic);
        for (int j = 0; j < teIdx.Length; j++) scores[name][teIdx[j]] = sc[j];
    }
    Console.WriteLine($"year {y} done");
}

// ---------- tail profile ----------
static int K(double q, double n) => (int)Math.Ceiling(q / 100.0 * n - 1e-9);
int atPos = Array.IndexOf(raw, "at"), salePos = Array.IndexOf(raw, "sale");
var years = Enumerable.Range(Y0, Y1 - Y0 + 1).ToArray();
var firstYear = rows.GroupBy(o => o.Gv).ToDictionary(g => g.Key, g => g.Min(o => o.Year));

// size group inside each year: 0 = assets missing or <= 0, 1 = smallest third, 2 = middle, 3 = largest third
var sizeGrp = new int[rows.Count];
foreach (var y in years)
{
    var valid = Enumerable.Range(0, rows.Count)
        .Where(i => rows[i].Year == y && !float.IsNaN(rows[i].Raw[atPos]) && rows[i].Raw[atPos] > 0)
        .OrderBy(i => rows[i].Raw[atPos]).ToArray();
    for (int r = 0; r < valid.Length; r++) sizeGrp[valid[r]] = 1 + Math.Min(2, r * 3 / valid.Length);
}
string[] sizeNames = { "assets missing/<=0", "smallest third", "middle third", "largest third" };
var testRows = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year >= Y0 && rows[i].Year <= Y1).ToArray();

foreach (var (nm, _, _) in modelDefs) Report(nm);

void Report(string nm)
{
    var tier = new int[rows.Count];
    var posPct = new double[rows.Count];
    foreach (var y in years)
    {
        var o = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year == y).OrderByDescending(i => scores[nm][i]).ToArray();
        int n = o.Length, k = K(20, n);
        for (int p = 0; p < n; p++) { tier[o[p]] = p < k ? 0 : p >= n - k ? 2 : 1; posPct[o[p]] = 100.0 * (p + 1) / n; }
    }
    string[] tn = { "top 20%", "middle 60%", "bottom 20%" };
    Console.WriteLine();
    Console.WriteLine($"===== {nm}: test years {Y0}-{Y1}, {testRows.Length} firm-years, {testRows.Count(i => rows[i].Label == 1)} labelled frauds =====");

    Console.WriteLine("-- 1. Fraud rate by size group alone (no model) --");
    for (int g = 0; g <= 3; g++)
    {
        var s = testRows.Where(i => sizeGrp[i] == g).ToArray();
        int f = s.Count(i => rows[i].Label == 1);
        Console.WriteLine($"{sizeNames[g],-20} n {s.Length,6}  frauds {f,4}  rate {(s.Length == 0 ? 0 : 100.0 * f / s.Length):F2}%");
    }

    Console.WriteLine("-- 2. Fraud rate by score tier inside each size group: n / frauds / rate --");
    for (int g = 0; g <= 3; g++)
    {
        var parts = new List<string>();
        for (int t = 0; t < 3; t++)
        {
            var s = testRows.Where(i => sizeGrp[i] == g && tier[i] == t).ToArray();
            int f = s.Count(i => rows[i].Label == 1);
            parts.Add($"{tn[t]}: {s.Length}/{f}/{(s.Length == 0 ? 0 : 100.0 * f / s.Length):F2}%");
        }
        Console.WriteLine($"{sizeNames[g],-20} {string.Join("  |  ", parts)}");
    }

    Console.WriteLine("-- 3. Size mix inside each score tier (share of firm-years) --");
    for (int t = 0; t < 3; t++)
    {
        var s = testRows.Where(i => tier[i] == t).ToArray();
        Console.WriteLine($"{tn[t],-11} " + string.Join("  ", Enumerable.Range(0, 4).Select(g => $"{sizeNames[g]} {100.0 * s.Count(i => sizeGrp[i] == g) / s.Length:F0}%")));
    }

    Console.WriteLine("-- 4. Profile by score band: median assets, median sales, mean share of 28 items missing, share assets missing, median years since first panel year --");
    foreach (var (lo, hi) in new[] { (0.0, 1.0), (1.0, 5.0), (5.0, 20.0), (20.0, 50.0), (50.0, 80.0), (80.0, 100.0) })
    {
        var s = testRows.Where(i => posPct[i] > lo && posPct[i] <= hi).ToArray();
        int f = s.Count(i => rows[i].Label == 1);
        double medAt = Med(s.Select(i => (double)rows[i].Raw[atPos]).Where(v => !double.IsNaN(v)));
        double medSale = Med(s.Select(i => (double)rows[i].Raw[salePos]).Where(v => !double.IsNaN(v)));
        double miss = s.Average(i => rows[i].Raw.Count(float.IsNaN) / (double)raw.Length);
        double atMiss = (double)s.Count(i => float.IsNaN(rows[i].Raw[atPos])) / s.Length;
        double age = Med(s.Select(i => (double)(rows[i].Year - firstYear[rows[i].Gv])));
        Console.WriteLine($"{lo,3:F0}-{hi,3:F0}%  n {s.Length,6}  frauds {f,3} ({100.0 * f / s.Length:F2}%)  assets {medAt,9:F0}  sales {medSale,9:F0}  missing {100 * miss:F0}%  assets missing {100 * atMiss:F0}%  age {age:F0}");
    }
}

static double Med(IEnumerable<double> v)
{
    var a = v.OrderBy(x => x).ToArray();
    return a.Length == 0 ? double.NaN : a[a.Length / 2];
}

// ---------- helpers (same as ModelPhaseB) ----------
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

// Weighted hits at each q (percent of firms reviewed), pooled over test years. w[i] = times row i is drawn.
// Ranking never changes, only the weights. Rev[q] = firms reviewed (weighted), Tot = weighted firm-years.
static (double[] H, double[] Rev, double Tot, double Fr) WeightedCurve(Dictionary<int, int[]> order, List<Obs> rs, double[] w, double[] qList)
{
    var H = new double[qList.Length];
    var Rev = new double[qList.Length];
    double tot = 0, fr = 0;
    foreach (var kv in order)
    {
        var o = kv.Value;
        double nb = 0;
        foreach (var i in o) nb += w[i];
        tot += nb;
        var k = qList.Select(q => Math.Ceiling(q / 100.0 * nb - 1e-9)).ToArray();
        for (int a = 0; a < qList.Length; a++) Rev[a] += k[a];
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
    return (H, Rev, tot, fr);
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
