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
    public HandFeatures Combined;        // обе руки вместе (для 🫶)
    public double Fps;
}

/// <summary>
/// Захват и обработка камеры в отдельном потоке. Кадр 320x240, цвет кожи в YCrCb,
/// контуры, выпуклая оболочка. Лицо ищется каскадом Хаара раз в несколько кадров.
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
        cap.Set(VideoCaptureProperties.FrameWidth, _cfg.CameraWidth);
        cap.Set(VideoCaptureProperties.FrameHeight, _cfg.CameraHeight);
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
            Cv2.Resize(frame, small, new Size(320, 240), 0, 0, InterpolationFlags.Area);
            Cv2.Flip(small, small, FlipMode.Y); // зеркало: игроку привычнее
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

            // 2. Маска кожи
            Cv2.CvtColor(small, ycrcb, ColorConversionCodes.BGR2YCrCb);
            if (SampleSkinRequested) { SampleSkin(ycrcb); SampleSkinRequested = false; }
            var d = _classifier.Data;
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
            var hands = new List<HandFeatures>();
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
            if (hands.Count > 0) _lastHandsSeen = now;

            // 4. Классификация
            var gestures = hands.Select(h => _classifier.Classify(h, out _)).ToArray();
            HandFeatures combined = null;
            if (hands.Count == 2 && hands[1].Box.Left - hands[0].Box.Right < hands[0].Box.Width * 0.6)
            {
                combined = HandFeatures.FromContour(hands[0].Contour.Concat(hands[1].Contour).ToArray(), true, new Size(320, 240));
                var g = _classifier.Classify(combined, out float conf);
                if (g == Gesture.Heart) gestures = new[] { Gesture.Heart, Gesture.Heart };
            }

            bool player = _face == null ? hands.Count > 0 || now - _lastHandsSeen < 1.5 : now - _lastFaceSeen < 1.2;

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
                Hands = hands.Count,
                HandGestures = gestures,
                Features = hands.ToArray(),
                Combined = combined,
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
    }

    public void Dispose()
    {
        _running = false;
        _thread?.Join(1000);
        _face?.Dispose();
        lock (_lock) { _preview?.Dispose(); _preview = null; }
    }
}
