using System.Drawing.Drawing2D;

namespace ChickenGunRun.Core;

/// <summary>
/// Рисованные значки жестов. Раньше значки брались из шрифта эмодзи, но на части ноутбуков
/// в нём нет новых символов (🫰, 🫶) и вместо руки был пустой квадрат. Теперь рука рисуется
/// линиями: ладонь, пальцы и большой палец, так что значок одинаковый на любом Windows.
/// Координаты в долях от размера значка (0..1), каждая линия: x1, y1, x2, y2, толщина.
/// </summary>
public static class HandIcons
{
    static readonly Color Skin = Color.FromArgb(255, 206, 150), Edge = Color.FromArgb(70, 40, 20);

    // (линии руки, линии поверх: прижатый большой палец и т.п.)
    static readonly Dictionary<Gesture, (float[][] under, float[][] over)> Shapes = new()
    {
            [Gesture.None] = (new[] { new[] {0.5f, 0.58f, 0.5f, 0.72f, 0.4f}, new[] {0.5f, 0.8f, 0.5f, 0.95f, 0.26f}, new[] {0.355f, 0.48f, 0.33f, 0.16f, 0.1f}, new[] {0.452f, 0.48f, 0.45f, 0.1f, 0.1f}, new[] {0.548f, 0.48f, 0.57f, 0.13f, 0.1f}, new[] {0.645f, 0.48f, 0.69f, 0.23f, 0.1f}, new[] {0.34f, 0.7f, 0.13f, 0.5f, 0.11f} }, new float[][] {  }),
            [Gesture.Victory] = (new[] { new[] {0.5f, 0.58f, 0.5f, 0.72f, 0.4f}, new[] {0.5f, 0.8f, 0.5f, 0.95f, 0.26f}, new[] {0.355f, 0.48f, 0.26f, 0.13f, 0.1f}, new[] {0.452f, 0.48f, 0.56f, 0.1f, 0.1f}, new[] {0.548f, 0.5f, 0.548f, 0.45f, 0.1f}, new[] {0.645f, 0.5f, 0.645f, 0.45f, 0.1f} }, new float[][] { new[] {0.31f, 0.66f, 0.52f, 0.62f, 0.1f} }),
            [Gesture.Rock] = (new[] { new[] {0.5f, 0.58f, 0.5f, 0.72f, 0.4f}, new[] {0.5f, 0.8f, 0.5f, 0.95f, 0.26f}, new[] {0.355f, 0.48f, 0.31f, 0.13f, 0.1f}, new[] {0.452f, 0.5f, 0.452f, 0.45f, 0.1f}, new[] {0.548f, 0.5f, 0.548f, 0.45f, 0.1f}, new[] {0.645f, 0.48f, 0.7f, 0.17f, 0.1f} }, new float[][] { new[] {0.31f, 0.66f, 0.52f, 0.62f, 0.1f} }),
            [Gesture.Point] = (new[] { new[] {0.5f, 0.58f, 0.5f, 0.72f, 0.4f}, new[] {0.5f, 0.8f, 0.5f, 0.95f, 0.26f}, new[] {0.355f, 0.48f, 0.355f, 0.08f, 0.1f}, new[] {0.452f, 0.5f, 0.452f, 0.45f, 0.1f}, new[] {0.548f, 0.5f, 0.548f, 0.45f, 0.1f}, new[] {0.645f, 0.5f, 0.645f, 0.45f, 0.1f} }, new float[][] { new[] {0.31f, 0.66f, 0.52f, 0.62f, 0.1f} }),
            [Gesture.Middle] = (new[] { new[] {0.5f, 0.58f, 0.5f, 0.72f, 0.4f}, new[] {0.5f, 0.8f, 0.5f, 0.95f, 0.26f}, new[] {0.355f, 0.5f, 0.355f, 0.45f, 0.1f}, new[] {0.452f, 0.48f, 0.452f, 0.06f, 0.1f}, new[] {0.548f, 0.5f, 0.548f, 0.45f, 0.1f}, new[] {0.645f, 0.5f, 0.645f, 0.45f, 0.1f} }, new float[][] { new[] {0.31f, 0.66f, 0.52f, 0.62f, 0.1f} }),
            [Gesture.Fist] = (new[] { new[] {0.5f, 0.46f, 0.5f, 0.6f, 0.4f}, new[] {0.5f, 0.68f, 0.5f, 0.83f, 0.26f}, new[] {0.355f, 0.38f, 0.355f, 0.33f, 0.1f}, new[] {0.452f, 0.38f, 0.452f, 0.33f, 0.1f}, new[] {0.548f, 0.38f, 0.548f, 0.33f, 0.1f}, new[] {0.645f, 0.38f, 0.645f, 0.33f, 0.1f} }, new float[][] { new[] {0.31f, 0.54f, 0.52f, 0.5f, 0.1f} }),
            [Gesture.ThumbDown] = (new[] { new[] {0.5f, 0.28f, 0.5f, 0.42f, 0.4f}, new[] {0.355f, 0.2f, 0.355f, 0.15f, 0.1f}, new[] {0.452f, 0.2f, 0.452f, 0.15f, 0.1f}, new[] {0.548f, 0.2f, 0.548f, 0.15f, 0.1f}, new[] {0.645f, 0.2f, 0.645f, 0.15f, 0.1f}, new[] {0.42f, 0.5f, 0.42f, 0.78f, 0.12f} }, new float[][] {  }),
            [Gesture.Shaka] = (new[] { new[] {0.5f, 0.58f, 0.5f, 0.72f, 0.4f}, new[] {0.5f, 0.8f, 0.5f, 0.95f, 0.26f}, new[] {0.355f, 0.5f, 0.355f, 0.45f, 0.1f}, new[] {0.452f, 0.5f, 0.452f, 0.45f, 0.1f}, new[] {0.548f, 0.5f, 0.548f, 0.45f, 0.1f}, new[] {0.645f, 0.48f, 0.9f, 0.3f, 0.1f}, new[] {0.34f, 0.7f, 0.13f, 0.5f, 0.11f} }, new float[][] {  }),
            [Gesture.Ok] = (new[] { new[] {0.5f, 0.58f, 0.5f, 0.72f, 0.4f}, new[] {0.5f, 0.8f, 0.5f, 0.95f, 0.26f}, new[] {0.355f, 0.5f, 0.355f, 0.45f, 0.1f}, new[] {0.452f, 0.48f, 0.45f, 0.1f, 0.1f}, new[] {0.548f, 0.48f, 0.57f, 0.13f, 0.1f}, new[] {0.645f, 0.48f, 0.69f, 0.23f, 0.1f} }, new float[][] {  }),
            [Gesture.Snap] = (new[] { new[] {0.5f, 0.62f, 0.5f, 0.76f, 0.4f}, new[] {0.5f, 0.84f, 0.5f, 0.99f, 0.26f}, new[] {0.355f, 0.54f, 0.355f, 0.49f, 0.1f}, new[] {0.452f, 0.54f, 0.452f, 0.49f, 0.1f}, new[] {0.548f, 0.54f, 0.548f, 0.49f, 0.1f}, new[] {0.645f, 0.54f, 0.645f, 0.49f, 0.1f} }, new float[][] { new[] {0.36f, 0.56f, 0.52f, 0.28f, 0.1f}, new[] {0.3f, 0.7f, 0.4f, 0.26f, 0.11f} }),
    };

    /// <summary>Рисует руку жеста в квадрате box.</summary>
    public static void Draw(Graphics g, Gesture gesture, RectangleF box)
    {
        float s = Math.Min(box.Width, box.Height);
        float ox = box.X + (box.Width - s) / 2, oy = box.Y + (box.Height - s) / 2;
        if (gesture == Gesture.Heart) { DrawHeart(g, ox, oy, s); return; }
        if (!Shapes.TryGetValue(gesture, out var shape)) return;

        Lines(g, shape.under, ox, oy, s);
        if (gesture == Gesture.Ok)
        {
            // кольцо из большого и указательного
            float r = 0.11f * s, cx = ox + 0.27f * s, cy = oy + 0.42f * s;
            using var edge = new Pen(Edge, 0.115f * s);
            using var skin = new Pen(Skin, 0.075f * s);
            g.DrawEllipse(edge, cx - r, cy - r, r * 2, r * 2);
            g.DrawEllipse(skin, cx - r, cy - r, r * 2, r * 2);
        }
        Lines(g, shape.over, ox, oy, s);
    }

    static void Lines(Graphics g, float[][] lines, float ox, float oy, float s)
    {
        float grow = Math.Max(2f, 0.035f * s);
        foreach (var color in new[] { Edge, Skin })
            foreach (var l in lines)
            {
                using var pen = new Pen(color, l[4] * s + (color == Edge ? grow : 0)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(pen, ox + l[0] * s, oy + l[1] * s, ox + l[2] * s, oy + l[3] * s);
            }
    }

    /// <summary>🫶: две ладони складывают сердце. Рисуем контур сердца цветом кожи и красное сердце внутри.</summary>
    static void DrawHeart(Graphics g, float ox, float oy, float s)
    {
        using var outer = HeartPath(ox + 0.5f * s, oy + 0.5f * s, 0.40f * s);
        using var inner = HeartPath(ox + 0.5f * s, oy + 0.5f * s, 0.20f * s);
        using var edge = new Pen(Edge, 0.15f * s) { LineJoin = LineJoin.Round };
        using var skin = new Pen(Skin, 0.11f * s) { LineJoin = LineJoin.Round };
        g.DrawPath(edge, outer);
        g.DrawPath(skin, outer);
        using var red = new SolidBrush(Color.FromArgb(255, 40, 90));
        g.FillPath(red, inner);
        // щель между двумя руками сверху и снизу
        using var gap = new Pen(Edge, Math.Max(1.5f, 0.025f * s));
        g.DrawLine(gap, ox + 0.5f * s, oy + 0.20f * s, ox + 0.5f * s, oy + 0.33f * s);
        g.DrawLine(gap, ox + 0.5f * s, oy + 0.80f * s, ox + 0.5f * s, oy + 0.93f * s);
    }

    /// <summary>Контур сердца с центром (cx, cy) и полуразмером r.</summary>
    public static GraphicsPath HeartPath(float cx, float cy, float r)
    {
        var p = new GraphicsPath();
        float top = cy - r * 0.55f, bottom = cy + r * 0.95f;
        p.AddBezier(cx, top, cx - r * 0.5f, cy - r * 1.3f, cx - r * 1.45f, cy - r * 0.55f, cx - r * 0.85f, cy + r * 0.1f);
        p.AddLine(cx - r * 0.85f, cy + r * 0.1f, cx, bottom);
        p.AddLine(cx, bottom, cx + r * 0.85f, cy + r * 0.1f);
        p.AddBezier(cx + r * 0.85f, cy + r * 0.1f, cx + r * 1.45f, cy - r * 0.55f, cx + r * 0.5f, cy - r * 1.3f, cx, top);
        p.CloseFigure();
        return p;
    }
}
