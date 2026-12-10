using ChickenGunRun.Core;
using OpenCvSharp;

namespace ChickenGunRun.Vision;

/// <summary>
/// Жест по скелету руки (21 точка). Никакого цвета кожи: считаем только, какие пальцы
/// выпрямлены, куда смотрит большой палец и сведены ли кончики пальцев. Поэтому результат
/// не зависит от освещения, фона и цвета кожи.
/// Точки: 0 запястье; 1-4 большой; 5-8 указательный; 9-12 средний; 13-16 безымянный; 17-20 мизинец.
/// </summary>
public static class LandmarkGestures
{
    /// <summary>Разобранная поза руки: насколько выпрямлен каждый палец (0 согнут, 1 прямой) и т.д.</summary>
    public sealed class Pose
    {
        public float Index, Middle, Ring, Pinky;   // 0..1
        public float Thumb;                        // 0..1, большой палец оттопырен
        public float ThumbDirX, ThumbDirY;         // куда смотрит большой палец (y вниз по экрану)
        public float Pinch;                        // расстояние большой-указательный / размер ладони
        public float IndexReach;                   // кончик указательного от центра ладони / размер ладони
        public float Palm;                         // размер ладони в пикселях
        public float[] Vector;                     // признаки для калибровки (kNN)
    }

    const float Straight = 0.6f, Bent = 0.45f;

    public static Pose Analyze(HandLandmarks h)
    {
        var w = h.Pt(0);
        float palm = Math.Max(Math.Max(D(w, h.Pt(5)), D(w, h.Pt(17))), Math.Max(D(w, h.Pt(9)), D(h.Pt(5), h.Pt(17)) * 1.3f));
        palm = Math.Max(palm, 1f);
        var center = new Point2f(
            (w.X + h.P[5].X + h.P[9].X + h.P[13].X + h.P[17].X) / 5f,
            (w.Y + h.P[5].Y + h.P[9].Y + h.P[13].Y + h.P[17].Y) / 5f);

        var p = new Pose { Palm = palm };
        p.Index = Finger(h, 5, palm);
        p.Middle = Finger(h, 9, palm);
        p.Ring = Finger(h, 13, palm);
        p.Pinky = Finger(h, 17, palm);

        // Большой палец: прямой, кончик далеко от основания указательного и дальше от мизинца, чем его основание
        var t2 = h.Pt(2); var t3 = h.Pt(3); var t4 = h.Pt(4);
        float tStraight = D(t2, t4) / Math.Max(1e-3f, D(t2, t3) + D(t3, t4));
        float away = D(t4, h.Pt(5)) / palm;
        float beyond = D(t4, h.Pt(17)) / Math.Max(1e-3f, D(t2, h.Pt(17)));
        p.Thumb = Math.Min(Math.Min(C01((tStraight - 0.75f) / 0.15f), C01((away - 0.35f) / 0.3f)), C01((beyond - 1.0f) / 0.2f));
        float tl = Math.Max(1e-3f, D(t2, t4));
        p.ThumbDirX = (t4.X - t2.X) / tl;
        p.ThumbDirY = (t4.Y - t2.Y) / tl;

        p.Pinch = D(t4, h.Pt(8)) / palm;
        p.IndexReach = D(h.Pt(8), center) / palm;

        // Вектор для калибровки. Координаты x берём по модулю: левая и правая рука дают одно и то же.
        var up = h.Pt(9);
        float ul = Math.Max(1e-3f, D(w, up));
        p.Vector = new[]
        {
            p.Index, p.Middle, p.Ring, p.Pinky, p.Thumb,
            Math.Min(p.Pinch, 1.5f) / 1.5f,
            Math.Min(D(t4, h.Pt(12)) / palm, 1.5f) / 1.5f,
            Math.Min(D(h.Pt(8), h.Pt(12)) / palm, 1.5f) / 1.5f,
            Math.Min(D(h.Pt(8), h.Pt(20)) / palm, 2f) / 2f,
            Math.Min(p.IndexReach, 2f) / 2f,
            Math.Abs(p.ThumbDirX), p.ThumbDirY,
            Math.Abs(up.X - w.X) / ul, (up.Y - w.Y) / ul
        };
        return p;
    }

    /// <summary>Веса признаков вектора при сравнении с образцами калибровки.</summary>
    public static readonly float[] Weights = { 1.6f, 1.6f, 1.4f, 1.6f, 1.4f, 1.3f, 0.8f, 0.8f, 0.8f, 1.0f, 0.5f, 1.2f, 0.4f, 0.6f };

    /// <summary>Насколько выпрямлен палец: mcp = номер точки его основания.</summary>
    static float Finger(HandLandmarks h, int mcp, float palm)
    {
        var a = h.Pt(mcp); var b = h.Pt(mcp + 1); var c = h.Pt(mcp + 2); var d = h.Pt(mcp + 3);
        var w = h.Pt(0);
        float len = D(a, b) + D(b, c) + D(c, d);
        float straight = D(a, d) / Math.Max(1e-3f, len);                 // 1 = прямой, ~0.4 = сжат
        float outward = D(d, w) / Math.Max(1e-3f, D(b, w));              // кончик дальше от запястья, чем сустав
        float reach = D(a, d) / palm;                                    // согнутый к ладони палец короткий
        return Math.Min(Math.Min(C01((straight - 0.62f) / 0.26f), C01((outward - 0.95f) / 0.25f)), C01((reach - 0.3f) / 0.25f));
    }

    /// <summary>Жест одной руки по правилам. None = открытая ладонь или непонятная поза.</summary>
    public static Gesture Classify(Pose p)
    {
        bool i = p.Index > Straight, m = p.Middle > Straight, r = p.Ring > Straight, k = p.Pinky > Straight;
        bool ni = p.Index < Bent, nm = p.Middle < Bent, nr = p.Ring < Bent, nk = p.Pinky < Bent;
        bool thumb = p.Thumb > 0.55f;

        // 👌 кольцо из большого и указательного, остальные три пальца прямые
        if (p.Pinch < 0.3f && m && r && k) return Gesture.Ok;

        // 🫰 большой и указательный сведены крестиком и торчат над кулаком
        if (nm && nr && nk && p.Pinch < 0.45f && p.IndexReach > 0.62f) return Gesture.Snap;

        // 🤙 мизинец (и большой) в стороны, остальные согнуты
        if (k && ni && nm && nr) return Gesture.Shaka;
        // 🤘 указательный и мизинец
        if (i && k && nm && nr) return Gesture.Rock;
        // ✌ указательный и средний
        if (i && m && nr && nk) return Gesture.Victory;
        // 🖕 только средний
        if (m && ni && nr && nk) return Gesture.Middle;
        // ☝ только указательный
        if (i && nm && nr && nk) return Gesture.Point;

        if (ni && nm && nr && nk)
        {
            // 👎 кулак и большой палец вниз
            if (thumb && p.ThumbDirY > 0.55f) return Gesture.ThumbDown;
            // 👊 кулак (большой палец прижат или смотрит вбок; большой вверх = "лайк", это не жест игры)
            if (!thumb || p.ThumbDirY > -0.5f) return Gesture.Fist;
        }
        return Gesture.None;
    }

    /// <summary>🫶 сердце двумя руками: кончики указательных вместе сверху, кончики больших вместе снизу.</summary>
    public static bool IsHeart(HandLandmarks a, HandLandmarks b)
    {
        float palm = (HandLandmarker.PalmSize(a) + HandLandmarker.PalmSize(b)) / 2f;
        float index = D(a.Pt(8), b.Pt(8)) / palm, thumbs = D(a.Pt(4), b.Pt(4)) / palm;
        if (index > 0.75f || thumbs > 0.75f) return false;
        // большие пальцы ниже указательных, а запястья разведены в стороны
        float thumbsY = (a.P[4].Y + b.P[4].Y) / 2f, indexY = (a.P[8].Y + b.P[8].Y) / 2f;
        return thumbsY - indexY > 0.35f * palm && D(a.Pt(0), b.Pt(0)) > 1.0f * palm;
    }

    static float D(Point2f a, Point2f b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    static float C01(float v) => Math.Clamp(v, 0f, 1f);
}
