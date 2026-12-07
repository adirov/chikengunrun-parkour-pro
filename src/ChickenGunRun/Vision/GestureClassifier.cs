using System.Text.Json;
using ChickenGunRun.Core;

namespace ChickenGunRun.Vision;

/// <summary>
/// Классификатор жестов. Если игрок прошёл калибровку, используется k ближайших соседей
/// по его собственным образцам (точнее). Иначе работают простые правила по форме руки.
/// </summary>
public sealed class GestureClassifier
{
    public sealed class Sample
    {
        public Gesture Gesture { get; set; }
        public float[] Vector { get; set; }
    }

    public sealed class CalibrationData
    {
        public List<Sample> Samples { get; set; } = new();
        public double CrMin { get; set; } = 133;
        public double CrMax { get; set; } = 173;
        public double CbMin { get; set; } = 77;
        public double CbMax { get; set; } = 127;
    }

    public CalibrationData Data { get; private set; } = new();
    public bool IsCalibrated => Data.Samples.Select(s => s.Gesture).Distinct().Count() >= 5;

    static string FilePath => Path.Combine(GameConfig.BaseDir, "calibration.json");

    public void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                Data = JsonSerializer.Deserialize<CalibrationData>(File.ReadAllText(FilePath), Json.Options) ?? new();
        }
        catch { Data = new(); }
    }

    public void Save() => File.WriteAllText(FilePath, JsonSerializer.Serialize(Data, Json.Options));

    public void ReplaceSamples(Gesture g, IEnumerable<float[]> vectors)
    {
        Data.Samples.RemoveAll(s => s.Gesture == g);
        Data.Samples.AddRange(vectors.Select(v => new Sample { Gesture = g, Vector = v }));
    }

    public Gesture Classify(HandFeatures f, out float confidence)
    {
        if (IsCalibrated) return Knn(f.ToVector(), out confidence);
        confidence = 0.6f;
        return Rules(f);
    }

    Gesture Knn(float[] v, out float confidence)
    {
        const int k = 5;
        var nearest = Data.Samples
            .Select(s => (s.Gesture, d: Distance(v, s.Vector)))
            .OrderBy(x => x.d).Take(k).ToList();
        if (nearest.Count == 0 || nearest[0].d > 1.6f) { confidence = 0; return Gesture.None; }
        var vote = nearest.GroupBy(x => x.Gesture)
            .Select(g => (g.Key, score: g.Sum(x => 1f / (0.05f + x.d))))
            .OrderByDescending(x => x.score).First();
        float total = nearest.Sum(x => 1f / (0.05f + x.d));
        confidence = vote.score / total;
        return confidence < 0.45f ? Gesture.None : vote.Key;
    }

    static float Distance(float[] a, float[] b)
    {
        float s = 0;
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            float d = (a[i] - b[i]) * HandFeatures.Weights[i];
            s += d * d;
        }
        return MathF.Sqrt(s);
    }

    /// <summary>Правила без калибровки. Грубые, но позволяют играть сразу.</summary>
    static Gesture Rules(HandFeatures f)
    {
        if (f.HasHole)
            return f.Aspect > 1.15 && f.RelArea > 0.06 ? Gesture.Heart : Gesture.Ok;

        switch (f.Fingers)
        {
            case 0:
                if (f.Vertical < -0.3 && f.Solidity < 0.85) return Gesture.ThumbDown;
                return f.Solidity > 0.8 ? Gesture.Fist : Gesture.Snap;
            case 1:
                if (f.Vertical < -0.2) return Gesture.ThumbDown;
                return f.Aspect < 0.65 ? Gesture.Point : Gesture.Snap;
            case 2:
                if (f.Spread > 95 || f.Aspect > 1.1) return Gesture.Shaka;
                if (f.Spread > 50) return Gesture.Rock;
                return Gesture.Victory;
            case 3:
                return f.Spread > 90 ? Gesture.Shaka : Gesture.Rock;
            default:
                return Gesture.None; // открытая ладонь = нейтральное положение
        }
    }
}
