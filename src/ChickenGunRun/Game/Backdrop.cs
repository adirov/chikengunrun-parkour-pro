using System.Drawing.Drawing2D;
using ChickenGunRun.Core;

namespace ChickenGunRun.Game;

/// <summary>
/// Задний фон уровня. Слои рисуются один раз при загрузке в картинки, а в игре только
/// сдвигаются с разной скоростью (параллакс). Это дёшево для процессора.
/// </summary>
public sealed class Backdrop : IDisposable
{
    readonly Bitmap _sky = Ui.NewLayer(Ui.W, Ui.H);
    readonly Bitmap _far = Ui.NewLayer(Ui.W, Ui.H);
    readonly Bitmap _near = Ui.NewLayer(Ui.W, Ui.H);
    public readonly bool Space;
    public readonly Color Ground, GroundTop, Accent;

    static readonly (Color top, Color bottom, Color far, Color near, bool night)[] City =
    {
        (Color.FromArgb(70, 170, 255), Color.FromArgb(190, 235, 255), Color.FromArgb(120, 160, 210), Color.FromArgb(70, 95, 140), false),   // 1 день
        (Color.FromArgb(255, 120, 70), Color.FromArgb(255, 215, 130), Color.FromArgb(170, 90, 110), Color.FromArgb(90, 50, 80), false),      // 2 закат
        (Color.FromArgb(90, 50, 150), Color.FromArgb(255, 130, 160), Color.FromArgb(90, 60, 130), Color.FromArgb(50, 35, 85), false),       // 3 сумерки
        (Color.FromArgb(8, 10, 40), Color.FromArgb(40, 50, 110), Color.FromArgb(30, 35, 75), Color.FromArgb(16, 18, 42), true),             // 4 ночь
        (Color.FromArgb(60, 0, 10), Color.FromArgb(230, 70, 20), Color.FromArgb(100, 25, 25), Color.FromArgb(45, 10, 15), true),            // 5 босс
    };

    static readonly (Color top, Color bottom, Color nebula)[] SpaceSky =
    {
        (Color.FromArgb(4, 4, 24), Color.FromArgb(30, 20, 80), Color.FromArgb(120, 60, 220)),
        (Color.FromArgb(10, 4, 20), Color.FromArgb(70, 30, 40), Color.FromArgb(240, 120, 40)),
        (Color.FromArgb(2, 12, 28), Color.FromArgb(10, 60, 90), Color.FromArgb(40, 230, 200)),
        (Color.FromArgb(18, 2, 22), Color.FromArgb(90, 10, 70), Color.FromArgb(255, 60, 160)),
        (Color.FromArgb(10, 0, 0), Color.FromArgb(90, 0, 20), Color.FromArgb(255, 40, 40)),
    };

    public Backdrop(LevelDef def)
    {
        int n = def.Endless ? 8 : def.Special ? def.Number - 100 + (def.SpaceTheme ? 1 : 2) : def.Number;
        Space = def.Space || def.Endless;
        var rng = new Random(n * 31 + 5);
        if (Space)
        {
            var s = SpaceSky[(n - 1) % 5];
            Accent = s.nebula;
            Ground = Color.FromArgb(70, 60, 90); GroundTop = Ui.Lerp(Color.White, s.nebula, 0.5);
            DrawSpace(rng, s.top, s.bottom, s.nebula);
        }
        else
        {
            var c = City[(n - 1) % 5];
            Accent = c.bottom;
            Ground = Color.FromArgb(45, 45, 55); GroundTop = Color.FromArgb(110, 110, 125);
            DrawCity(rng, c.top, c.bottom, c.far, c.near, c.night);
        }
    }

    void DrawCity(Random rng, Color top, Color bottom, Color far, Color near, bool night)
    {
        using (var g = Graphics.FromImage(_sky))
        {
            using var grad = new LinearGradientBrush(new Rectangle(0, 0, Ui.W, Ui.H), top, bottom, 90f);
            g.FillRectangle(grad, 0, 0, Ui.W, Ui.H);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (night)
            {
                for (int i = 0; i < 90; i++) g.FillEllipse(Ui.Brush(Color.FromArgb(rng.Next(90, 255), 255, 255, 255)), rng.Next(Ui.W), rng.Next(300), 2, 2);
                g.FillEllipse(Ui.Brush(Color.FromArgb(245, 245, 220)), 720, 50, 70, 70);
                g.FillEllipse(Ui.Brush(top), 740, 44, 60, 60);
            }
            else
            {
                g.FillEllipse(Ui.Brush(Color.FromArgb(60, 255, 255, 200)), 660, 20, 180, 180);
                g.FillEllipse(Ui.Brush(Color.FromArgb(255, 250, 200)), 710, 70, 80, 80);
                for (int i = 0; i < 6; i++)
                {
                    int x = rng.Next(Ui.W), y = rng.Next(40, 200);
                    for (int k = 0; k < 4; k++) g.FillEllipse(Ui.Brush(Color.FromArgb(150, 255, 255, 255)), x + k * 26, y + rng.Next(-8, 8), 50, 26);
                }
            }
        }
        Skyline(_far, rng, far, 150, 300, 40, 90, night, 0.25);
        Skyline(_near, rng, near, 230, 420, 60, 130, night, 0.6);
    }

    /// <summary>Ряд домов. Ширина слоя ровно W, поэтому он бесшовно повторяется.</summary>
    static void Skyline(Bitmap bmp, Random rng, Color color, int minH, int maxH, int minW, int maxW, bool night, double windows)
    {
        using var g = Graphics.FromImage(bmp);
        int x = 0;
        while (x < Ui.W)
        {
            int w = Math.Min(rng.Next(minW, maxW), Ui.W - x);
            if (Ui.W - x - w < minW) w = Ui.W - x;
            int h = rng.Next(minH, maxH);
            int y = Ui.H - 120 - h + 120;
            var c = Ui.Lerp(color, Color.Black, rng.NextDouble() * 0.25);
            g.FillRectangle(Ui.Brush(c), x, Ui.H - h, w - 2, h);
            if (rng.Next(3) == 0) g.FillRectangle(Ui.Brush(c), x + w / 3, Ui.H - h - 18, 6, 18); // антенна
            var lit = night ? Color.FromArgb(255, 230, 120) : Ui.Lerp(c, Color.White, 0.35);
            for (int wy = Ui.H - h + 10; wy < Ui.H - 150; wy += 20)
                for (int wx = x + 8; wx < x + w - 14; wx += 16)
                    if (rng.NextDouble() < windows) g.FillRectangle(Ui.Brush(lit), wx, wy, 8, 11);
            x += w;
        }
    }

    void DrawSpace(Random rng, Color top, Color bottom, Color nebula)
    {
        using (var g = Graphics.FromImage(_sky))
        {
            using var grad = new LinearGradientBrush(new Rectangle(0, 0, Ui.W, Ui.H), top, bottom, 90f);
            g.FillRectangle(grad, 0, 0, Ui.W, Ui.H);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < 26; i++)
            {
                int s = rng.Next(90, 260);
                g.FillEllipse(Ui.Brush(Color.FromArgb(rng.Next(8, 22), nebula)), rng.Next(-100, Ui.W), rng.Next(-60, Ui.H - 150), s * 2, s);
            }
            for (int i = 0; i < 220; i++)
            {
                int s = rng.Next(10) == 0 ? 3 : rng.Next(1, 3);
                g.FillEllipse(Ui.Brush(Color.FromArgb(rng.Next(90, 255), 255, 255, rng.Next(200, 255))), rng.Next(Ui.W), rng.Next(Ui.H), s, s);
            }
        }
        using (var g = Graphics.FromImage(_far))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < 4; i++)
            {
                int r = rng.Next(30, 90), x = 60 + i * 230 + rng.Next(-30, 30), y = rng.Next(60, 300);
                var c = Color.FromArgb(rng.Next(60, 255), rng.Next(60, 255), rng.Next(60, 255));
                g.FillEllipse(Ui.Brush(c), x - r, y - r, r * 2, r * 2);
                g.FillEllipse(Ui.Brush(Color.FromArgb(70, 0, 0, 0)), x - r + r / 3, y - r + r / 4, r * 2 - r / 3, r * 2 - r / 4);
                g.FillEllipse(Ui.Brush(c), x - r, y - r, r * 1.7f, r * 1.7f);
                if (i % 2 == 0) { using var pen = new Pen(Color.FromArgb(170, Ui.Lerp(c, Color.White, 0.5)), 5); g.DrawEllipse(pen, x - r * 1.6f, y - r * 0.3f, r * 3.2f, r * 0.6f); }
            }
        }
        using (var g = Graphics.FromImage(_near))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < 14; i++)
            {
                int s = rng.Next(8, 30), x = rng.Next(40, Ui.W - 40), y = rng.Next(40, 380);
                g.FillEllipse(Ui.Brush(Color.FromArgb(150, 90, 85, 100)), x, y, s * 1.3f, s);
                g.FillEllipse(Ui.Brush(Color.FromArgb(150, 60, 55, 70)), x + s * 0.3f, y + s * 0.3f, s * 0.4f, s * 0.3f);
            }
        }
    }

    public void Draw(Graphics g, double scrollPx)
    {
        g.CompositingMode = CompositingMode.SourceCopy;
        g.DrawImageUnscaled(_sky, 0, 0);
        g.CompositingMode = CompositingMode.SourceOver;
        Layer(g, _far, scrollPx * (Space ? 0.05 : 0.12));
        Layer(g, _near, scrollPx * (Space ? 0.2 : 0.35));
    }

    static void Layer(Graphics g, Bitmap bmp, double offset)
    {
        int x = -(int)(offset % Ui.W);
        if (x > 0) x -= Ui.W;
        g.DrawImageUnscaled(bmp, x, 0);
        g.DrawImageUnscaled(bmp, x + Ui.W, 0);
    }

    public void Dispose() { _sky.Dispose(); _far.Dispose(); _near.Dispose(); }
}
