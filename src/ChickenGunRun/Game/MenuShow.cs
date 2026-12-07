using ChickenGunRun.Core;
using ChickenGunRun.Data;

namespace ChickenGunRun.Game;

/// <summary>
/// Живой фон для меню: цыплёнок бежит и расстреливает из базуки всё, что на него несётся.
/// Взрывы, обломки, огонь. Одна общая сцена на все экраны меню.
/// </summary>
public sealed class MenuShow
{
    sealed class Mob { public int Kind; public float X, Y, Speed; public bool Dying; public int Variant; }
    sealed class Blast { public float X, Y, Size; public double Born; public Color Blood; }
    sealed class Rocket { public float X, Y, TX, TY; public Mob Target; }
    sealed class Fire { public float X; public double Until; }

    const float GroundY = 430, ChickX = 150;
    readonly List<Mob> _mobs = new();
    readonly List<Blast> _blasts = new();
    readonly List<Rocket> _rockets = new();
    readonly List<Fire> _fires = new();
    readonly Particles _fx = new();
    readonly Random _rng = new();
    Backdrop _bg;
    int _bgIndex = -1;
    double _time, _nextSpawn = 0.5, _nextShot = 1, _shotAt = -9, _bgUntil, _jumpAt = -9, _shake;
    bool _aimUp;

    public static readonly MenuShow Instance = new();

    public void Update(double dt, bool blood)
    {
        _time += dt;
        _shake = Math.Max(0, _shake - dt * 30);
        if (_time > _bgUntil)
        {
            // фон меняется: город, ночь, космос...
            int[] levels = { 4, 7, 2, 9, 5, 6 };
            _bgIndex = (_bgIndex + 1) % levels.Length;
            _bg?.Dispose();
            _bg = new Backdrop(new LevelDef { Number = levels[_bgIndex] });
            _bgUntil = _time + 14;
        }
        const float scroll = 420;
        _fx.Update((float)dt, GroundY, scroll);

        if (_time > _nextSpawn)
        {
            _nextSpawn = _time + 0.5 + _rng.NextDouble() * 0.9;
            int kind = _bg.Space ? (_rng.Next(3) == 0 ? 4 : _rng.Next(2) == 0 ? 2 : 3) : _rng.Next(4) switch { 0 => 1, 1 => 5, _ => 0 };
            bool air = kind is 1 or 3 or 4;
            _mobs.Add(new Mob { Kind = kind, X = Ui.W + 80, Y = air ? 120 + _rng.Next(180) : GroundY, Speed = 260 + _rng.Next(260), Variant = _rng.Next(100) });
        }

        foreach (var m in _mobs) m.X -= m.Speed * (float)dt;
        // машина доехала до цыплёнка: он её перепрыгивает
        if (_mobs.Any(m => m.Kind == 5 && !m.Dying && m.X < ChickX + 190 && m.X > ChickX + 120) && _time - _jumpAt > 0.8) _jumpAt = _time;
        _mobs.RemoveAll(m => m.X < -200);

        if (_time > _nextShot)
        {
            var target = _mobs.Where(m => !m.Dying && m.Kind != 5 && m.X > ChickX + 180 && m.X < Ui.W - 40).OrderBy(m => m.X).FirstOrDefault();
            if (target != null)
            {
                target.Dying = true;
                _aimUp = target.Y < GroundY - 60;
                _shotAt = _time;
                _rockets.Add(new Rocket { X = ChickX + 40, Y = GroundY - 42, Target = target });
                _nextShot = _time + 0.35 + _rng.NextDouble() * 0.4;
            }
        }

        foreach (var r in _rockets.ToList())
        {
            float tx = r.Target.X, ty = r.Target.Y - (r.Target.Y >= GroundY ? 34 : 0);
            float dx = tx - r.X, dy = ty - r.Y, d = MathF.Sqrt(dx * dx + dy * dy);
            float step = 1500 * (float)dt;
            r.TX = dx; r.TY = dy;
            if (d <= step + 20)
            {
                _rockets.Remove(r); _mobs.Remove(r.Target);
                var bloodCol = !blood ? Color.White : _bg.Space ? Color.FromArgb(80, 255, 60) : Color.FromArgb(200, 0, 0);
                _blasts.Add(new Blast { X = tx, Y = ty, Size = 70, Born = _time, Blood = bloodCol });
                _fx.Emit(ParticleKind.Spark, tx, ty, 18, Color.Orange, 1.4f);
                if (blood) _fx.Emit(ParticleKind.Blood, tx, ty, 26, bloodCol, 1.2f);
                _fx.Emit(ParticleKind.Debris, tx, ty, 12, Color.FromArgb(150, 110, 70));
                _fx.Emit(ParticleKind.Smoke, tx, ty, 5, Color.Gray, 0.4f);
                if (r.Target.Y >= GroundY) _fires.Add(new Fire { X = tx, Until = _time + 2.5 });
                _shake = 6;
            }
            else { r.X += dx / d * step; r.Y += dy / d * step; }
        }

        // огонь на месте взрыва уезжает назад вместе с землёй
        foreach (var f in _fires)
        {
            f.X -= scroll * (float)dt;
            if (_rng.Next(2) == 0) _fx.Emit(ParticleKind.Spark, f.X + _rng.Next(-14, 14), GroundY - 6, 1, Color.FromArgb(255, 150, 0), 0.25f);
        }
        _fires.RemoveAll(f => f.Until < _time || f.X < -40);
        _blasts.RemoveAll(b => _time - b.Born > 0.5);
    }

    public void Draw(Graphics g, Player player, float dim = 0.45f)
    {
        if (_bg == null) return;
        var st = g.Save();
        if (_shake > 0.5) g.TranslateTransform(_rng.Next(-(int)_shake, (int)_shake + 1), _rng.Next(-(int)_shake, (int)_shake + 1));
        _bg.Draw(g, _time * 420);
        g.FillRectangle(Ui.Brush(_bg.Ground), -20, GroundY, Ui.W + 40, Ui.H);
        g.FillRectangle(Ui.Brush(_bg.GroundTop), -20, GroundY, Ui.W + 40, 6);

        foreach (var f in _fires)
            for (int i = 0; i < 4; i++)
            {
                float k = (float)((_time * 4 + i * 0.25) % 1);
                g.FillEllipse(Ui.Brush(Color.FromArgb((int)(200 * (1 - k)), 255, (int)(220 * (1 - k)), 0)), f.X - 14 + i * 7, GroundY - 12 - k * 46, 16, 24);
            }

        foreach (var m in _mobs)
            switch (m.Kind)
            {
                case 0: Sprites.Fox(g, m.X, m.Y, _time * 14); break;
                case 1: Sprites.Eagle(g, m.X, m.Y, _time * 4); break;
                case 2: Sprites.Alien(g, m.X, m.Y, _time * 14); break;
                case 3: Sprites.Ufo(g, m.X, m.Y, _time); break;
                case 4: Sprites.Asteroid(g, m.X, m.Y, 26, _time * 3); break;
                case 5: Sprites.Car(g, m.X, m.Y, m.Variant, m.Variant % 4 == 0); break;
            }

        float jump = (float)(_time - _jumpAt);
        float yOff = jump is > 0 and < 0.7f ? MathF.Sin(MathF.PI * jump / 0.7f) * 150 : 0;
        float bz = (float)Math.Clamp(1.2 - (_time - _shotAt) * 2, 0, 1);
        var skin = Catalog.Skin(player?.ChickenSkin ?? "chicken_classic");
        var gun = Catalog.Skin(player?.BazookaSkin ?? "bazooka_classic");
        Sprites.Chicken(g, ChickX, GroundY - yOff, skin, gun, _time * 22, yOff > 0 ? jump / 0.7f * 360 : 0, 1, bz, _aimUp, false, 1.5f, _time);

        foreach (var r in _rockets) Sprites.Rocket(g, r.X, r.Y, MathF.Atan2(r.TY, r.TX) * 180 / MathF.PI);
        foreach (var b in _blasts) Sprites.Explosion(g, b.X, b.Y, (float)((_time - b.Born) / 0.5), b.Size, b.Blood);
        _fx.Draw(g);
        g.Restore(st);
        if (dim > 0) g.FillRectangle(Ui.Brush(Color.FromArgb((int)(255 * dim), 0, 0, 10)), 0, 0, Ui.W, Ui.H);
    }
}
