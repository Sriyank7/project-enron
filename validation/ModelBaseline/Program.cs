using System.Globalization;
using Microsoft.ML;
using Microsoft.ML.Data;

string path = args.Length > 0 ? args[0]
    : @"C:\Users\SRIya\Documents\EnronData\data_FraudDetection_JAR2020.csv";
string[] ratioNames = { "dch_wc", "ch_rsst", "dch_rec", "dch_inv", "soft_assets", "ch_cs", "ch_cm",
                        "ch_roa", "issue", "bm", "dpi", "reoa", "EBIT", "ch_fcf" };
int F = ratioNames.Length;
if (F != Example.N) throw new InvalidOperationException("Feature count mismatch.");

var lines = File.ReadLines(path).ToList();
var header = lines[0].Split(',');
int Col(string name)
{
    int i = Array.IndexOf(header, name);
    if (i < 0) throw new InvalidOperationException($"Column '{name}' not found.");
    return i;
}
int iYear = Col("fyear"), iLabel = Col("misstate"), iCase = Col("p_aaer");
int[] iRatio = ratioNames.Select(name => Col(name)).ToArray();

var all = new List<Obs>();
foreach (var line in lines.Skip(1))
{
    var f = line.Split(',');
    var x = new double[F];
    for (int j = 0; j < F; j++)
        x[j] = double.TryParse(f[iRatio[j]], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
    string? caseId = f[iCase].Length == 0 ? null : f[iCase];
    all.Add(new Obs(int.Parse(f[iYear]), int.Parse(f[iLabel]), caseId, x));
}

var ml = new MLContext(seed: 0);
var withFix = Run(serialFix: true, print: true);
var noFix = Run(serialFix: false, print: false);

Console.WriteLine($"\nPooled 2003-2014, frauds {withFix.Frauds}");
Console.WriteLine($"Bao protocol : top1% {withFix.H1} ({100.0 * withFix.H1 / withFix.Frauds:F1}%), top5% {withFix.H5} ({100.0 * withFix.H5 / withFix.Frauds:F1}%), mean AUC {withFix.MeanAuc:F3}");
Console.WriteLine($"No serial fix: top1% {noFix.H1} ({100.0 * noFix.H1 / noFix.Frauds:F1}%), top5% {noFix.H5} ({100.0 * noFix.H5 / noFix.Frauds:F1}%), mean AUC {noFix.MeanAuc:F3}");
Console.WriteLine("Random picking: 1.0% and 5.0%, AUC 0.500");

(int Frauds, int H1, int H5, double MeanAuc) Run(bool serialFix, bool print)
{
    int frauds = 0, h1Total = 0, h5Total = 0;
    var aucs = new List<double>();
    if (print) Console.WriteLine("Year  Frauds | Top1%:   k hits | Top5%:   k hits |   AUC");

    for (int y = 2003; y <= 2014; y++)
    {
        // Train through year-2 (two-year gap), test on year y.
        var train = all.Where(o => o.Year >= 1991 && o.Year <= y - 2).ToList();
        var test = all.Where(o => o.Year == y).ToList();

        // Bao's serial-fraud rule: blank training frauds whose case also appears in the test year.
        var testCases = test.Where(o => o.Label == 1 && o.CaseId != null)
                            .Select(o => o.CaseId!).ToHashSet();
        var trainLabels = train.Select(o =>
            serialFix && o.Label == 1 && o.CaseId != null && testCases.Contains(o.CaseId) ? 0 : o.Label).ToArray();
        var testLabels = test.Select(o => o.Label).ToArray();

        // Label-free preprocessing, learned from training rows only.
        var xTrain = train.Select(o => (double[])o.X.Clone()).ToArray();
        var xTest = test.Select(o => (double[])o.X.Clone()).ToArray();
        for (int j = 0; j < F; j++)
        {
            double med = Quantile(xTrain.Select(r => r[j]).Where(v => !double.IsNaN(v)).OrderBy(v => v).ToArray(), 0.5);
            foreach (var r in xTrain) if (double.IsNaN(r[j])) r[j] = med;
            foreach (var r in xTest) if (double.IsNaN(r[j])) r[j] = med;

            var sorted = xTrain.Select(r => r[j]).OrderBy(v => v).ToArray();
            double lo = Quantile(sorted, 0.01), hi = Quantile(sorted, 0.99);
            foreach (var r in xTrain) r[j] = Math.Clamp(r[j], lo, hi);
            foreach (var r in xTest) r[j] = Math.Clamp(r[j], lo, hi);

            double mean = xTrain.Average(r => r[j]);
            double sd = Math.Sqrt(xTrain.Average(r => (r[j] - mean) * (r[j] - mean)));
            if (sd == 0) sd = 1;
            foreach (var r in xTrain) r[j] = (r[j] - mean) / sd;
            foreach (var r in xTest) r[j] = (r[j] - mean) / sd;
        }

        IDataView ToView(double[][] xs, int[] labels) =>
            ml.Data.LoadFromEnumerable(xs.Select((r, i) => new Example
            {
                Label = labels[i] == 1,
                Features = r.Select(v => (float)v).ToArray()
            }));

        var model = ml.BinaryClassification.Trainers
            .LbfgsLogisticRegression(labelColumnName: "Label", featureColumnName: "Features")
            .Fit(ToView(xTrain, trainLabels));
        var scored = model.Transform(ToView(xTest, testLabels));
        double[] scores = ml.Data.CreateEnumerable<Prediction>(scored, reuseRowObject: false)
                            .Select(p => (double)p.Score).ToArray();

        int n = test.Count, f = testLabels.Sum();
        int k1 = (int)Math.Round(n * 0.01), k5 = (int)Math.Round(n * 0.05);
        var order = Enumerable.Range(0, n).OrderByDescending(i => scores[i]).ToArray();
        int h1 = order.Take(k1).Count(i => testLabels[i] == 1);
        int h5 = order.Take(k5).Count(i => testLabels[i] == 1);
        double auc = Auc(scores, testLabels);

        if (print) Console.WriteLine($"{y}  {f,6} | {k1,10} {h1,4} | {k5,10} {h5,4} | {auc,6:F3}");
        frauds += f; h1Total += h1; h5Total += h5; aucs.Add(auc);
    }
    return (frauds, h1Total, h5Total, aucs.Average());
}

static double Quantile(double[] sorted, double q)
{
    double pos = q * (sorted.Length - 1);
    int lo = (int)Math.Floor(pos), hi = (int)Math.Ceiling(pos);
    return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
}

static double Auc(double[] s, int[] y)
{
    var idx = Enumerable.Range(0, s.Length).OrderBy(i => s[i]).ToArray();
    double rankSumPos = 0; int pos = 0, a = 0;
    while (a < idx.Length)
    {
        int b = a;
        while (b + 1 < idx.Length && s[idx[b + 1]] == s[idx[a]]) b++;
        double avgRank = (a + b) / 2.0 + 1;
        for (int k = a; k <= b; k++) if (y[idx[k]] == 1) { rankSumPos += avgRank; pos++; }
        a = b + 1;
    }
    long neg = s.Length - pos;
    return (rankSumPos - pos * (pos + 1) / 2.0) / ((double)pos * neg);
}

record Obs(int Year, int Label, string? CaseId, double[] X);

class Example
{
    public const int N = 14;
    public bool Label { get; set; }
    [VectorType(N)] public float[] Features { get; set; } = new float[N];
}

class Prediction { public float Score { get; set; } }