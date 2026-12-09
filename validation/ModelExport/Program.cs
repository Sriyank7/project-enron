using System.Globalization;
using System.Text.Json;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.LightGbm;

// Phase G data export. Re-runs the two models that stay in the product (logit14, lgbmB) under the SAME
// protocol and code as ModelPhaseB, then writes everything the dashboard needs to one JSON file.
// Nothing in the dashboard is typed in by hand: every number comes from this file.
//   Models:   logit14 = logistic regression, 14 ratios | lgbmB = LightGBM, 28 raw items + 14 ratios
//   Protocol: walk-forward 2003-2014, train 1991..(year-2), serial-fraud fix on, label-free preprocessing.
//   Check:    the top 1% / top 5% hit counts must equal the canonical table in docs/RESEARCH.md
//             (logit14 12 / 42, lgbmB 15 / 46). The result is written to meta.reproducesCanonical.
// Trajectory features and the ensemble are not exported: they failed the adoption rule (Phase B).
const string CsvPath = @"C:\Users\SRIya\Documents\EnronData\data_FraudDetection_JAR2020.csv";
const string OutPath = @"C:\Users\SRIya\Documents\ProjectEnron\dashboard\EnronDashboard\data\results.json";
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

// ---------- per-year orderings (highest score first; ties keep file order, as in ModelPhaseB) ----------
var years = Enumerable.Range(Y0, Y1 - Y0 + 1).ToArray();
var orders = new Dictionary<string, Dictionary<int, int[]>>();
foreach (var (nm, _, _) in modelDefs)
{
    orders[nm] = new Dictionary<int, int[]>();
    foreach (var y in years)
        orders[nm][y] = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year == y).OrderByDescending(i => scores[nm][i]).ToArray();
}

static int K(double q, double n) => (int)Math.Ceiling(q / 100.0 * n - 1e-9);

// ---------- point-estimate curves, per model and year ----------
var yearInfo = new List<object>();
foreach (var y in years)
{
    var o = orders["lgbmB"][y];
    yearInfo.Add(new
    {
        year = y,
        n = o.Length,
        frauds = o.Count(i => rows[i].Label == 1),
        reviewed = qs.Select(q => K(q, o.Length)).ToArray(),
    });
}

var pooledHits = new Dictionary<string, int[]>();
var modelOut = new List<object>();
double[] ones = new double[rows.Count];
Array.Fill(ones, 1.0);

// ---------- cluster bootstrap: resample whole firms (gvkey), same draws as ModelPhaseB ----------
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
var bootHits = modelDefs.ToDictionary(m => m.Name, m => new int[Boot][]);
var bootRev = new int[Boot][];
var bootTot = new int[Boot];
var bootFr = new int[Boot];
for (int b = 0; b < Boot; b++)
{
    var cnt = new int[G];
    for (int g = 0; g < G; g++) cnt[rng.Next(G)]++;
    var w = new double[rows.Count];
    for (int i = 0; i < rows.Count; i++)
        if (rows[i].Year >= Y0 && rows[i].Year <= Y1) w[i] = cnt[gcode[i]];
    foreach (var (nm, _, _) in modelDefs)
    {
        var (h, rev, tot, fr) = WeightedCurve(orders[nm], rows, w, bootQs);
        bootHits[nm][b] = h.Select(v => (int)Math.Round(v)).ToArray();
        if (nm == "logit14")
        {
            bootRev[b] = rev.Select(v => (int)Math.Round(v)).ToArray();
            bootTot[b] = (int)Math.Round(tot);
            bootFr[b] = (int)Math.Round(fr);
        }
    }
}

// ---------- assemble ----------
bool canon = true;
var expected = new Dictionary<string, (int H1, int H5)> { ["logit14"] = (12, 42), ["lgbmB"] = (15, 46) };
int totalFr = years.Sum(y => orders["lgbmB"][y].Count(i => rows[i].Label == 1));
int totalN = years.Sum(y => orders["lgbmB"][y].Length);

foreach (var (nm, label, _) in modelDefs)
{
    var curves = new Dictionary<string, int[]>();
    var flagged = new Dictionary<string, int[]>();
    var frauds = new Dictionary<string, int[]>();
    foreach (var y in years)
    {
        var o = orders[nm][y];
        var fraudPos = new List<int>();
        for (int r = 0; r < o.Length; r++) if (rows[o[r]].Label == 1) fraudPos.Add(r);
        curves[y.ToString()] = qs.Select(q => { int k = K(q, o.Length); return fraudPos.Count(p => p < k); }).ToArray();

        int top = K(5, o.Length);
        var fl = new List<int>();
        for (int r = 0; r < top; r++) { fl.Add(rows[o[r]].Gv); fl.Add(rows[o[r]].Label); }
        flagged[y.ToString()] = fl.ToArray();

        var fp = new List<int>();
        foreach (var p in fraudPos) { fp.Add(rows[o[p]].Gv); fp.Add(p + 1); }
        frauds[y.ToString()] = fp.ToArray();
    }

    int iq1 = Array.IndexOf(bootQs, 1.0), iq5 = Array.IndexOf(bootQs, 5.0);
    int fi1 = Array.IndexOf(qs, 1.0), fi5 = Array.IndexOf(qs, 5.0);
    int h1 = years.Sum(y => curves[y.ToString()][fi1]);
    int h5 = years.Sum(y => curves[y.ToString()][fi5]);
    var s1 = Enumerable.Range(0, Boot).Select(b => (double)bootHits[nm][b][iq1] / bootFr[b]).OrderBy(v => v).ToArray();
    var s5 = Enumerable.Range(0, Boot).Select(b => (double)bootHits[nm][b][iq5] / bootFr[b]).OrderBy(v => v).ToArray();
    bool ok = h1 == expected[nm].H1 && h5 == expected[nm].H5;
    if (!ok) canon = false;
    Console.WriteLine($"{nm}: top1% {h1} (canonical {expected[nm].H1}), top5% {h5} (canonical {expected[nm].H5}) -> {(ok ? "MATCH" : "DIFFERS")}");

    modelOut.Add(new
    {
        id = nm,
        label,
        curves,
        flagged,
        frauds,
        headline = new
        {
            frauds = totalFr,
            hits1 = h1,
            hits5 = h5,
            lo1 = Pct(s1, 0.025),
            hi1 = Pct(s1, 0.975),
            lo5 = Pct(s5, 0.025),
            hi5 = Pct(s5, 0.975),
        },
        bootHits = bootHits[nm],
    });
}

var result = new
{
    meta = new
    {
        generatedUtc = DateTime.UtcNow.ToString("o"),
        source = "Bao et al. (JAR 2020) public panel, data_FraudDetection_JAR2020.csv",
        testYears = years,
        firmYears = totalN,
        frauds = totalFr,
        baseRate = (double)totalFr / totalN,
        protocol = "Walk-forward. Train on 1991 to test year minus 2; serial-fraud fix on; label-free preprocessing fitted on training rows only. LightGBM fixed in advance: 8 leaves, 100 rows min per leaf, learning rate 0.05, 300 trees.",
        bootstrap = new { resamples = Boot, seed = BootSeed, unit = "firm (gvkey)" },
        reproducesCanonical = canon,
        canonicalNote = "Top 1% / top 5% hits must equal the table in docs/RESEARCH.md: logit14 12/42, lgbmB 15/46.",
    },
    qs,
    bootQs,
    years = yearInfo,
    models = modelOut,
    boot = new { rev = bootRev, tot = bootTot, fr = bootFr },
};

Directory.CreateDirectory(Path.GetDirectoryName(OutPath)!);
File.WriteAllText(OutPath, JsonSerializer.Serialize(result));
Console.WriteLine($"Wrote {OutPath} ({new FileInfo(OutPath).Length / 1024} KB). Reproduces canonical table: {canon}");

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
