using System.Drawing.Drawing2D;
using ChickenGunRun.Core;
using ChickenGunRun.Game;

namespace ChickenGunRun.Scenes;

public sealed partial class GameScene
{
    float EventX(ChartEvent e, double t, double factor = 1) => ChickX + (float)((e.Time - t) * _speed * factor);

    /// <summary>Где враг находится в момент t. idx: номер врага в стае (для 🫶).</summary>
    PointF EnemyPos(ChartEvent e, double t, int idx, bool up)
    {
        double dt = e.Time - t;
        if (up)
        {
            float x = ChickX + 30 + (float)(dt * _speed * 0.9) + idx * 40;
            float y = GroundY - 80 - (float)(Math.Clamp(dt / 1.3, 0, 1) * 210) - idx * 20;
            return new PointF(x, y);
        }
        else
        {
            float x = ChickX + 55 + (float)(dt * _speed * 1.15) + idx * 55;
            float y = GroundY;
            if (dt is > 0 and < 0.35) y -= (float)Math.Sin(Math.PI * (1 - dt / 0.35)) * 40; // прыжок на цыплёнка
            return new PointF(x, y);
        }
    }

    PointF BossPos(double t)
    {
        float slide = (float)Math.Clamp((t - _bossStart) / 2.0, 0, 1);
        float x = Ui.W + 260 - slide * 470;
        return _def.Number == 10 ? new PointF(x - 30, 170) : new PointF(x, GroundY - 80);
    }

    public override void Draw(Graphics g)
    {
        double t = _phase switch
        {
            Phase.Replay => _replayT,
            Phase.Dying => _deathTime + Math.Min(0.75, App.Now - _phaseSince), // цыплёнок отлетает
            Phase.Dead => _deathTime + 0.75,
            _ => _t
        };
        var st = g.Save();
        if (_shake > 0.5) g.TranslateTransform(App.Rng.Next(-(int)_shake, (int)_shake + 1), App.Rng.Next(-(int)_shake, (int)_shake + 1));

        _bg.Draw(g, t * _speed);
        DrawGround(g, t);
        if (t >= _bossStart && t < _bossDeadAt + 0.2) DrawBoss(g, t);
        foreach (var e in _events)
        {
            double dt = e.Time - t;
            if (dt > 3.2) break;
            if (dt < -1.5) continue;
            DrawEvent(g, e, t);
        }
        DrawChicken(g, t);
        foreach (var r in _rockets)
            if (t >= r.T0 && t < r.T1)
            {
                float k = (float)((t - r.T0) / (r.T1 - r.T0));
                float ang = (float)(Math.Atan2(r.To.Y - r.From.Y, r.To.X - r.From.X) * 180 / Math.PI);
                Sprites.Rocket(g, r.From.X + (r.To.X - r.From.X) * k, r.From.Y + (r.To.Y - r.From.Y) * k, ang);
            }
        foreach (var b in _booms)
            Sprites.Explosion(g, b.X - (float)((t - b.Time) * _speed * 0.3), b.Y, (float)((t - b.Time) / 0.45), b.Size, b.Gore ? b.Blood : Color.Orange);
        _fx.Draw(g);
        if (Rage || Pepper) DrawSpeedLines(g);
        g.Restore(st);

        if (Rage) DrawRageFrame(g);
        if (App.Now < _slowUntil && _phase == Phase.Playing)
        {
            // киношные полосы во время выстрела
            g.FillRectangle(Ui.Brush(Color.Black), 0, 0, Ui.W, 26);
            g.FillRectangle(Ui.Brush(Color.Black), 0, Ui.H - 26, Ui.W, 26);
        }

        DrawHud(g, t);
        foreach (var p in _popups)
        {
            float age = (float)(App.Now - p.Born);
            Ui.Text(g, p.Text, p.X, p.Y - age * 60, p.Size * (1 + Math.Max(0, 0.15f - age) * 3), Color.FromArgb((int)(255 * Math.Clamp(1.1 - age, 0, 1)), p.Color), center: true);
        }
        DrawOverlay(g);
    }

    void DrawGround(Graphics g, double t)
    {
        // Собираем дыры (бездна или промежуток между планетами) и рисуем землю кусками между ними
        var gaps = new List<(float c, float half)>();
        foreach (var e in _events)
        {
            double dt = e.Time - t;
            if (dt > 3.5) break;
            if (dt < -3) continue;
            if (e.Kind == EventKind.LongJump) gaps.Add((EventX(e, t), 115));
            else if (Space && e.Kind is EventKind.Jump or EventKind.JumpShoot) gaps.Add((EventX(e, t), 62));
        }
        float cur = -40;
        int seg = 0;
        foreach (var (c, half) in gaps)
        {
            if (c - half > cur) Segment(g, cur, c - half, t, seg);
            cur = Math.Max(cur, c + half); seg++;
        }
        if (cur < Ui.W + 40) Segment(g, cur, Ui.W + 40, t, seg);
    }

    void Segment(Graphics g, float x0, float x1, double t, int seg)
    {
        if (x1 < -40 || x0 > Ui.W + 40 || x1 - x0 < 2) return;
        if (Space)
        {
            using var path = Ui.Rounded(new RectangleF(x0, GroundY, x1 - x0, 400), Math.Min(40, (x1 - x0) / 2));
            g.FillPath(Ui.Brush(_bg.Ground), path);
            g.FillRectangle(Ui.Brush(_bg.GroundTop), x0 + 14, GroundY, Math.Max(0, x1 - x0 - 28), 5);
            // кратеры едут вместе с планетой
            float off = (float)(t * _speed % 170);
            for (float cx = -off; cx < Ui.W + 170; cx += 170)
                if (cx > x0 + 20 && cx < x1 - 50) g.FillEllipse(Ui.Brush(Color.FromArgb(60, 0, 0, 0)), cx, GroundY + 30, 40, 16);
        }
        else
        {
            g.FillRectangle(Ui.Brush(_bg.Ground), x0, GroundY, x1 - x0, Ui.H - GroundY);
            g.FillRectangle(Ui.Brush(_bg.GroundTop), x0, GroundY, x1 - x0, 6);
            float off = (float)(t * _speed % 120);
            for (float dx = -off; dx < Ui.W + 120; dx += 120)
                if (dx > x0 && dx + 50 < x1) g.FillRectangle(Ui.Brush(Color.FromArgb(230, 230, 120)), dx, GroundY + 60, 50, 6);
            // полосатые края у бездны
            for (int i = 0; i < 3; i++)
            {
                if (x0 > -30) g.FillRectangle(Ui.Brush(i % 2 == 0 ? Color.Yellow : Color.Black), x0, GroundY + 6 + i * 10, 10, 10);
                if (x1 < Ui.W + 30) g.FillRectangle(Ui.Brush(i % 2 == 0 ? Color.Yellow : Color.Black), x1 - 10, GroundY + 6 + i * 10, 10, 10);
            }
        }
    }

    void DrawEvent(Graphics g, ChartEvent e, double t)
    {
        bool done = e.ResolvedAt <= t;
        bool ok = done && e.Rating != Rating.Miss;
        bool killed = ok && t >= e.ResolvedAt + 0.12;
        float x = EventX(e, t);
        double run = t * 14;

        void Front(int idx)
        {
            var p = EnemyPos(e, t, idx, false);
            if (p.X < -80 || p.X > Ui.W + 80) return;
            if (Space) Sprites.Alien(g, p.X, p.Y, run + idx); else Sprites.Fox(g, p.X, p.Y, run + idx);
        }
        void Up(int idx)
        {
            var p = EnemyPos(e, t, idx, true);
            if (p.X < -80 || p.X > Ui.W + 80) return;
            if (Space) Sprites.Ufo(g, p.X, p.Y, t + idx); else Sprites.Eagle(g, p.X, p.Y, t * 4 + idx);
        }
        void Vehicle(bool truck)
        {
            float cx = EventX(e, t, truck ? 1.2 : 1.3);
            if (cx > -160 && cx < Ui.W + 160) Sprites.Car(g, cx, GroundY, e.Variant, truck);
        }
        void Low()
        {
            if (Space)
            {
                float ax = EventX(e, t, 1.5);
                if (ax > -60 && ax < Ui.W + 60) Sprites.Asteroid(g, ax, GroundY - 82, 28, t * 3);
            }
            else if (x > -140 && x < Ui.W + 140) Sprites.Barrier(g, x + 60, GroundY);
        }

        switch (e.Kind)
        {
            case EventKind.Jump:
                if (!Space) Vehicle(false);
                break;
            case EventKind.JumpShoot:
                if (!Space) Vehicle(false);
                if (!killed) Front(1);
                break;
            case EventKind.LongJump:
                if (!Space && x - 150 > -40 && x < Ui.W + 200)
                {
                    g.FillRectangle(Ui.Brush(Color.Gray), x - 138, GroundY - 50, 4, 50);
                    g.FillPolygon(Ui.Brush(Color.Yellow), new PointF[] { new(x - 136, GroundY - 80), new(x - 154, GroundY - 48), new(x - 118, GroundY - 48) });
                    Ui.Text(g, "!", x - 136, GroundY - 60, 18, Color.Black, center: true, outline: false);
                }
                break;
            case EventKind.Flip:
                if (!Space) Vehicle(true);
                else
                    for (int i = 0; i < 4; i++)
                    {
                        float ax = EventX(e, t, 1.4) + i * 22;
                        if (ax > -60 && ax < Ui.W + 60) Sprites.Asteroid(g, ax, GroundY - 18 - i * 27, 16, t * 4 + i);
                    }
                break;
            case EventKind.Slide: Low(); break;
            case EventKind.SlideShoot:
                Low();
                if (!killed) Up(1);
                break;
            case EventKind.Smash:
                if (!(ok && t >= Math.Max(e.ResolvedAt, e.Time - 0.06)) && x > -100 && x < Ui.W + 100) Sprites.Crates(g, x + 70, GroundY, Space);
                break;
            case EventKind.ShootFront: if (!killed) Front(0); break;
            case EventKind.ShootUp: if (!killed) Up(0); break;
            case EventKind.Mega:
                if (!killed) { Front(0); Up(1); Front(2); }
                break;
            case EventKind.Pickup:
                if (!ok && x > -40 && x < Ui.W + 40)
                    Sprites.PowerUpItem(g, x + 30, GroundY - 78 + (float)Math.Sin(t * 5) * 6, e.Power, t);
                break;
        }
    }

    void DrawBoss(Graphics g, double t)
    {
        var p = BossPos(t);
        bool hurt = t >= _bossHurtAt && t < _bossHurtAt + 0.12;
        if (_def.Number == 10) Sprites.BossUfo(g, p.X, p.Y, t, hurt);
        else Sprites.BossFarmer(g, p.X, GroundY, t, hurt);
        // полоска здоровья
        float w = 300, k = _bossMaxHp == 0 ? 0 : _bossHp / (float)_bossMaxHp;
        g.FillRectangle(Ui.Brush(Color.FromArgb(200, 0, 0, 0)), Ui.W / 2f - w / 2 - 3, 122, w + 6, 20);
        g.FillRectangle(Ui.Brush(Color.Red), Ui.W / 2f - w / 2, 125, w * Math.Max(0, k), 14);
        Ui.Text(g, _def.Number == 10 ? "НЛО-МАТКА" : "ФЕРМЕР НА КОМБАЙНЕ", Ui.W / 2f, 112, 14, Color.White, center: true);
    }

    void DrawChicken(Graphics g, double t)
    {
        float x = ChickX, yOff = 0, rot = 0, squash = 1;
        bool dead = t >= _deathTime;
        if (dead)
        {
            float d = (float)(t - _deathTime);
            if (FellInGap) { yOff = -d * d * 1100; rot = d * 400; }
            else { x -= Math.Min(d, 0.75f) * 160; yOff = Math.Max(0, 300 * d - 400 * d * d); rot = -Math.Min(d * 360, 90); if (d > 0.75f) yOff = -14; }
        }
        else
        {
            for (int i = _actions.Count - 1; i >= 0; i--)
            {
                var a = _actions[i];
                if (t < a.T0 || t >= a.T1) continue;
                float p = (float)((t - a.T0) / (a.T1 - a.T0));
                float arc = (float)Math.Sin(Math.PI * p);
                switch (a.Type)
                {
                    case ActionType.Jump: yOff = 125 * arc; break;
                    case ActionType.LongJump: yOff = 155 * arc; rot = -12 + 24 * p; break;
                    case ActionType.Flip: yOff = 140 * arc; rot = 360 * p; break;
                    case ActionType.Slide: squash = 0.5f; rot = -8; break;
                    case ActionType.Smash: x += 50 * arc; break;
                }
                break;
            }
        }

        float bz = 0; bool up = false;
        foreach (var (t0, u) in _shots)
            if (t >= t0 && t < t0 + 0.55) { bz = (float)Math.Min(1, Math.Min((t - t0) / 0.06, (t0 + 0.55 - t) / 0.12)); up = u; }

        float y = GroundY - yOff;
        if (!dead)
        {
            if (yOff > 4) g.FillEllipse(Ui.Brush(Color.FromArgb(70, 0, 0, 0)), x - 22, GroundY - 4, 44, 10);
            if (Rage)
                for (int i = 0; i < 5; i++)
                {
                    float fy = (float)((App.Now * 3 + i * 0.2) % 1);
                    g.FillEllipse(Ui.Brush(Color.FromArgb((int)(180 * (1 - fy)), 255, (int)(200 * (1 - fy)), 0)), x - 30 + i * 12, y - 20 - fy * 70, 16, 22);
                }
            if (_shield)
            {
                using var pen = new Pen(Color.FromArgb(200, 255, 215, 0), 3);
                g.DrawEllipse(pen, x - 42, y - 82, 84, 92);
                g.FillEllipse(Ui.Brush(Color.FromArgb(40, 255, 215, 0)), x - 42, y - 82, 84, 92);
            }
        }
        Sprites.Chicken(g, x, y, _skin, _gun, t * 22, rot, squash, bz, up, dead, 1, App.Now);

        if (App.Now < _eggUntil)
        {
            Ui.Panel(g, new RectangleF(x + 30, y - 120, 64, 50), Color.White, Color.Black);
            g.DrawString("🖕", Ui.Font(30, false, true), Ui.Brush(Color.Black), x + 40, y - 118);
        }
    }

    void DrawSpeedLines(Graphics g)
    {
        using var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 2);
        for (int i = 0; i < 9; i++)
        {
            float y = 130 + i * 31;
            float x = Ui.W - (float)((App.Now * 900 + i * 173) % (Ui.W + 200));
            g.DrawLine(pen, x, y, x + 120, y);
        }
    }

    void DrawRageFrame(Graphics g)
    {
        int a = 90 + (int)(Math.Sin(App.Now * 12) * 50);
        using var pen = new Pen(Color.FromArgb(a, 255, 90, 0), 18);
        g.DrawRectangle(pen, 0, 0, Ui.W, Ui.H);
        g.FillRectangle(Ui.Brush(Color.FromArgb(22, 255, 80, 0)), 0, 0, Ui.W, Ui.H);
    }

    // ------------------------------------------------------------------ интерфейс

    void DrawHud(Graphics g, double t)
    {
        const float laneX = 150, laneY = 56, px = 290;
        g.FillRectangle(Ui.Brush(Color.FromArgb(150, 0, 0, 0)), 0, 0, Ui.W, 108);

        // Кольцо-мишень пульсирует в такт
        double beatPhase = (t / _def.Beat) % 1; if (beatPhase < 0) beatPhase += 1;
        float pulse = (float)(1 - beatPhase) * 8;
        using (var pen = new Pen(Color.White, 4))
            g.DrawEllipse(pen, laneX - 32 - pulse, laneY - 32 - pulse, 64 + pulse * 2, 64 + pulse * 2);
        g.FillRectangle(Ui.Brush(Color.FromArgb(120, 255, 255, 255)), laneX - 1, 4, 2, 100);

        ChartEvent next = null;
        foreach (var e in _events)
        {
            double dt = e.Time - t;
            if (dt > 3) break;
            if (dt < -0.3 || e.ResolvedAt <= t) continue;
            next ??= e;
            float x = laneX + (float)(dt * px);
            if (e.TwoHands)
            {
                g.DrawImage(Ui.GestureIcon(e.G1, 48), x - 24, laneY - 50);
                g.DrawImage(Ui.GestureIcon(e.G2, 48), x - 24, laneY + 2);
            }
            else g.DrawImage(Ui.GestureIcon(e.G1, 60), x - 30, laneY - 30);
        }

        // Подсказка что делать (на первых уровнях и в тренировке)
        if (next != null && (_training || _def.Number is >= 1 and <= 3))
        {
            var i1 = Gestures.Info(next.G1);
            string hint = i1.Emoji + " " + i1.Action.ToUpper();
            if (next.TwoHands) { var i2 = Gestures.Info(next.G2); hint += "  +  " + i2.Emoji + " " + i2.Action.ToUpper(); }
            if (next.TwoHands) hint += "  (ДВЕ РУКИ)";
            Ui.Text(g, hint, ChickX + 30, GroundY - 190, 20, i1.Color, center: true);
        }

        // Счёт, комбо, уровень
        string title = _training ? "ТРЕНИРОВКА" : _def.Endless ? "БЕСКОНЕЧНЫЙ РЕЖИМ" : _def.Special ? "SPECIAL: " + _def.Title.ToUpper() : $"УРОВЕНЬ {_def.Number}: {_def.Title.ToUpper()}";
        Ui.Text(g, title, Ui.W - 12 - g.MeasureString(title, Ui.Font(13)).Width, 6, 13, Color.Silver);
        string score = _score.ToString("N0");
        Ui.Text(g, score, Ui.W - 12 - g.MeasureString(score, Ui.Font(34)).Width, 22, 34, Color.White);
        if (_combo > 1)
        {
            string combo = "КОМБО x" + _combo;
            Ui.Text(g, combo, Ui.W - 12 - g.MeasureString(combo, Ui.Font(18)).Width, 66, 18, Rage ? Color.OrangeRed : Color.Gold);
        }

        // Полоска ярости и статусы
        float rk = Rage ? (float)((_rageUntil - t) / 12) : Math.Min(1, _streak / 20f);
        g.FillRectangle(Ui.Brush(Color.FromArgb(120, 0, 0, 0)), 10, 112, 160, 10);
        g.FillRectangle(Ui.Brush(Rage ? Color.OrangeRed : Color.Orange), 10, 112, 160 * Math.Clamp(rk, 0, 1), 10);
        Ui.Text(g, Rage ? "ЯРОСТЬ x2" : "ярость", 176, 109, 12, Rage ? Color.OrangeRed : Color.White);
        float sx = 10;
        if (_shield) { Ui.Text(g, "🥚 ЩИТ", sx, 128, 14, Color.Gold); sx += 80; }
        if (Pepper) Ui.Text(g, $"🌶 x1.5  {(_pepperUntil - t):0}с", sx, 128, 14, Color.OrangeRed);

        // Прогресс уровня
        if (!_def.Endless && _events.Count > 0)
        {
            float k = (float)Math.Clamp(t / (_events[^1].Time + 2), 0, 1);
            g.FillRectangle(Ui.Brush(Color.FromArgb(120, 255, 255, 255)), 0, 105, Ui.W, 3);
            g.FillRectangle(Ui.Brush(Color.Lime), 0, 105, Ui.W * k, 3);
        }

        // Название уровня в начале
        if (t < 3 && _phase == Phase.Playing)
        {
            int a = (int)(255 * Math.Clamp(3 - t, 0, 1));
            Ui.Text(g, title, Ui.W / 2f, 220, 44, Color.FromArgb(a, Color.White), center: true);
            Ui.Text(g, _training ? "Смерти нет, просто учи жесты" : "Показывай жест, когда значок доходит до кольца", Ui.W / 2f, 266, 18, Color.FromArgb(a, Color.Gold), center: true);
            if (_def.Track != "") Ui.Text(g, "♪ " + _def.Track, Ui.W / 2f, 296, 16, Color.FromArgb(a, Color.White), center: true);
        }
    }

    void DrawOverlay(Graphics g)
    {
        float cx = Ui.W / 2f;
        switch (_phase)
        {
            case Phase.Resume:
                int n = (int)Math.Ceiling(_resumeAt - App.Now);
                Ui.Text(g, n.ToString(), cx, 250, 140, Color.White, center: true);
                Ui.Text(g, "ПРИГОТОВЬСЯ", cx, 340, 26, Color.Gold, center: true);
                break;
            case Phase.Paused:
                g.FillRectangle(Ui.Brush(Color.FromArgb(170, 0, 0, 0)), 0, 0, Ui.W, Ui.H);
                Ui.Text(g, "ПАУЗА", cx, 200, 70, Color.White, center: true);
                Ui.Text(g, "ENTER: продолжить     R: заново     ESC: в меню", cx, 280, 20, Color.Gold, center: true);
                break;
            case Phase.Replay:
                g.FillRectangle(Ui.Brush(Color.FromArgb(60, 120, 0, 0)), 0, 0, Ui.W, Ui.H);
                g.FillRectangle(Ui.Brush(Color.Black), 0, 108, Ui.W, 30);
                g.FillRectangle(Ui.Brush(Color.Black), 0, Ui.H - 40, Ui.W, 40);
                if ((int)(App.Now * 2) % 2 == 0) Ui.Text(g, "● ПОВТОР", 20, 112, 18, Color.Red);
                if (_replayT >= _deathTime) Ui.Text(g, _deathText, cx, 250, 90, Color.FromArgb(230, 30, 30), center: true);
                break;
            case Phase.Dead:
                g.FillRectangle(Ui.Brush(Color.FromArgb(150, 60, 0, 0)), 0, 0, Ui.W, Ui.H);
                Ui.Text(g, _deathText, cx, 210, 96, Color.FromArgb(230, 30, 30), center: true);
                Ui.Text(g, $"Счёт: {_score:N0}    Комбо: {_maxCombo}", cx, 290, 22, Color.White, center: true);
                Ui.Text(g, "Покажи 👊 или нажми ENTER, чтобы начать уровень заново", cx, 340, 22, Color.Gold, center: true);
                Ui.Text(g, "ESC: в меню", cx, 372, 16, Color.Silver, center: true);
                break;
            case Phase.Complete:
                DrawResults(g);
                break;
        }
    }

    void DrawResults(Graphics g)
    {
        float cx = Ui.W / 2f;
        bool died = _deathTime != double.MaxValue;
        g.FillRectangle(Ui.Brush(Color.FromArgb(180, 0, 0, 20)), 0, 0, Ui.W, Ui.H);
        Ui.Panel(g, new RectangleF(cx - 270, 120, 540, 330), Color.FromArgb(235, 25, 25, 45), Color.Gold);
        string head = _training ? "ТРЕНИРОВКА ОКОНЧЕНА" : died ? "ЗАБЕГ ОКОНЧЕН" : _def.Boss ? "БОСС ПОВЕРЖЕН!" : "УРОВЕНЬ ПРОЙДЕН!";
        Ui.Text(g, head, cx, 158, 38, died ? Color.OrangeRed : Color.Gold, center: true);
        (string, string)[] rows =
        {
            ("Счёт", _score.ToString("N0")),
            ("Точность", $"{Accuracy:0.0}%"),
            ("PERFECT / GOOD / MISS", $"{_perfects} / {_hits - _perfects} / {_misses}"),
            ("Лучшее комбо", _maxCombo.ToString()),
            ("Монеты", _training ? "нет" : "+" + _coinsEarned),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            Ui.Text(g, rows[i].Item1, cx - 230, 200 + i * 34, 20, Color.Silver);
            Ui.Text(g, rows[i].Item2, cx + 60, 200 + i * 34, 22, Color.White);
        }
        if (_newRecord && !_training) Ui.Text(g, "★ НОВЫЙ РЕКОРД ★", cx, 384, 24, Color.Gold, center: true);
        bool hasNext = !_training && !_def.Endless && !_def.Special && !died && _def.Number < 10;
        string keys = hasNext ? "ENTER: следующий уровень     R: ещё раз     ESC: меню"
            : _def.Endless ? "ENTER: ещё раз     ESC: меню" : "ENTER: меню     R: ещё раз";
        Ui.Text(g, keys, cx, 424, 16, Color.Gold, center: true);
    }
}
