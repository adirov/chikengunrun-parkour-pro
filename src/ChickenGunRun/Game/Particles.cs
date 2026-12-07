using ChickenGunRun.Core;

namespace ChickenGunRun.Game;

public enum ParticleKind { Blood, Feather, Spark, Debris, Smoke }

/// <summary>Простая система частиц на массиве фиксированного размера (без мусора для сборщика).</summary>
public sealed class Particles
{
    struct P { public float X, Y, VX, VY, Life, MaxLife, Size; public ParticleKind Kind; public Color Color; }

    readonly P[] _p = new P[420];
    int _next;
    readonly Random _rng = new();

    public void Clear() { for (int i = 0; i < _p.Length; i++) _p[i].Life = 0; }

    public void Emit(ParticleKind kind, float x, float y, int count, Color color, float power = 1f)
    {
        for (int i = 0; i < count; i++)
        {
            double a = _rng.NextDouble() * Math.PI * 2;
            float sp = (float)(_rng.NextDouble() * 320 + 60) * power;
            ref var p = ref _p[_next];
            _next = (_next + 1) % _p.Length;
            p.Kind = kind; p.X = x; p.Y = y;
            p.VX = (float)Math.Cos(a) * sp;
            p.VY = (float)Math.Sin(a) * sp - 120 * power;
            p.MaxLife = p.Life = kind switch { ParticleKind.Spark => 0.5f, ParticleKind.Smoke => 0.9f, ParticleKind.Feather => 2.2f, _ => 1.6f } * (0.6f + (float)_rng.NextDouble() * 0.6f);
            p.Size = kind switch { ParticleKind.Blood => 3 + _rng.Next(6), ParticleKind.Feather => 5 + _rng.Next(4), ParticleKind.Smoke => 10 + _rng.Next(14), ParticleKind.Debris => 4 + _rng.Next(7), _ => 2 + _rng.Next(3) };
            int v = _rng.Next(-25, 25);
            p.Color = Color.FromArgb(Math.Clamp(color.R + v, 0, 255), Math.Clamp(color.G + v / 2, 0, 255), Math.Clamp(color.B + v / 2, 0, 255));
        }
    }

    public void Update(float dt, float groundY, float scroll)
    {
        for (int i = 0; i < _p.Length; i++)
        {
            ref var p = ref _p[i];
            if (p.Life <= 0) continue;
            p.Life -= dt;
            float g = p.Kind switch { ParticleKind.Feather => 90, ParticleKind.Smoke => -40, ParticleKind.Spark => 200, _ => 900 };
            p.VY += g * dt;
            if (p.Kind == ParticleKind.Feather) { p.VX *= 1 - 2.5f * dt; p.VY = Math.Min(p.VY, 70); p.X += (float)Math.Sin(p.Life * 9) * 40 * dt; }
            p.X += p.VX * dt; p.Y += p.VY * dt;
            if (p.Kind is ParticleKind.Blood or ParticleKind.Debris && p.Y > groundY + 6 && p.VY > 0)
            {
                // кровь и обломки остаются лежать на земле и уезжают вместе с ней
                p.Y = groundY + 6; p.VY = 0; p.VX = -scroll;
            }
        }
    }

    public void Draw(Graphics g)
    {
        for (int i = 0; i < _p.Length; i++)
        {
            ref var p = ref _p[i];
            if (p.Life <= 0) continue;
            float k = p.Life / p.MaxLife;
            int alpha = (int)(255 * Math.Min(1, k * 2));
            var b = Ui.Brush(Color.FromArgb(p.Kind == ParticleKind.Smoke ? alpha / 3 : alpha, p.Color));
            float s = p.Kind == ParticleKind.Smoke ? p.Size * (2 - k) : p.Size;
            if (p.Kind == ParticleKind.Debris) g.FillRectangle(b, p.X - s / 2, p.Y - s / 2, s, s);
            else if (p.Kind == ParticleKind.Feather) g.FillEllipse(b, p.X - s, p.Y - s / 3, s * 2, s * 0.7f);
            else g.FillEllipse(b, p.X - s / 2, p.Y - s / 2, s, s);
        }
    }
}
