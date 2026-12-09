using System.Globalization;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.LightGbm;

// Gate 1 extras: (1) Altman Z and Z'' on the same test years, (2) random 5-fold split vs the honest walk-forward numbers.
// Settings are fixed in advance. Do not change them after seeing results.
const string CsvPath = @"C:\Users\SRIya\Documents\EnronData\data_FraudDetection_JAR2020.csv";
const int Leaves = 8, MinLeaf = 100, Trees = 300;
const double Lr = 0.05;

string[] raw = { "act","ap","at","ceq","che","cogs","csho","dlc","dltis","dltt","dp","ib","invt","ivao","ivst","lct","lt","ni","ppegt","pstk","re","rect","sale","sstk","txp","txt","xint","prcc_f" };
string[] rat = { "dch_wc","ch_rsst","dch_rec","dch_inv","soft_assets","ch_cs","ch_cm","ch_roa","issue","bm","dpi","reoa","EBIT","ch_fcf" };

var lines = File.ReadAllLines(CsvPath);
var header = lines[0].Split(',');
int Idx(string n) => Array.IndexOf(header, n);
int iYear = Idx("fyear"), iLab = Idx("misstate");
int[] iRaw = raw.Select(Idx).ToArray();
int[] iRat = rat.Select(Idx).ToArray();
var rawPos = raw.Select((n, i) => (n, i)).ToDictionary(t => t.n, t => t.i);

static float P(string s) => s.Length == 0 ? float.NaN : float.Parse(s, CultureInfo.InvariantCulture);

var rows = new List<Obs>();
for (int r = 1; r < lines.Length; r++)
{
    if (lines[r].Length == 0) continue;
    var f = lines[r].Split(',');
    rows.Add(new Obs(
        int.Parse(f[iYear], CultureInfo.InvariantCulture),
        (int)P(f[iLab]),
        iRaw.Select(i => P(f[i])).ToArray(),
        iRat.Select(i => P(f[i])).ToArray()));
}
Console.WriteLine($"Rows: {rows.Count}, frauds: {rows.Count(o => o.Label == 1)}");

// ---------- Part 1: Altman ----------
// Z   = 1.2*WC/TA + 1.4*RE/TA + 3.3*EBIT/TA + 0.6*MVE/TL + 1.0*Sales/TA
// Z'' = 6.56*WC/TA + 3.26*RE/TA + 6.72*EBIT/TA + 1.05*BookEquity/TL
// EBIT = ni + xint + txt. Low Z means distress, so "risky" score = -Z.
double AltmanScore(Obs o, bool zDoublePrime, int sign)
{
    double G(string n) => o.Raw[rawPos[n]];
    double at = G("at"), lt = G("lt");
    if (double.IsNaN(at) || double.IsNaN(lt) || at == 0 || lt == 0) return -1e18;
    double wc = G("act") - G("lct"), ebit = G("ni") + G("xint") + G("txt"), re = G("re");
    double z = zDoublePrime
        ? 6.56 * wc / at + 3.26 * re / at + 6.72 * ebit / at + 1.05 * G("ceq") / lt
        : 1.2 * wc / at + 1.4 * re / at + 3.3 * ebit / at + 0.6 * (G("csho") * G("prcc_f")) / lt + 1.0 * G("sale") / at;
    return double.IsFinite(z) ? sign * z : -1e18;
}

Console.WriteLine();
Console.WriteLine("=== Part 1: Altman (test years 2003-2014, no training involved) ===");
PrintRow("Altman Z   (low Z = risky, as designed)", Capture(rows, rows.Select(o => AltmanScore(o, false, -1)).ToArray()));
PrintRow("Altman Z'' (low Z = risky, as designed)", Capture(rows, rows.Select(o => AltmanScore(o, true, -1)).ToArray()));
PrintRow("Altman Z   REVERSED (post-hoc, not a model)", Capture(rows, rows.Select(o => AltmanScore(o, false, +1)).ToArray()));
PrintRow("Altman Z'' REVERSED (post-hoc, not a model)", Capture(rows, rows.Select(o => AltmanScore(o, true, +1)).ToArray()));

// ---------- Part 2: random 5-fold split ----------
Console.WriteLine();
Console.WriteLine("=== Part 2: RANDOM 5-fold split, rows 1991-2014, out-of-fold scores, no serial-fraud fix ===");
Console.WriteLine("(Honest walk-forward for comparison: logistic 14 / 40 / 0.720, LightGBM 28 raw + 14 ratios 13 / 50 / 0.711)");
var pool = rows.Where(o => o.Year >= 1991 && o.Year <= 2014).ToList();

foreach (int seed in new[] { 1, 2, 3 })
{
    var rnd = new Random(seed);
    var fold = pool.Select(_ => rnd.Next(5)).ToArray();
    foreach (var (name, useRaw, logistic) in new[] { ("Logistic, 14 ratios", false, true), ("LightGBM, 28 raw + 14 ratios", true, false) })
    {
        var oof = new double[pool.Count];
        for (int k = 0; k < 5; k++)
        {
            var trIdx = Enumerable.Range(0, pool.Count).Where(i => fold[i] != k).ToArray();
            var teIdx = Enumerable.Range(0, pool.Count).Where(i => fold[i] == k).ToArray();
            float[] Feat(Obs o) => useRaw ? o.Raw.Concat(o.Rat).ToArray() : (float[])o.Rat.Clone();   // always a copy
            var xTr = trIdx.Select(i => Feat(pool[i])).ToArray();
            var xTe = teIdx.Select(i => Feat(pool[i])).ToArray();
            var yTr = trIdx.Select(i => pool[i].Label == 1).ToArray();
            Preprocess(xTr, xTe, standardize: logistic);
            var sc = FitAndScore(xTr, yTr, xTe, logistic);
            for (int j = 0; j < teIdx.Length; j++) oof[teIdx[j]] = sc[j];
        }
        PrintRow($"seed {seed} | {name}", Capture(pool, oof));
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
        var vals = train.Select(r => r[j]).Where(v => !float.IsNaN(v)).OrderBy(v => v).ToArray();
        float med = (float)Quantile(vals, 0.5);
        float lo = (float)Quantile(vals, 0.01), hi = (float)Quantile(vals, 0.99);
        foreach (var set in new[] { train, test })
            foreach (var r in set)
            {
                float v = float.IsNaN(r[j]) ? med : r[j];
                r[j] = Math.Min(Math.Max(v, lo), hi);
            }
        if (standardize)
        {
            double mean = train.Average(r => (double)r[j]);
            double sd = Math.Sqrt(train.Average(r => ((double)r[j] - mean) * ((double)r[j] - mean)));
            if (sd < 1e-12) sd = 1;
            foreach (var set in new[] { train, test })
                foreach (var r in set) r[j] = (float)((r[j] - mean) / sd);
        }
    }
}

static double Quantile(float[] sorted, double q)
{
    double pos = q * (sorted.Length - 1);
    int lo = (int)Math.Floor(pos), hi = (int)Math.Ceiling(pos);
    return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
}

// Per test year 2003-2014: top 1% and top 5% hits, plus AUC. Pooled across years.
static (int Frauds, int Top1, int Top5, double Auc) Capture(List<Obs> rows, double[] score)
{
    int fr = 0, t1 = 0, t5 = 0; double aucSum = 0; int years = 0;
    for (int y = 2003; y <= 2014; y++)
    {
        var idx = Enumerable.Range(0, rows.Count).Where(i => rows[i].Year == y).ToArray();
        int n = idx.Length;
        var order = idx.OrderByDescending(i => score[i]).ToArray();
        int k1 = (int)Math.Ceiling(0.01 * n), k5 = (int)Math.Ceiling(0.05 * n);
        fr += idx.Count(i => rows[i].Label == 1);
        t1 += order.Take(k1).Count(i => rows[i].Label == 1);
        t5 += order.Take(k5).Count(i => rows[i].Label == 1);
        aucSum += Auc(idx.Select(i => rows[i].Label).ToArray(), idx.Select(i => score[i]).ToArray());
        years++;
    }
    return (fr, t1, t5, aucSum / years);
}

static void PrintRow(string label, (int Frauds, int Top1, int Top5, double Auc) c) =>
    Console.WriteLine($"{label,-48} frauds {c.Frauds} | top1% {c.Top1} ({100.0 * c.Top1 / c.Frauds:F1}%) | top5% {c.Top5} ({100.0 * c.Top5 / c.Frauds:F1}%) | mean AUC {c.Auc:F3}");

static double Auc(int[] y, double[] s)
{
    int n = y.Length;
    var idx = Enumerable.Range(0, n).OrderBy(i => s[i]).ToArray();
    var rank = new double[n];
    for (int a = 0; a < n;)
    {
        int b = a;
        while (b + 1 < n && s[idx[b + 1]] == s[idx[a]]) b++;
        double avg = (a + b) / 2.0 + 1;
        for (int k = a; k <= b; k++) rank[idx[k]] = avg;
        a = b + 1;
    }
    double n1 = y.Count(v => v == 1), n0 = n - n1;
    double sumPos = Enumerable.Range(0, n).Where(i => y[i] == 1).Sum(i => rank[i]);
    return (sumPos - n1 * (n1 + 1) / 2) / (n1 * n0);
}

record Obs(int Year, int Label, float[] Raw, float[] Rat);

class Example
{
    public bool Label { get; set; }
    public float[] Features { get; set; } = Array.Empty<float>();
}

class Prediction
{
    public float Score { get; set; }
}
