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
        /// <summary>Образцы для лёгкого режима (форма контура руки).</summary>
        public List<Sample> Samples { get; set; } = new();
        /// <summary>Образцы для режима нейросети (поза скелета руки).</summary>
        public List<Sample> LmSamples { get; set; } = new();
        /// <summary>Цвет кожи задан вручную в калибровке (иначе он берётся с лица автоматически).</summary>
        public bool SkinSampled { get; set; }
        public double CrMin { get; set; } = 133;
        public double CrMax { get; set; } = 173;
        public double CbMin { get; set; } = 77;
        public double CbMax { get; set; } = 127;
    }

    public CalibrationData Data { get; private set; } = new();
    /// <summary>true: руки ищет нейросеть (скелет), false: лёгкий режим по цвету кожи. Ставит CameraService.</summary>
    public volatile bool Neuro;
    List<Sample> Active => Neuro ? Data.LmSamples : Data.Samples;
    public bool IsCalibrated => Active.Select(s => s.Gesture).Distinct().Count() >= 5;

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
        // новый список вместо правки старого: поток камеры может читать его прямо сейчас
        var list = Active.Where(s => s.Gesture != g).ToList();
        list.AddRange(vectors.Select(v => new Sample { Gesture = g, Vector = v }));
        if (Neuro) Data.LmSamples = list; else Data.Samples = list;
    }

    public void ClearSamples()
    {
        if (Neuro) Data.LmSamples = new(); else Data.Samples = new();
    }

    public Gesture Classify(HandFeatures f, out float confidence)
    {
        var samples = Data.Samples;
        if (samples.Select(s => s.Gesture).Distinct().Count() >= 5)
            return Knn(samples, f.ToVector(), HandFeatures.Weights, 1.6f, out confidence);
        confidence = 0.6f;
        return Rules(f);
    }

    /// <summary>
    /// Жест по скелету руки. Основа: правила по пальцам, они работают без калибровки.
    /// Калибровка только уточняет: если поза очень похожа на записанный образец игрока,
    /// верим образцу (так игра привыкает к тому, как именно он складывает пальцы).
    /// </summary>
    public Gesture Classify(LandmarkGestures.Pose p)
    {
        var rule = LandmarkGestures.Classify(p);
        var samples = Data.LmSamples;
        if (samples.Select(s => s.Gesture).Distinct().Count() < 5) return rule;
        var knn = Knn(samples, p.Vector, LandmarkGestures.Weights, 0.55f, out float conf);
        if (knn == rule || knn == Gesture.Heart) return rule;
        if (rule == Gesture.None) return conf >= 0.7f ? knn : Gesture.None;
        // правило и образцы спорят: образцам верим только при полной уверенности
        return conf >= 0.9f ? knn : rule;
    }

    static Gesture Knn(List<Sample> samples, float[] v, float[] weights, float maxDistance, out float confidence)
    {
        const int k = 5;
        var nearest = samples
            .Select(s => (s.Gesture, d: Distance(v, s.Vector, weights)))
            .OrderBy(x => x.d).Take(k).ToList();
        if (nearest.Count == 0 || nearest[0].d > maxDistance) { confidence = 0; return Gesture.None; }
        var vote = nearest.GroupBy(x => x.Gesture)
            .Select(g => (g.Key, score: g.Sum(x => 1f / (0.05f + x.d))))
            .OrderByDescending(x => x.score).First();
        float total = nearest.Sum(x => 1f / (0.05f + x.d));
        confidence = vote.score / total;
        return confidence < 0.45f ? Gesture.None : vote.Key;
    }

    static float Distance(float[] a, float[] b, float[] weights)
    {
        if (a.Length != b.Length) return float.MaxValue; // образец от другого режима
        float s = 0;
        for (int i = 0; i < a.Length; i++)
        {
            float d = (a[i] - b[i]) * weights[i];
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
