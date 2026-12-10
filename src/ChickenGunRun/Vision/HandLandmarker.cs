using System.Runtime.InteropServices;
using OpenCvSharp;
using OpenCvSharp.Dnn;
using Size = OpenCvSharp.Size;

namespace ChickenGunRun.Vision;

/// <summary>Одна найденная рука: 21 точка скелета (x, y в пикселях кадра, z: глубина в тех же единицах).</summary>
public sealed class HandLandmarks
{
    public Point3f[] P = new Point3f[21];
    public float Score;
    internal Roi Roi;

    public Point2f Pt(int i) => new(P[i].X, P[i].Y);

    public Rect Box
    {
        get
        {
            float x0 = P.Min(p => p.X), y0 = P.Min(p => p.Y), x1 = P.Max(p => p.X), y1 = P.Max(p => p.Y);
            return new Rect((int)x0, (int)y0, (int)Math.Max(1, x1 - x0), (int)Math.Max(1, y1 - y0));
        }
    }

    /// <summary>Пары точек для рисования скелета.</summary>
    public static readonly (int a, int b)[] Bones =
    {
        (0,1),(1,2),(2,3),(3,4), (0,5),(5,6),(6,7),(7,8), (5,9),(9,10),(10,11),(11,12),
        (9,13),(13,14),(14,15),(15,16), (13,17),(0,17),(17,18),(18,19),(19,20)
    };
}

/// <summary>Повёрнутый квадрат на кадре, из которого вырезается рука для нейросети скелета.</summary>
internal struct Roi
{
    public float Cx, Cy, Size, Rotation; // Rotation в радианах
}

/// <summary>
/// Поиск рук маленькими нейросетями MediaPipe (ладонь 192x192 + скелет 224x224, формат ONNX,
/// запускаются через OpenCV DNN на процессоре). Чтобы не грузить слабый ноутбук, ладонь ищется
/// только когда руки потеряны (или раз в несколько кадров для второй руки), а найденная рука
/// дальше просто отслеживается по своему же скелету: это один быстрый прогон на кадр.
/// Модели: opencv_zoo (palm_detection_mediapipe, handpose_estimation_mediapipe), лицензия Apache 2.0.
/// </summary>
public sealed class HandLandmarker : IDisposable
{
    const int PalmInput = 192, LmInput = 224;
    const float PalmScoreThreshold = 0.55f, PalmNms = 0.3f, LmScoreThreshold = 0.6f;

    readonly Net _palm, _lm;
    readonly string[] _palmOut, _lmOut;
    readonly float[] _anchors; // x, y парами, 2016 штук
    readonly List<HandLandmarks> _tracked = new();
    int _frame;

    public int MaxHands { get; set; } = 2;

    public static string ModelDir => Path.Combine(AppContext.BaseDirectory, "Assets", "models");
    static string PalmPath => Path.Combine(ModelDir, "palm_detection_mediapipe_2023feb.onnx");
    static string LmPath => Path.Combine(ModelDir, "handpose_estimation_mediapipe_2023feb.onnx");

    public static bool ModelsExist => File.Exists(PalmPath) && File.Exists(LmPath);

    public HandLandmarker()
    {
        _palm = CvDnn.ReadNetFromOnnx(PalmPath) ?? throw new InvalidOperationException("palm model");
        _lm = CvDnn.ReadNetFromOnnx(LmPath) ?? throw new InvalidOperationException("landmark model");
        _palm.SetPreferableBackend(Backend.OPENCV); _palm.SetPreferableTarget(Target.CPU);
        _lm.SetPreferableBackend(Backend.OPENCV); _lm.SetPreferableTarget(Target.CPU);
        _palmOut = _palm.GetUnconnectedOutLayersNames();
        _lmOut = _lm.GetUnconnectedOutLayersNames();
        _anchors = MakeAnchors();
    }

    /// <summary>Якоря детектора ладони: сетка 24x24 по 2 и 12x12 по 6 (как в MediaPipe).</summary>
    static float[] MakeAnchors()
    {
        var a = new List<float>(2016 * 2);
        foreach (var (grid, per) in new[] { (24, 2), (12, 6) })
            for (int y = 0; y < grid; y++)
                for (int x = 0; x < grid; x++)
                    for (int k = 0; k < per; k++) { a.Add((x + 0.5f) / grid); a.Add((y + 0.5f) / grid); }
        return a.ToArray();
    }

    /// <summary>Находит руки на кадре (BGR). Кадр лучше давать 640x480: скелет вырезается из него.</summary>
    public List<HandLandmarks> Process(Mat bgr)
    {
        _frame++;
        var result = new List<HandLandmarks>();

        // 1. Отслеживаем уже найденные руки по их прошлому скелету
        foreach (var h in _tracked)
        {
            var nh = RunLandmarks(bgr, RoiFromLandmarks(h));
            if (nh != null) result.Add(nh);
        }

        // 2. Ищем новые ладони: сразу, если рук нет; раз в 4 кадра, если рук меньше максимума
        if (result.Count < MaxHands && (result.Count == 0 || _frame % 4 == 0))
        {
            foreach (var roi in DetectPalms(bgr))
            {
                if (result.Count >= MaxHands) break;
                if (result.Any(r => Inside(r, roi.Cx, roi.Cy))) continue;
                var nh = RunLandmarks(bgr, roi);
                if (nh != null) result.Add(nh);
            }
        }

        // 3. Две "руки" наложились на одну и ту же: оставляем более уверенную
        for (int i = result.Count - 1; i > 0; i--)
            for (int j = 0; j < i; j++)
                if (Dist(result[i].Pt(0), result[j].Pt(0)) < 0.35f * PalmSize(result[j])
                    && Dist(result[i].Pt(9), result[j].Pt(9)) < 0.35f * PalmSize(result[j]))
                {
                    if (result[i].Score > result[j].Score) result[j] = result[i];
                    result.RemoveAt(i);
                    break;
                }

        _tracked.Clear();
        _tracked.AddRange(result);
        return result;
    }

    static bool Inside(HandLandmarks h, float x, float y)
    {
        var b = h.Box;
        float m = Math.Max(b.Width, b.Height) * 0.15f;
        return x > b.X - m && x < b.Right + m && y > b.Y - m && y < b.Bottom + m;
    }

    public static float PalmSize(HandLandmarks h) => Math.Max(1f, Dist(h.Pt(0), h.Pt(9)));
    static float Dist(Point2f a, Point2f b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // ---------- Детектор ладони ----------

    List<Roi> DetectPalms(Mat bgr)
    {
        int w = bgr.Width, h = bgr.Height;
        float scale = (float)PalmInput / Math.Max(w, h);
        int rw = (int)Math.Round(w * scale), rh = (int)Math.Round(h * scale);
        int padX = (PalmInput - rw) / 2, padY = (PalmInput - rh) / 2;

        using var resized = new Mat();
        Cv2.Resize(bgr, resized, new Size(rw, rh), 0, 0, InterpolationFlags.Area);
        using var boxed = new Mat();
        Cv2.CopyMakeBorder(resized, boxed, padY, PalmInput - rh - padY, padX, PalmInput - rw - padX, BorderTypes.Constant, Scalar.Black);
        using var blob = ToNhwcBlob(boxed);

        _palm.SetInput(blob);
        var outs = _palmOut.Select(_ => new Mat()).ToArray();
        try
        {
            _palm.Forward(outs, _palmOut);
            // Выход: регрессия [1,2016,18] и оценки [1,2016,1]. Различаем по размеру.
            var reg = ReadFloats(outs.First(o => o.Total() == 2016 * 18));
            var scores = ReadFloats(outs.First(o => o.Total() == 2016));

            var cand = new List<(float score, float x0, float y0, float x1, float y1, float kx0, float ky0, float kx2, float ky2)>();
            for (int i = 0; i < 2016; i++)
            {
                float s = 1f / (1f + MathF.Exp(-scores[i]));
                if (s < PalmScoreThreshold) continue;
                int o = i * 18;
                float ax = _anchors[i * 2], ay = _anchors[i * 2 + 1];
                float cx = reg[o] / PalmInput + ax, cy = reg[o + 1] / PalmInput + ay;
                float bw = reg[o + 2] / PalmInput, bh = reg[o + 3] / PalmInput;
                // в пиксели исходного кадра
                float X(float nx) => (nx * PalmInput - padX) / scale;
                float Y(float ny) => (ny * PalmInput - padY) / scale;
                cand.Add((s, X(cx - bw / 2), Y(cy - bh / 2), X(cx + bw / 2), Y(cy + bh / 2),
                    X(reg[o + 4] / PalmInput + ax), Y(reg[o + 5] / PalmInput + ay),     // точка 0: основание ладони
                    X(reg[o + 8] / PalmInput + ax), Y(reg[o + 9] / PalmInput + ay)));   // точка 2: основание среднего пальца
            }

            // NMS
            cand.Sort((a, b) => b.score.CompareTo(a.score));
            var keep = new List<Roi>();
            var kept = new List<(float x0, float y0, float x1, float y1)>();
            foreach (var c in cand)
            {
                bool overlap = false;
                foreach (var k in kept)
                {
                    float ix = Math.Max(0, Math.Min(c.x1, k.x1) - Math.Max(c.x0, k.x0));
                    float iy = Math.Max(0, Math.Min(c.y1, k.y1) - Math.Max(c.y0, k.y0));
                    float inter = ix * iy;
                    float uni = (c.x1 - c.x0) * (c.y1 - c.y0) + (k.x1 - k.x0) * (k.y1 - k.y0) - inter;
                    if (uni > 0 && inter / uni > PalmNms) { overlap = true; break; }
                }
                if (overlap) continue;
                kept.Add((c.x0, c.y0, c.x1, c.y1));

                // ладонь -> квадрат для скелета (параметры MediaPipe: сдвиг -0.5, увеличение 2.6)
                float rot = NormalizeAngle(MathF.PI / 2 - MathF.Atan2(-(c.ky2 - c.ky0), c.kx2 - c.kx0));
                float size = Math.Max(c.x1 - c.x0, c.y1 - c.y0);
                float bcx = (c.x0 + c.x1) / 2, bcy = (c.y0 + c.y1) / 2;
                const float shiftY = -0.5f;
                bcx += -size * shiftY * MathF.Sin(rot);
                bcy += size * shiftY * MathF.Cos(rot);
                keep.Add(new Roi { Cx = bcx, Cy = bcy, Size = size * 2.6f, Rotation = rot });
                if (keep.Count >= MaxHands) break;
            }
            return keep;
        }
        finally { foreach (var o in outs) o.Dispose(); }
    }

    // ---------- Скелет руки ----------

    HandLandmarks RunLandmarks(Mat bgr, Roi roi)
    {
        if (roi.Size < 16) return null;
        // Матрица "пиксель вырезки -> пиксель кадра" (повёрнутый квадрат)
        float k = roi.Size / LmInput, c = MathF.Cos(roi.Rotation) * k, s = MathF.Sin(roi.Rotation) * k;
        float half = LmInput / 2f;
        float tx = roi.Cx - (c * half - s * half), ty = roi.Cy - (s * half + c * half);
        using var m = new Mat(2, 3, MatType.CV_64FC1);
        m.Set(0, 0, (double)c); m.Set(0, 1, (double)-s); m.Set(0, 2, (double)tx);
        m.Set(1, 0, (double)s); m.Set(1, 1, (double)c); m.Set(1, 2, (double)ty);

        using var crop = new Mat();
        Cv2.WarpAffine(bgr, crop, m, new Size(LmInput, LmInput),
            InterpolationFlags.Linear | InterpolationFlags.WarpInverseMap, BorderTypes.Constant, Scalar.Black);
        using var blob = ToNhwcBlob(crop);

        _lm.SetInput(blob);
        var outs = _lmOut.Select(_ => new Mat()).ToArray();
        try
        {
            _lm.Forward(outs, _lmOut);
            // Выходы: экранные точки (63), уверенность (1), правая/левая (1), мировые точки (63).
            // Экранные точки идут первыми среди выходов размера 63 (как в примере opencv_zoo).
            float conf = ReadFloats(outs[1])[0];
            if (outs[1].Total() != 1 || outs[0].Total() != 63) // на случай другого порядка выходов
            {
                var ones = outs.Where(o => o.Total() == 1).ToArray();
                conf = ones.Length > 0 ? ReadFloats(ones[0])[0] : 0;
            }
            if (conf < LmScoreThreshold) return null;
            var lm = ReadFloats(outs.First(o => o.Total() == 63));

            var hand = new HandLandmarks { Score = conf };
            for (int i = 0; i < 21; i++)
            {
                float u = lm[i * 3], v = lm[i * 3 + 1], z = lm[i * 3 + 2];
                hand.P[i] = new Point3f(c * u - s * v + tx, s * u + c * v + ty, z * k);
            }
            hand.Roi = roi;
            return hand;
        }
        finally { foreach (var o in outs) o.Dispose(); }
    }

    /// <summary>Следующий квадрат для руки по её скелету (как в MediaPipe: поворот запястье -> средний палец, x2, сдвиг -0.1).</summary>
    static Roi RoiFromLandmarks(HandLandmarks h)
    {
        var p0 = h.Pt(0);
        // направление: запястье -> среднее между основаниями указательного, безымянного и среднего
        var p9 = h.Pt(9); var p5 = h.Pt(5); var p13 = h.Pt(13);
        float mx = ((p5.X + p13.X) / 2 + p9.X) / 2, my = ((p5.Y + p13.Y) / 2 + p9.Y) / 2;
        float rot = NormalizeAngle(MathF.PI / 2 - MathF.Atan2(-(my - p0.Y), mx - p0.X));
        float cs = MathF.Cos(rot), sn = MathF.Sin(rot);

        int[] ids = { 0, 1, 2, 3, 5, 6, 9, 10, 13, 14, 17, 18 };
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (int i in ids)
        {
            // в систему координат руки (обратный поворот)
            float x = h.P[i].X, y = h.P[i].Y;
            float rx = cs * x + sn * y, ry = -sn * x + cs * y;
            minX = Math.Min(minX, rx); maxX = Math.Max(maxX, rx);
            minY = Math.Min(minY, ry); maxY = Math.Max(maxY, ry);
        }
        float w = maxX - minX, hh = maxY - minY;
        float lcx = (minX + maxX) / 2, lcy = (minY + maxY) / 2 - 0.1f * hh;
        return new Roi
        {
            Cx = cs * lcx - sn * lcy,
            Cy = sn * lcx + cs * lcy,
            Size = Math.Max(w, hh) * 2.0f,
            Rotation = rot
        };
    }

    static float NormalizeAngle(float a) => a - 2 * MathF.PI * MathF.Floor((a + MathF.PI) / (2 * MathF.PI));

    /// <summary>BGR 8 бит -> RGB float 0..1 в форме [1, H, W, 3] (так ждут модели MediaPipe).</summary>
    static Mat ToNhwcBlob(Mat bgr)
    {
        using var rgb = new Mat();
        Cv2.CvtColor(bgr, rgb, ColorConversionCodes.BGR2RGB);
        var f = new Mat();
        rgb.ConvertTo(f, MatType.CV_32FC3, 1.0 / 255);
        var blob = f.Reshape(1, 1, bgr.Height, bgr.Width, 3);
        var copy = blob.Clone(); // отдельная память, чтобы f можно было освободить
        blob.Dispose(); f.Dispose();
        return copy;
    }

    static float[] ReadFloats(Mat m)
    {
        var a = new float[m.Total()];
        if (a.Length == 0) return a;
        using var cont = m.IsContinuous() ? null : m.Clone();
        Marshal.Copy((cont ?? m).Data, a, 0, a.Length);
        return a;
    }

    public void Dispose()
    {
        _palm?.Dispose();
        _lm?.Dispose();
    }
}
