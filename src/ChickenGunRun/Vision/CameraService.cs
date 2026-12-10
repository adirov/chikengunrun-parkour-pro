using System.Diagnostics;
using ChickenGunRun.Core;
using OpenCvSharp;
using OpenCvSharp.Extensions;
using Size = OpenCvSharp.Size;
using Point = OpenCvSharp.Point;
using Rect = OpenCvSharp.Rect;

namespace ChickenGunRun.Vision;

/// <summary>Что камера видит прямо сейчас. Копия отдаётся игре каждый кадр.</summary>
public sealed class VisionSnapshot
{
    public bool CameraOk;
    public bool PlayerVisible;
    public int Hands;
    public Gesture[] HandGestures = Array.Empty<Gesture>();
    public HandFeatures[] Features = Array.Empty<HandFeatures>();
    public HandFeatures Combined;        // обе руки вместе (для 🫶), только лёгкий режим
    /// <summary>Вектор признаков каждой руки для калибровки (свой в каждом режиме).</summary>
    public float[][] Vectors = Array.Empty<float[]>();
    public float[] CombinedVector;
    /// <summary>true: руки ищет нейросеть, false: лёгкий режим по цвету кожи.</summary>
    public bool Neuro;
    public double Fps;
}

/// <summary>
/// Захват и обработка камеры в отдельном потоке. Два режима:
/// 1) нейросеть: маленькие модели MediaPipe находят скелет руки (21 точка), жест считается
///    по пальцам. Не зависит от света, фона и цвета кожи;
/// 2) лёгкий: кадр 320x240, цвет кожи в YCrCb, контуры, выпуклая оболочка. Запасной вариант
///    для совсем слабого ноутбука (VisionMode в config.json).
/// Лицо ищется каскадом Хаара раз в несколько кадров.
/// </summary>
public sealed class CameraService : IDisposable
{
    readonly GameConfig _cfg;
    readonly GestureClassifier _classifier;
    Thread _thread;
    volatile bool _running;
    readonly object _lock = new();
    Bitmap _preview;
    VisionSnapshot _snap = new();
    CascadeClassifier _face;
    Rect? _lastFace;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _lastFaceSeen = -10, _lastHandsSeen = -10;
    HandLandmarker _landmarker;
    double _neuroMs;            // среднее время нейросети на кадр
    int _neuroFrames;
    double _autoCr, _autoCb;    // цвет кожи с лица (лёгкий режим)

    /// <summary>Работает ли сейчас режим нейросети.</summary>
    public bool Neuro => _landmarker != null;

    /// <summary>Если true, калибровка цвета кожи берёт пробу из рамки в центре кадра.</summary>
    public volatile bool SampleSkinRequested;
    public static readonly Rect SkinSampleBox = new(130, 90, 60, 60);

    public bool Started => _running;

    public CameraService(GameConfig cfg, GestureClassifier classifier)
    {
        _cfg = cfg;
        _classifier = classifier;
        var cascade = Path.Combine(GameConfig.BaseDir, "Assets", "haarcascade_frontalface_default.xml");
        try { if (File.Exists(cascade)) _face = new CascadeClassifier(cascade); }
        catch { _face = null; /* нет OpenCV или файла: игрока определяем по рукам */ }

        if (!string.Equals(cfg.VisionMode, "light", StringComparison.OrdinalIgnoreCase) && HandLandmarker.ModelsExist)
        {
            try
            {
                _landmarker = new HandLandmarker();
                // Нейросети оставляем половину ядер, остальное нужно самой игре
                Cv2.SetNumThreads(Math.Max(1, Environment.ProcessorCount / 2));
            }
            catch { _landmarker = null; /* модели не загрузились: остаёмся в лёгком режиме */ }
        }
        _classifier.Neuro = _landmarker != null;
    }

    public bool Start()
    {
        var cap = new VideoCapture(_cfg.CameraIndex, VideoCaptureAPIs.DSHOW);
        if (!cap.IsOpened())
        {
            cap.Dispose();
            cap = new VideoCapture(_cfg.CameraIndex);
            if (!cap.IsOpened()) { cap.Dispose(); return false; }
        }
        // Нейросети нужна картинка покрупнее: руку она вырезает из кадра 640x480
        bool big = _landmarker != null;
        cap.Set(VideoCaptureProperties.FrameWidth, big ? Math.Max(640, _cfg.CameraWidth) : _cfg.CameraWidth);
        cap.Set(VideoCaptureProperties.FrameHeight, big ? Math.Max(480, _cfg.CameraHeight) : _cfg.CameraHeight);
        cap.Set(VideoCaptureProperties.Fps, 30);
        _running = true;
        _thread = new Thread(() => Loop(cap)) { IsBackground = true, Name = "Camera", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
        return true;
    }

    public VisionSnapshot Snapshot { get { lock (_lock) return _snap; } }

    /// <summary>Забирает последний кадр предпросмотра (владелец, т.е. вызывающий, его освобождает).</summary>
    public Bitmap TakePreview()
    {
        lock (_lock) { var b = _preview; _preview = null; return b; }
    }

    void Loop(VideoCapture cap)
    {
        using var frame = new Mat();
        using var small = new Mat();
        using var ycrcb = new Mat();
        using var mask = new Mat();
        using var gray = new Mat();
        using var work = new Mat();
        using var kernel = Cv2.GetStructuringElement(MorphShapes.Ellipse, new Size(5, 5));
        int frameNo = 0;
        double fpsTimer = _clock.Elapsed.TotalSeconds; int fpsCount = 0; double fps = 0;
        int interval = 1000 / Math.Max(5, _cfg.VisionFps);

        while (_running)
        {
            long t0 = _clock.ElapsedMilliseconds;
            if (!cap.Read(frame) || frame.Empty())
            {
                lock (_lock) _snap = new VisionSnapshot { CameraOk = false };
                Thread.Sleep(200);
                continue;
            }
            frameNo++;
            Cv2.Flip(frame, frame, FlipMode.Y); // зеркало: игроку привычнее
            Cv2.Resize(frame, small, new Size(320, 240), 0, 0, InterpolationFlags.Area);
            double now = _clock.Elapsed.TotalSeconds;

            // 1. Лицо: раз в 3 кадра, на уменьшенной серой картинке (дёшево)
            if (_face != null && frameNo % 3 == 0)
            {
                Cv2.CvtColor(small, gray, ColorConversionCodes.BGR2GRAY);
                using var g2 = new Mat();
                Cv2.Resize(gray, g2, new Size(160, 120));
                var faces = _face.DetectMultiScale(g2, 1.2, 4, HaarDetectionTypes.ScaleImage, new Size(20, 20));
                if (faces.Length > 0)
                {
                    var f = faces.OrderByDescending(r => r.Width * r.Height).First();
                    _lastFace = new Rect(f.X * 2, f.Y * 2, f.Width * 2, f.Height * 2);
                    _lastFaceSeen = now;
                }
                else if (now - _lastFaceSeen > 1.0) _lastFace = null;
            }

            var hands = new List<HandFeatures>();
            var skeletons = new List<HandLandmarks>();
            Gesture[] gestures;
            float[][] vectors;
            HandFeatures combined = null;
            int handCount;

            if (_landmarker != null)
            {
                // 2. Нейросеть: скелеты рук
                Mat src = frame;
                if (frame.Width > 640)
                {
                    Cv2.Resize(frame, work, new Size(640, frame.Height * 640 / frame.Width), 0, 0, InterpolationFlags.Area);
                    src = work;
                }
                long n0 = _clock.ElapsedMilliseconds;
                try { skeletons = _landmarker.Process(src); }
                catch (OpenCVException) { skeletons = new List<HandLandmarks>(); }
                double ms = _clock.ElapsedMilliseconds - n0;
                _neuroMs = _neuroFrames++ == 0 ? ms : _neuroMs * 0.9 + ms * 0.1;

                skeletons = skeletons.OrderBy(h => h.P[0].X).ToList(); // слева направо
                var poses = skeletons.Select(LandmarkGestures.Analyze).ToArray();
                gestures = poses.Select(p => _classifier.Classify(p)).ToArray();
                vectors = poses.Select(p => p.Vector).ToArray();
                if (skeletons.Count == 2 && LandmarkGestures.IsHeart(skeletons[0], skeletons[1]))
                    gestures = new[] { Gesture.Heart, Gesture.Heart };
                handCount = skeletons.Count;

                // Скелет на предпросмотре
                float k = 320f / src.Width;
                for (int i = 0; i < skeletons.Count; i++)
                {
                    var h = skeletons[i];
                    foreach (var (a, b) in HandLandmarks.Bones)
                        Cv2.Line(small, Scale(h.Pt(a), k), Scale(h.Pt(b), k), new Scalar(0, 255, 0), 1);
                    foreach (int tip in new[] { 4, 8, 12, 16, 20 })
                        Cv2.Circle(small, Scale(h.Pt(tip), k), 2, new Scalar(0, 0, 255), -1);
                    var box = h.Box;
                    Cv2.PutText(small, gestures[i].ToString(), new Point((int)(box.X * k), Math.Max(10, (int)(box.Y * k) - 4)),
                        HersheyFonts.HersheySimplex, 0.4, new Scalar(255, 255, 255), 1);
                }

                // Режим "auto": если ноутбук не тянет нейросеть, переходим на лёгкий режим
                if (_neuroFrames > 45 && _neuroMs > 200 && string.Equals(_cfg.VisionMode, "auto", StringComparison.OrdinalIgnoreCase))
                {
                    _landmarker.Dispose();
                    _landmarker = null;
                    _classifier.Neuro = false;
                }
            }
            else
            {
                // 2. Маска кожи
                Cv2.CvtColor(small, ycrcb, ColorConversionCodes.BGR2YCrCb);
                if (SampleSkinRequested) { SampleSkin(ycrcb); SampleSkinRequested = false; }
                var d = _classifier.Data;
                if (!d.SkinSampled && _lastFace is Rect skinFace && frameNo % 3 == 0) AdaptSkinToFace(ycrcb, skinFace, d);
                Cv2.InRange(ycrcb, new Scalar(0, d.CrMin, d.CbMin), new Scalar(255, d.CrMax, d.CbMax), mask);
                Cv2.MorphologyEx(mask, mask, MorphTypes.Open, kernel);
                Cv2.MorphologyEx(mask, mask, MorphTypes.Close, kernel, iterations: 2);

                // Лицо и шею не считаем руками
                if (_lastFace is Rect face)
                {
                    var fr = new Rect(face.X - face.Width / 5, face.Y - face.Height / 4,
                                      face.Width * 7 / 5, face.Height * 3 / 2 + face.Height / 2);
                    fr = fr.Intersect(new Rect(0, 0, 320, 240));
                    Cv2.Rectangle(mask, fr, Scalar.Black, -1);
                }

                // 3. Контуры рук
                Cv2.FindContours(mask, out Point[][] contours, out HierarchyIndex[] hier,
                    RetrievalModes.CComp, ContourApproximationModes.ApproxSimple);
                var order = Enumerable.Range(0, contours.Length)
                    .Where(i => hier[i].Parent < 0)
                    .Select(i => (i, area: Cv2.ContourArea(contours[i])))
                    .Where(x => x.area > 320 * 240 * 0.012)
                    .OrderByDescending(x => x.area).Take(2).ToList();
                foreach (var (i, area) in order)
                {
                    bool hole = false;
                    for (int c = hier[i].Child; c >= 0; c = hier[c].Next)
                        if (Cv2.ContourArea(contours[c]) > area * 0.03) { hole = true; break; }
                    hands.Add(HandFeatures.FromContour(contours[i], hole, new Size(320, 240)));
                }
                hands = hands.OrderBy(h => h.Centroid.X).ToList(); // слева направо

                // 4. Классификация
                gestures = hands.Select(h => _classifier.Classify(h, out _)).ToArray();
                if (hands.Count == 2 && hands[1].Box.Left - hands[0].Box.Right < hands[0].Box.Width * 0.6)
                {
                    combined = HandFeatures.FromContour(hands[0].Contour.Concat(hands[1].Contour).ToArray(), true, new Size(320, 240));
                    var g = _classifier.Classify(combined, out float conf);
                    if (g == Gesture.Heart) gestures = new[] { Gesture.Heart, Gesture.Heart };
                }
                handCount = hands.Count;
                vectors = hands.Select(h => h.ToVector()).ToArray();
            }
            if (handCount > 0) _lastHandsSeen = now;

            // Игрок на месте, если видно лицо или руки. Каскад Хаара теряет лицо при наклоне головы
            // и в полутьме, поэтому руки тоже считаются: сирена не должна выть зря.
            bool player = now - _lastHandsSeen < 2.0 || (_face != null && now - _lastFaceSeen < 2.0);

            // 5. Предпросмотр с рамками (рисуем прямо в OpenCV, это дёшево)
            if (_lastFace is Rect lf) Cv2.Rectangle(small, lf, new Scalar(255, 200, 0), 1);
            for (int i = 0; i < hands.Count; i++)
            {
                var h = hands[i];
                Cv2.DrawContours(small, new[] { h.Contour }, 0, new Scalar(0, 255, 0), 1);
                Cv2.Rectangle(small, h.Box, new Scalar(0, 255, 255), 1);
                foreach (var t in h.Tips) Cv2.Circle(small, t, 3, new Scalar(0, 0, 255), -1);
                Cv2.PutText(small, gestures[i].ToString(), new Point(h.Box.X, Math.Max(10, h.Box.Y - 4)),
                    HersheyFonts.HersheySimplex, 0.4, new Scalar(255, 255, 255), 1);
            }
            if (SampleSkinPreview) Cv2.Rectangle(small, SkinSampleBox, new Scalar(255, 0, 255), 2);
            var bmp = small.ToBitmap();

            fpsCount++;
            if (now - fpsTimer >= 1) { fps = fpsCount / (now - fpsTimer); fpsCount = 0; fpsTimer = now; }

            var snap = new VisionSnapshot
            {
                CameraOk = true,
                PlayerVisible = player,
                Hands = handCount,
                HandGestures = gestures,
                Features = hands.ToArray(),
                Combined = combined,
                Vectors = vectors,
                CombinedVector = combined?.ToVector(),
                Neuro = _landmarker != null,
                Fps = fps
            };
            lock (_lock)
            {
                _snap = snap;
                _preview?.Dispose();
                _preview = bmp;
            }

            // Ограничиваем частоту обработки, чтобы не грузить процессор ноутбука
            int spent = (int)(_clock.ElapsedMilliseconds - t0);
            if (spent < interval) Thread.Sleep(interval - spent);
        }
        cap.Release();
        cap.Dispose();
    }

    /// <summary>Показывать рамку для пробы кожи на предпросмотре (во время калибровки).</summary>
    public volatile bool SampleSkinPreview;

    void SampleSkin(Mat ycrcb)
    {
        using var roi = new Mat(ycrcb, SkinSampleBox);
        Cv2.MeanStdDev(roi, out Scalar mean, out Scalar std);
        var d = _classifier.Data;
        double crW = Math.Max(10, std.Val1 * 2.5), cbW = Math.Max(10, std.Val2 * 2.5);
        d.CrMin = Math.Max(0, mean.Val1 - crW); d.CrMax = Math.Min(255, mean.Val1 + crW);
        d.CbMin = Math.Max(0, mean.Val2 - cbW); d.CbMax = Math.Min(255, mean.Val2 + cbW);
        d.SkinSampled = true;
    }

    /// <summary>
    /// Лёгкий режим без ручной пробы: цвет кожи берём с середины лица и плавно подстраиваем,
    /// так распознавание само привыкает к освещению.
    /// </summary>
    void AdaptSkinToFace(Mat ycrcb, Rect face, GestureClassifier.CalibrationData d)
    {
        var r = new Rect(face.X + face.Width / 4, face.Y + face.Height / 3, face.Width / 2, face.Height / 3)
            .Intersect(new Rect(0, 0, ycrcb.Width, ycrcb.Height));
        if (r.Width < 6 || r.Height < 6) return;
        using var roi = new Mat(ycrcb, r);
        var mean = Cv2.Mean(roi);
        if (mean.Val1 < 128 || mean.Val1 > 185 || mean.Val2 < 70 || mean.Val2 > 135) return; // это не кожа (очки, тень, ошибка каскада)
        if (_autoCr == 0) { _autoCr = mean.Val1; _autoCb = mean.Val2; }
        else { _autoCr = _autoCr * 0.9 + mean.Val1 * 0.1; _autoCb = _autoCb * 0.9 + mean.Val2 * 0.1; }
        d.CrMin = _autoCr - 13; d.CrMax = _autoCr + 15;
        d.CbMin = _autoCb - 15; d.CbMax = _autoCb + 15;
    }

    static Point Scale(Point2f p, float k) => new((int)(p.X * k), (int)(p.Y * k));

    public void Dispose()
    {
        _running = false;
        _thread?.Join(1000);
        _face?.Dispose();
        if (_thread == null || !_thread.IsAlive) _landmarker?.Dispose();
        lock (_lock) { _preview?.Dispose(); _preview = null; }
    }
}
