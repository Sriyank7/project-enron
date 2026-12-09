using System.Globalization;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.LightGbm;

// LightGBM walk-forward test, Bao et al. 2020 protocol.
// Settings below are FIXED IN ADVANCE. Do not change them after seeing test results.
const string CsvPath = @"C:\Users\SRIya\Documents\EnronData\data_FraudDetection_JAR2020.csv";
const int Leaves = 8, MinLeaf = 100, Trees = 300;
const double Lr = 0.05;

string[] raw = { "act", "ap", "at", "ceq", "che", "cogs", "csho", "dlc", "dltis", "dltt", "dp", "ib", "invt", "ivao", "ivst", "lct", "lt", "ni", "ppegt", "pstk", "re", "rect", "sale", "sstk", "txp", "txt", "xint", "prcc_f" };
string[] rat = { "dch_wc", "ch_rsst", "dch_rec", "dch_inv", "soft_assets", "ch_cs", "ch_cm", "ch_roa", "issue", "bm", "dpi", "reoa", "EBIT", "ch_fcf" };

var lines = File.ReadAllLines(CsvPath);
var header = lines[0].Split(',');
int Idx(string n) => Array.IndexOf(header, n);
int iYear = Idx("fyear"), iCase = Idx("p_aaer"), iLab = Idx("misstate");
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
        (int)P(f[iLab]),
        f[iCase].Length == 0 ? double.NaN : double.Parse(f[iCase], CultureInfo.InvariantCulture),
        iRaw.Select(i => P(f[i])).ToArray(),
        iRat.Select(i => P(f[i])).ToArray()));
}
Console.WriteLine($"Rows: {rows.Count}, frauds: {rows.Count(o => o.Label == 1)}");

var variants = new (string Name, bool UseRaw)[]
{
    ("A: 14 ratios", false),
    ("B: 28 raw items + 14 ratios", true),
};

foreach (var (name, useRaw) in variants)
{
    foreach (bool serialFix in new[] { true, false })
    {
        Console.WriteLine();
        Console.WriteLine($"=== {name} | serial-fraud fix: {(serialFix ? "ON" : "OFF")} ===");
        Console.WriteLine("Year    N  Frauds  Top1%  Top5%    AUC");
        int tF = 0, t1 = 0, t5 = 0; double aucSum = 0; int years = 0;

        for (int y = 2003; y <= 2014; y++)
        {
            var train = rows.Where(o => o.Year >= 1991 && o.Year <= y - 2).ToList();
            var test = rows.Where(o => o.Year == y).ToList();

            // Serial-fraud fix: blank training labels for cases that are also frauds in the test year.
            var testCases = new HashSet<double>(test.Where(o => o.Label == 1 && !double.IsNaN(o.CaseId)).Select(o => o.CaseId));
            var trainLabels = train.Select(o => (serialFix && o.Label == 1 && testCases.Contains(o.CaseId)) ? 0 : o.Label).ToArray();

            float[][] Feat(List<Obs> l) => l.Select(o => useRaw ? o.Raw.Concat(o.Rat).ToArray() : o.Rat).ToArray();
            var xTrain = Feat(train);
            var xTest = Feat(test);
            Preprocess(xTrain, xTest);   // label-free, uses training rows only

            int nf = xTrain[0].Length;
            var ml = new MLContext(seed: 1);
            var def = SchemaDefinition.Create(typeof(Example));
            def["Features"].ColumnType = new VectorDataViewType(NumberDataViewType.Single, nf);

            var trainEx = xTrain.Select((x, i) => new Example { Label = trainLabels[i] == 1, Features = x });
            var testEx = xTest.Select(x => new Example { Label = false, Features = x });
            var trainData = ml.Data.LoadFromEnumerable(trainEx, def);
            var testData = ml.Data.LoadFromEnumerable(testEx, def);

            var opts = new LightGbmBinaryTrainer.Options
            {
                LabelColumnName = "Label",
                FeatureColumnName = "Features",
                NumberOfLeaves = Leaves,
                MinimumExampleCountPerLeaf = MinLeaf,
                LearningRate = Lr,
                NumberOfIterations = Trees,
                NumberOfThreads = 1,
                Seed = 1,
            };
            var model = ml.BinaryClassification.Trainers.LightGbm(opts).Fit(trainData);
            var scores = ml.Data.CreateEnumerable<Prediction>(model.Transform(testData), reuseRowObject: false)
                                .Select(p => (double)p.Score).ToArray();

            int n = test.Count;
            int frauds = test.Count(o => o.Label == 1);
            var order = Enumerable.Range(0, n).OrderByDescending(i => scores[i]).ToArray();
            int k1 = (int)Math.Ceiling(0.01 * n), k5 = (int)Math.Ceiling(0.05 * n);
            int h1 = order.Take(k1).Count(i => test[i].Label == 1);
            int h5 = order.Take(k5).Count(i => test[i].Label == 1);
            double auc = Auc(test.Select(o => o.Label).ToArray(), scores);

            Console.WriteLine($"{y}  {n,5}  {frauds,6}  {h1,5}  {h5,5}  {auc,6:F3}");
            tF += frauds; t1 += h1; t5 += h5; aucSum += auc; years++;
        }
        Console.WriteLine($"POOLED: frauds {tF} | top1% {t1} ({100.0 * t1 / tF:F1}%) | top5% {t5} ({100.0 * t5 / tF:F1}%) | mean AUC {aucSum / years:F3}");
    }
}

// ---------- helpers ----------
static void Preprocess(float[][] train, float[][] test)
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
    }
}

static double Quantile(float[] sorted, double q)
{
    double pos = q * (sorted.Length - 1);
    int lo = (int)Math.Floor(pos), hi = (int)Math.Ceiling(pos);
    return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
}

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

record Obs(int Year, int Label, double CaseId, float[] Raw, float[] Rat);

class Example
{
    public bool Label { get; set; }
    public float[] Features { get; set; } = Array.Empty<float>();
}

class Prediction
{
    public float Score { get; set; }
}