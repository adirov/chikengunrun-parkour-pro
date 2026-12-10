using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace ChickenGunRun.Core;

/// <summary>Общие помощники рисования: шрифты, текст с обводкой, значки жестов.</summary>
public static class Ui
{
    public const int W = 960, H = 540;   // виртуальное разрешение игры, растягивается на окно

    static readonly Dictionary<(float, bool, bool), Font> Fonts = new();
    static readonly Dictionary<(Gesture, int), Bitmap> Icons = new();
    static readonly Dictionary<int, SolidBrush> Brushes = new();
    static readonly StringFormat Center = new() { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

    public static Font Font(float size, bool bold = true, bool emoji = false)
    {
        if (!Fonts.TryGetValue((size, bold, emoji), out var f))
            Fonts[(size, bold, emoji)] = f = new Font(emoji ? "Segoe UI Emoji" : "Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        return f;
    }

    public static SolidBrush Brush(Color c)
    {
        if (!Brushes.TryGetValue(c.ToArgb(), out var b)) Brushes[c.ToArgb()] = b = new SolidBrush(c);
        return b;
    }

    public static void Text(Graphics g, string s, float x, float y, float size, Color c, bool center = false, bool outline = true, bool bold = true)
    {
        var f = Font(size, bold);
        if (center)
        {
            var r = new RectangleF(x - 600, y - size, 1200, size * 2);
            if (outline) { r.Offset(2, 2); g.DrawString(s, f, Brush(Color.FromArgb(200, 0, 0, 0)), r, Center); r.Offset(-2, -2); }
            g.DrawString(s, f, Brush(c), r, Center);
        }
        else
        {
            if (outline) g.DrawString(s, f, Brush(Color.FromArgb(200, 0, 0, 0)), x + 2, y + 2);
            g.DrawString(s, f, Brush(c), x, y);
        }
    }

    public static void Panel(Graphics g, RectangleF r, Color fill, Color? border = null, float radius = 12)
    {
        using var path = Rounded(r, radius);
        g.FillPath(Brush(fill), path);
        if (border is Color b) { using var pen = new Pen(b, 2); g.DrawPath(pen, path); }
    }

    public static GraphicsPath Rounded(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>Круглый значок жеста. Рисуется один раз и кэшируется: текст в GDI+ дорогой.</summary>
    public static Bitmap GestureIcon(Gesture gesture, int size)
    {
        if (Icons.TryGetValue((gesture, size), out var bmp)) return bmp;
        var info = Gestures.Info(gesture);
        bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            var col = info?.Color ?? Color.Gray;
            g.FillEllipse(Brush(Color.FromArgb(230, 20, 20, 30)), 1, 1, size - 2, size - 2);
            using (var pen = new Pen(col, Math.Max(3, size / 14f))) g.DrawEllipse(pen, 3, 3, size - 6, size - 6);
            // Рука рисуется линиями (HandIcons), а не символом из шрифта: так она есть на любом Windows
            if (info == null) HandIcons.Draw(g, gesture, new RectangleF(size * 0.14f, size * 0.12f, size * 0.72f, size * 0.72f));
            else
            {
                HandIcons.Draw(g, gesture, new RectangleF(size * 0.2f, size * 0.07f, size * 0.6f, size * 0.6f));
                var r2 = new RectangleF(0, size * 0.62f, size, size * 0.26f);
                g.DrawString(info.Name, Font(Math.Max(8, size * 0.13f)), Brush(col), r2, Center);
            }
        }
        Icons[(gesture, size)] = bmp;
        return bmp;
    }

    /// <summary>Замок (закрытый уровень, не полученное достижение). Рисуется, а не берётся из шрифта.</summary>
    public static void Lock(Graphics g, float cx, float cy, float size, Color c)
    {
        float w = size * 0.7f, h = size * 0.5f;
        using var pen = new Pen(c, Math.Max(2, size * 0.12f));
        g.DrawArc(pen, cx - w * 0.3f, cy - size * 0.5f, w * 0.6f, size * 0.6f, 180, 180);
        using var body = Rounded(new RectangleF(cx - w / 2, cy - size * 0.1f, w, h), size * 0.08f);
        g.FillPath(Brush(c), body);
    }

    /// <summary>Пятиконечная звезда (достижение, рекорд).</summary>
    public static void Star(Graphics g, float cx, float cy, float r, Color c)
    {
        var pts = new PointF[10];
        for (int i = 0; i < 10; i++)
        {
            double a = -Math.PI / 2 + i * Math.PI / 5;
            float rr = i % 2 == 0 ? r : r * 0.42f;
            pts[i] = new PointF(cx + (float)Math.Cos(a) * rr, cy + (float)Math.Sin(a) * rr);
        }
        g.FillPolygon(Brush(c), pts);
    }

    public static Bitmap NewLayer(int w, int h) => new(w, h, PixelFormat.Format32bppPArgb);

    public static Color Lerp(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }
}
