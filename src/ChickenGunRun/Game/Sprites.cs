using System.Drawing.Drawing2D;
using ChickenGunRun.Core;
using ChickenGunRun.Data;

namespace ChickenGunRun.Game;

/// <summary>Все персонажи нарисованы кодом из простых фигур: картинки-ассеты не нужны.</summary>
public static class Sprites
{
    static SolidBrush B(Color c) => Ui.Brush(c);
    static readonly Color Dark = Color.FromArgb(25, 25, 30);

    /// <summary>Цыплёнок. (x, y) это точка под ногами.</summary>
    /// <param name="run">фаза бега</param>
    /// <param name="rot">поворот в градусах (сальто, смерть)</param>
    /// <param name="squash">1 = обычный, 0.5 = подкат</param>
    /// <param name="bazooka">0..1 насколько вытащена базука</param>
    /// <param name="aimUp">базука смотрит вверх</param>
    public static void Chicken(Graphics g, float x, float y, SkinDef skin, SkinDef gun, double run, float rot = 0, float squash = 1, float bazooka = 0, bool aimUp = false, bool dead = false, float scale = 1, double time = 0)
    {
        var st = g.Save();
        g.TranslateTransform(x, y - 30 * scale * squash);
        if (rot != 0) g.RotateTransform(rot);
        g.ScaleTransform(scale, scale * squash);

        var body = skin.Main;
        if (skin.Code == "chicken_rainbow")
        {
            double h = time * 2;
            body = Color.FromArgb((int)(150 + 105 * Math.Sin(h)), (int)(150 + 105 * Math.Sin(h + 2.1)), (int)(150 + 105 * Math.Sin(h + 4.2)));
        }

        // ноги
        if (squash > 0.8f)
        {
            float l1 = (float)Math.Sin(run) * 10, l2 = (float)Math.Sin(run + Math.PI) * 10;
            using var leg = new Pen(Color.FromArgb(255, 150, 0), 4);
            g.DrawLine(leg, -6, 18, -6 + l1, 30); g.DrawLine(leg, -6 + l1, 30, 0 + l1, 30);
            g.DrawLine(leg, 6, 18, 6 + l2, 30); g.DrawLine(leg, 6 + l2, 30, 12 + l2, 30);
        }
        // хвост, тело, крыло
        g.FillPolygon(B(Ui.Lerp(body, Color.Black, 0.15)), new PointF[] { new(-20, -4), new(-36, -18), new(-30, -2), new(-38, 4), new(-20, 10) });
        g.FillEllipse(B(body), -24, -18, 48, 40);
        float wing = (float)Math.Sin(run * 2) * 4;
        g.FillEllipse(B(Ui.Lerp(body, Color.Black, 0.12)), -14, -4 + wing, 24, 16);
        // голова
        g.FillEllipse(B(body), 6, -40, 30, 30);
        g.FillPolygon(B(skin.Accent), new PointF[] { new(12, -36), new(15, -48), new(20, -40), new(24, -50), new(27, -40), new(31, -46), new(31, -34) });
        g.FillPolygon(B(Color.FromArgb(255, 150, 0)), new PointF[] { new(34, -28), new(46, -24), new(34, -20) });
        g.FillEllipse(B(skin.Accent), 28, -18, 6, 9);
        if (skin.Code == "chicken_ninja") g.FillRectangle(B(skin.Accent), 6, -32, 30, 6);
        if (dead)
        {
            using var pen = new Pen(Dark, 2);
            g.DrawLine(pen, 22, -32, 30, -24); g.DrawLine(pen, 30, -32, 22, -24);
        }
        else
        {
            g.FillEllipse(B(Color.White), 21, -34, 11, 11);
            g.FillEllipse(B(Dark), 26, -31, 5, 5);
            using var brow = new Pen(Dark, 2.5f);
            g.DrawLine(brow, 19, -36, 32, -32); // злая бровь
        }

        // базука выезжает из-под перьев
        if (bazooka > 0)
        {
            var gs = g.Save();
            g.TranslateTransform(-4, -2);
            g.RotateTransform(aimUp ? -50 : -4);
            float len = 62 * bazooka;
            g.FillRectangle(B(gun.Main), -14, -8, len, 14);
            g.FillRectangle(B(gun.Accent), -18, -10, 8, 18);
            g.FillRectangle(B(gun.Accent), len - 18, -10, 7, 18);
            g.FillRectangle(B(gun.Accent), 6, 6, 6, 10);
            if (gun.Code == "bazooka_plasma") g.FillEllipse(B(Color.FromArgb(160, 180, 255, 255)), len - 16, -6, 10, 10);
            g.Restore(gs);
        }
        g.Restore(st);
    }

    public static void Car(Graphics g, float x, float y, int variant, bool truck)
    {
        Color[] cols = { Color.FromArgb(230, 40, 40), Color.FromArgb(40, 120, 240), Color.FromArgb(250, 200, 20), Color.FromArgb(40, 190, 90), Color.FromArgb(240, 240, 240) };
        var c = cols[variant % cols.Length];
        if (truck)
        {
            g.FillRectangle(B(Color.FromArgb(220, 220, 225)), x - 30, y - 104, 130, 84);
            g.FillRectangle(B(c), x - 78, y - 74, 50, 54);
            g.FillRectangle(B(Color.FromArgb(160, 220, 255)), x - 72, y - 66, 26, 22);
            Ui.Text(g, "КУРЫ", x + 34, y - 62, 22, c, center: true, outline: false);
            Wheel(g, x - 56, y - 14, 14); Wheel(g, x + 20, y - 14, 14); Wheel(g, x + 72, y - 14, 14);
            g.FillRectangle(B(Color.Yellow), x - 82, y - 40, 6, 8);
        }
        else
        {
            g.FillRectangle(B(c), x - 52, y - 36, 104, 24);
            g.FillPolygon(B(c), new PointF[] { new(x - 30, y - 36), new(x - 16, y - 58), new(x + 26, y - 58), new(x + 40, y - 36) });
            g.FillPolygon(B(Color.FromArgb(160, 220, 255)), new PointF[] { new(x - 24, y - 37), new(x - 13, y - 54), new(x + 2, y - 54), new(x + 2, y - 37) });
            g.FillRectangle(B(Color.FromArgb(160, 220, 255)), x + 7, y - 54, 18, 17);
            Wheel(g, x - 30, y - 12, 12); Wheel(g, x + 30, y - 12, 12);
            g.FillRectangle(B(Color.Yellow), x - 54, y - 30, 6, 8);
            // злые глаза-фары
            using var pen = new Pen(Dark, 2); g.DrawLine(pen, x - 56, y - 34, x - 46, y - 30);
        }
    }

    static void Wheel(Graphics g, float x, float y, float r)
    {
        g.FillEllipse(B(Dark), x - r, y - r, r * 2, r * 2);
        g.FillEllipse(B(Color.Silver), x - r / 2, y - r / 2, r, r);
    }

    public static void Fox(Graphics g, float x, float y, double run)
    {
        var c = Color.FromArgb(240, 120, 30);
        float bob = (float)Math.Sin(run * 2) * 3;
        using (var leg = new Pen(Color.FromArgb(70, 40, 20), 5))
        {
            float l = (float)Math.Sin(run) * 9;
            g.DrawLine(leg, x - 14, y - 18, x - 14 - l, y); g.DrawLine(leg, x + 16, y - 18, x + 16 + l, y);
        }
        g.FillPolygon(B(c), new PointF[] { new(x + 24, y - 30 + bob), new(x + 60, y - 46 + bob), new(x + 54, y - 18 + bob) });
        g.FillEllipse(B(Color.White), x + 48, y - 42 + bob, 14, 14);
        g.FillEllipse(B(c), x - 26, y - 40 + bob, 56, 28);
        g.FillPolygon(B(c), new PointF[] { new(x - 20, y - 46 + bob), new(x - 52, y - 30 + bob), new(x - 22, y - 16 + bob) });
        g.FillPolygon(B(c), new PointF[] { new(x - 30, y - 44 + bob), new(x - 28, y - 62 + bob), new(x - 18, y - 46 + bob) });
        g.FillPolygon(B(Color.White), new PointF[] { new(x - 52, y - 30 + bob), new(x - 34, y - 28 + bob), new(x - 30, y - 20 + bob) });
        g.FillEllipse(B(Dark), x - 56, y - 34 + bob, 7, 7);
        g.FillEllipse(B(Color.Yellow), x - 38, y - 40 + bob, 7, 6);
        g.FillEllipse(B(Dark), x - 37, y - 39 + bob, 3, 4);
        // зубы
        g.FillPolygon(B(Color.White), new PointF[] { new(x - 46, y - 25 + bob), new(x - 43, y - 18 + bob), new(x - 40, y - 24 + bob) });
    }

    public static void Eagle(Graphics g, float x, float y, double flap)
    {
        var c = Color.FromArgb(110, 70, 40);
        float w = (float)Math.Sin(flap * 3) * 22;
        g.FillPolygon(B(Ui.Lerp(c, Color.Black, 0.2)), new PointF[] { new(x - 4, y - 4), new(x + 18, y - 28 - w), new(x + 58, y - 22 - w), new(x + 22, y + 4) });
        g.FillEllipse(B(c), x - 22, y - 12, 50, 24);
        g.FillPolygon(B(c), new PointF[] { new(x - 6, y - 2), new(x + 10, y - 30 + w), new(x + 46, y - 30 + w), new(x + 18, y + 6) });
        g.FillEllipse(B(Color.White), x - 36, y - 16, 24, 20);
        g.FillPolygon(B(Color.Gold), new PointF[] { new(x - 36, y - 8), new(x - 50, y - 2), new(x - 34, y + 2) });
        g.FillEllipse(B(Dark), x - 30, y - 12, 5, 5);
        using var pen = new Pen(Dark, 2); g.DrawLine(pen, x - 34, y - 15, x - 22, y - 11);
        using var claw = new Pen(Color.Gold, 3);
        g.DrawLine(claw, x - 2, y + 10, x - 10, y + 22); g.DrawLine(claw, x + 10, y + 10, x + 4, y + 22);
    }

    public static void Alien(Graphics g, float x, float y, double run)
    {
        var c = Color.FromArgb(90, 230, 90);
        float bob = (float)Math.Sin(run * 2) * 3;
        using (var leg = new Pen(Ui.Lerp(c, Color.Black, 0.3), 5))
        {
            float l = (float)Math.Sin(run) * 8;
            g.DrawLine(leg, x - 8, y - 22, x - 8 - l, y); g.DrawLine(leg, x + 8, y - 22, x + 8 + l, y);
            g.DrawLine(leg, x - 12, y - 38 + bob, x - 34, y - 34 + bob);
        }
        g.FillRectangle(B(Color.Silver), x - 48, y - 40 + bob, 18, 7); // бластер
        g.FillEllipse(B(Ui.Lerp(c, Color.Black, 0.15)), x - 16, y - 48 + bob, 32, 30);
        g.FillEllipse(B(c), x - 26, y - 84 + bob, 52, 44);
        g.FillEllipse(B(Dark), x - 20, y - 70 + bob, 16, 20); g.FillEllipse(B(Dark), x + 2, y - 70 + bob, 16, 20);
        g.FillEllipse(B(Color.White), x - 16, y - 66 + bob, 4, 5); g.FillEllipse(B(Color.White), x + 6, y - 66 + bob, 4, 5);
        using var ant = new Pen(c, 2);
        g.DrawLine(ant, x - 8, y - 82 + bob, x - 14, y - 96 + bob); g.DrawLine(ant, x + 8, y - 82 + bob, x + 14, y - 96 + bob);
        g.FillEllipse(B(Color.Magenta), x - 17, y - 100 + bob, 6, 6); g.FillEllipse(B(Color.Magenta), x + 11, y - 100 + bob, 6, 6);
    }

    public static void Ufo(Graphics g, float x, float y, double t, float scale = 1)
    {
        var st = g.Save();
        g.TranslateTransform(x, y + (float)Math.Sin(t * 4) * 4);
        g.ScaleTransform(scale, scale);
        g.FillEllipse(B(Color.FromArgb(150, 160, 230, 255)), -20, -26, 40, 34);
        g.FillEllipse(B(Color.FromArgb(90, 230, 90)), -8, -18, 16, 14);
        g.FillEllipse(B(Color.FromArgb(150, 150, 170)), -46, -8, 92, 24);
        g.FillEllipse(B(Color.FromArgb(100, 100, 120)), -30, 4, 60, 12);
        for (int i = 0; i < 5; i++)
            g.FillEllipse(B((int)(t * 6 + i) % 2 == 0 ? Color.Yellow : Color.Red), -38 + i * 17, 0, 7, 7);
        g.Restore(st);
    }

    public static void Asteroid(Graphics g, float x, float y, float r, double spin)
    {
        var st = g.Save();
        g.TranslateTransform(x, y); g.RotateTransform((float)(spin * 90));
        g.FillPolygon(B(Color.FromArgb(120, 105, 95)), new PointF[] { new(-r, -r * 0.3f), new(-r * 0.4f, -r), new(r * 0.5f, -r * 0.8f), new(r, 0), new(r * 0.6f, r * 0.9f), new(-r * 0.5f, r * 0.8f) });
        g.FillEllipse(B(Color.FromArgb(85, 75, 70)), -r * 0.4f, -r * 0.4f, r * 0.5f, r * 0.5f);
        g.FillEllipse(B(Color.FromArgb(85, 75, 70)), r * 0.1f, r * 0.1f, r * 0.4f, r * 0.35f);
        g.Restore(st);
    }

    public static void Barrier(Graphics g, float x, float groundY)
    {
        g.FillRectangle(B(Color.FromArgb(90, 90, 100)), x - 5, groundY - 120, 10, 120);
        for (int i = 0; i < 7; i++)
            g.FillRectangle(B(i % 2 == 0 ? Color.Red : Color.White), x - 126 + i * 18, groundY - 72, 18, 14);
        g.FillEllipse(B(Color.Orange), x - 8, groundY - 132, 16, 16);
    }

    public static void Crates(Graphics g, float x, float groundY, bool space)
    {
        if (space) { Asteroid(g, x, groundY - 44, 46, 0.3); return; }
        void Box(float bx, float by)
        {
            g.FillRectangle(B(Color.FromArgb(180, 130, 70)), bx, by, 40, 40);
            using var pen = new Pen(Color.FromArgb(110, 75, 35), 3);
            g.DrawRectangle(pen, bx, by, 40, 40); g.DrawLine(pen, bx, by, bx + 40, by + 40); g.DrawLine(pen, bx + 40, by, bx, by + 40);
        }
        Box(x - 42, groundY - 40); Box(x + 2, groundY - 40); Box(x - 20, groundY - 80);
    }

    public static void PowerUpItem(Graphics g, float x, float y, PowerUp p, double t)
    {
        float glow = 30 + (float)Math.Sin(t * 6) * 6;
        g.FillEllipse(B(Color.FromArgb(70, 255, 255, 150)), x - glow, y - glow, glow * 2, glow * 2);
        switch (p)
        {
            case PowerUp.Egg:
                g.FillEllipse(B(Color.Gold), x - 13, y - 18, 26, 34);
                g.FillEllipse(B(Color.FromArgb(255, 245, 170)), x - 7, y - 12, 8, 12);
                break;
            case PowerUp.Pepper:
                g.FillPolygon(B(Color.FromArgb(230, 30, 30)), new PointF[] { new(x - 12, y - 12), new(x + 10, y - 14), new(x + 16, y + 2), new(x - 4, y + 20) });
                g.FillRectangle(B(Color.Green), x - 4, y - 22, 6, 10);
                break;
            default:
                g.FillRectangle(B(Color.FromArgb(60, 60, 70)), x - 22, y - 8, 44, 16);
                g.FillRectangle(B(Color.Red), x + 14, y - 12, 10, 24);
                g.FillPolygon(B(Color.Orange), new PointF[] { new(x - 22, y - 8), new(x - 34, y), new(x - 22, y + 8) });
                break;
        }
    }

    /// <summary>Вспышка взрыва. k: 0..1 прогресс.</summary>
    public static void Explosion(Graphics g, float x, float y, float k, float size, Color blood)
    {
        if (k <= 0 || k >= 1) return;
        float r = size * (0.3f + k);
        int a = (int)(255 * (1 - k));
        g.FillEllipse(B(Color.FromArgb(a, 255, 120, 0)), x - r, y - r, r * 2, r * 2);
        g.FillEllipse(B(Color.FromArgb(a, 255, 230, 80)), x - r * 0.6f, y - r * 0.6f, r * 1.2f, r * 1.2f);
        g.FillEllipse(B(Color.FromArgb(a, 255, 255, 255)), x - r * 0.25f, y - r * 0.25f, r * 0.5f, r * 0.5f);
        using var pen = new Pen(Color.FromArgb(a, blood), 5);
        for (int i = 0; i < 8; i++)
        {
            double ang = i * Math.PI / 4 + 0.3;
            g.DrawLine(pen, x + (float)Math.Cos(ang) * r * 0.8f, y + (float)Math.Sin(ang) * r * 0.8f, x + (float)Math.Cos(ang) * r * 1.5f, y + (float)Math.Sin(ang) * r * 1.5f);
        }
    }

    public static void Rocket(Graphics g, float x, float y, float angleDeg)
    {
        var st = g.Save();
        g.TranslateTransform(x, y); g.RotateTransform(angleDeg);
        g.FillPolygon(B(Color.Orange), new PointF[] { new(-14, -4), new(-34, 0), new(-14, 4) });
        g.FillRectangle(B(Color.FromArgb(80, 80, 90)), -14, -5, 22, 10);
        g.FillPolygon(B(Color.Red), new PointF[] { new(8, -6), new(20, 0), new(8, 6) });
        g.Restore(st);
    }

    /// <summary>Босс 5 уровня: фермер на комбайне.</summary>
    public static void BossFarmer(Graphics g, float x, float y, double t, bool hurt)
    {
        float sh = (float)Math.Sin(t * 20) * 2;
        var body = hurt ? Color.White : Color.FromArgb(40, 150, 60);
        g.FillRectangle(B(body), x - 60, y - 150 + sh, 190, 110);
        g.FillRectangle(B(Color.FromArgb(160, 220, 255)), x - 44, y - 138 + sh, 70, 56);
        // фермер в кабине
        g.FillEllipse(B(Color.FromArgb(240, 190, 150)), x - 26, y - 128 + sh, 34, 36);
        g.FillRectangle(B(Color.FromArgb(200, 170, 80)), x - 36, y - 134 + sh, 54, 8);
        g.FillRectangle(B(Color.FromArgb(200, 170, 80)), x - 24, y - 148 + sh, 30, 16);
        using (var pen = new Pen(Dark, 3)) { g.DrawLine(pen, x - 22, y - 116 + sh, x - 10, y - 110 + sh); g.DrawLine(pen, x + 4, y - 116 + sh, x - 6, y - 110 + sh); }
        g.FillRectangle(B(Color.FromArgb(120, 30, 30)), x - 16, y - 102 + sh, 16, 4);
        g.FillRectangle(B(Color.FromArgb(70, 70, 80)), x + 90, y - 190 + sh, 14, 44);
        Wheel(g, x - 20, y - 34, 34); Wheel(g, x + 96, y - 24, 24);
        // жатка с вращающимися ножами
        g.FillRectangle(B(Color.FromArgb(200, 40, 40)), x - 150, y - 60, 96, 14);
        var st = g.Save();
        g.TranslateTransform(x - 110, y - 34); g.RotateTransform((float)(-t * 500 % 360));
        using (var blade = new Pen(Color.Silver, 6))
            for (int i = 0; i < 4; i++) { g.RotateTransform(45); g.DrawLine(blade, -40, 0, 40, 0); }
        g.Restore(st);
    }

    /// <summary>Босс 10 уровня: НЛО-матка.</summary>
    public static void BossUfo(Graphics g, float x, float y, double t, bool hurt)
    {
        float bob = (float)Math.Sin(t * 2) * 10;
        y += bob;
        g.FillPolygon(B(Color.FromArgb(40, 120, 255, 120)), new PointF[] { new(x - 40, y + 20), new(x + 40, y + 20), new(x + 90, y + 220), new(x - 90, y + 220) });
        g.FillEllipse(B(hurt ? Color.White : Color.FromArgb(150, 200, 120, 255)), x - 70, y - 90, 140, 110);
        g.FillEllipse(B(Color.FromArgb(90, 230, 90)), x - 30, y - 66, 60, 54);
        g.FillEllipse(B(Dark), x - 22, y - 50, 18, 24); g.FillEllipse(B(Dark), x + 4, y - 50, 18, 24);
        g.FillEllipse(B(hurt ? Color.White : Color.FromArgb(130, 130, 160)), x - 170, y - 30, 340, 80);
        g.FillEllipse(B(Color.FromArgb(80, 80, 110)), x - 110, y + 16, 220, 40);
        for (int i = 0; i < 9; i++)
            g.FillEllipse(B((int)(t * 8 + i) % 3 == 0 ? Color.Yellow : Color.Red), x - 150 + i * 36, y, 14, 14);
    }
}
