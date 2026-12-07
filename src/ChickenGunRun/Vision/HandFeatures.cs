using OpenCvSharp;
using Point = OpenCvSharp.Point;
using Size = OpenCvSharp.Size;
using Rect = OpenCvSharp.Rect;

namespace ChickenGunRun.Vision;

/// <summary>
/// Числовое описание формы руки. Считается дёшево по контуру, без нейросетей,
/// поэтому работает даже на слабом ноутбуке.
/// </summary>
public sealed class HandFeatures
{
    public const int Length = 11;

    public int Fingers;          // сколько пальцев (по дефектам выпуклости)
    public double Solidity;      // площадь контура / площадь выпуклой оболочки
    public double Aspect;        // ширина / высота
    public double Extent;        // площадь / площадь прямоугольника
    public bool HasHole;         // есть "дырка" (кольцо 👌 или сердце 🫶)
    public double Vertical;      // >0 пальцы вверх, <0 вниз (👎)
    public double Spread;        // угол между крайними пальцами, градусы
    public double[] Hu = new double[3];
    public double RelArea;       // площадь относительно кадра
    public Rect Box;
    public Point Centroid;
    public Point[] Contour;
    public List<Point> Tips = new();

    public float[] ToVector() => new float[]
    {
        Fingers / 5f,
        (float)Solidity,
        (float)Math.Min(Aspect, 2.5) / 2.5f,
        (float)Extent,
        HasHole ? 1f : 0f,
        (float)Math.Clamp(Vertical, -1, 1),
        (float)(Spread / 180.0),
        (float)Hu[0], (float)Hu[1], (float)Hu[2],
        (float)Math.Min(RelArea * 8, 1.0)
    };

    /// <summary>Веса признаков при сравнении с калибровочными образцами.</summary>
    public static readonly float[] Weights = { 2.2f, 1.6f, 1.0f, 1.0f, 1.8f, 1.8f, 1.2f, 0.8f, 0.6f, 0.4f, 0.3f };

    public static HandFeatures FromContour(Point[] contour, bool hasHole, Size frame)
    {
        var f = new HandFeatures { Contour = contour, HasHole = hasHole };
        double area = Cv2.ContourArea(contour);
        f.Box = Cv2.BoundingRect(contour);
        f.RelArea = area / (frame.Width * (double)frame.Height);
        f.Aspect = f.Box.Width / (double)Math.Max(1, f.Box.Height);
        f.Extent = area / Math.Max(1.0, f.Box.Width * (double)f.Box.Height);

        var hull = Cv2.ConvexHull(contour);
        double hullArea = Cv2.ContourArea(hull);
        f.Solidity = hullArea > 0 ? area / hullArea : 1;

        var m = Cv2.Moments(contour);
        f.Centroid = m.M00 > 0 ? new Point((int)(m.M10 / m.M00), (int)(m.M01 / m.M00)) : f.Box.Location;
        var hu = m.HuMoments();
        for (int i = 0; i < 3; i++)
            f.Hu[i] = hu[i] == 0 ? 0 : Math.Clamp(-Math.Sign(hu[i]) * Math.Log10(Math.Abs(hu[i])) / 10.0, -1, 1);

        // Направление пальцев: насколько верхняя/нижняя точка далеко от центра масс
        int top = contour.Min(p => p.Y), bottom = contour.Max(p => p.Y);
        double h = Math.Max(1, f.Box.Height);
        f.Vertical = ((f.Centroid.Y - top) - (bottom - f.Centroid.Y)) / h;

        CountFingers(f, contour);
        return f;
    }

    static void CountFingers(HandFeatures f, Point[] contour)
    {
        if (contour.Length < 10) return;
        try
        {
            var approx = Cv2.ApproxPolyDP(contour, 2, true);
            if (approx.Length < 5) return;
            var hullIdx = Cv2.ConvexHullIndices(approx);
            if (hullIdx.Length < 3) return;
            Array.Sort(hullIdx);
            var defects = Cv2.ConvexityDefects(approx, hullIdx);
            double minDepth = Math.Max(f.Box.Width, f.Box.Height) * 0.18;
            int valleys = 0;
            var tips = new List<Point>();
            foreach (var d in defects)
            {
                var s = approx[d.Item0]; var e = approx[d.Item1]; var far = approx[d.Item2];
                double depth = d.Item3 / 256.0;
                if (depth < minDepth) continue;
                double a = Dist(s, far), b = Dist(e, far), c = Dist(s, e);
                double angle = Math.Acos(Math.Clamp((a * a + b * b - c * c) / (2 * a * b + 1e-6), -1, 1)) * 180 / Math.PI;
                if (angle > 95) continue;
                valleys++;
                tips.Add(s); tips.Add(e);
            }
            // Убираем дубли кончиков пальцев (соседние впадины делят один палец)
            var unique = new List<Point>();
            foreach (var t in tips)
                if (!unique.Any(u => Dist(u, t) < f.Box.Width * 0.12)) unique.Add(t);
            f.Tips = unique;
            f.Fingers = valleys == 0 ? (f.Solidity < 0.8 && Math.Abs(f.Vertical) > 0.25 ? 1 : 0) : Math.Min(5, valleys + 1);

            if (unique.Count >= 2)
            {
                double best = 0;
                for (int i = 0; i < unique.Count; i++)
                    for (int j = i + 1; j < unique.Count; j++)
                    {
                        double a1 = Math.Atan2(unique[i].Y - f.Centroid.Y, unique[i].X - f.Centroid.X);
                        double a2 = Math.Atan2(unique[j].Y - f.Centroid.Y, unique[j].X - f.Centroid.X);
                        double diff = Math.Abs(a1 - a2) * 180 / Math.PI;
                        if (diff > 180) diff = 360 - diff;
                        best = Math.Max(best, diff);
                    }
                f.Spread = best;
            }
        }
        catch (OpenCVException)
        {
            // ConvexityDefects иногда падает на самопересекающихся контурах: просто без пальцев
        }
    }

    static double Dist(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
