namespace ChickenGunRun.Audio;

/// <summary>Генерирует звуковые эффекты кодом (никаких файлов не нужно).</summary>
static class SoundGen
{
    const int Rate = 22050;

    public static void Write(string path, float[] s)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = s.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (var v in s) w.Write((short)(Math.Clamp(v, -1f, 1f) * 32000));
    }

    static float[] Buf(double sec) => new float[(int)(sec * Rate)];
    static readonly Random Rng = new(7);

    /// <summary>Громкая полицейская сирена (вверх-вниз), зацикливается.</summary>
    public static float[] Siren()
    {
        var s = Buf(1.4); double ph = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = i / (double)Rate;
            double k = t < 0.7 ? t / 0.7 : (1.4 - t) / 0.7;
            double f = 650 + 900 * k;
            ph += 2 * Math.PI * f / Rate;
            s[i] = (float)Math.Clamp(Math.Sin(ph) * 2.2, -1, 1) * 0.95f; // почти меандр = очень громко
        }
        return s;
    }

    public static float[] Shot()
    {
        var s = Buf(0.35);
        for (int i = 0; i < s.Length; i++)
        {
            double t = i / (double)Rate;
            double env = Math.Exp(-t * 14);
            s[i] = (float)(((Rng.NextDouble() * 2 - 1) * 0.6 + Math.Sin(2 * Math.PI * (90 - t * 120) * t) * 0.8) * env);
        }
        return s;
    }

    public static float[] Explosion()
    {
        var s = Buf(1.0); double lp = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = i / (double)Rate;
            double n = Rng.NextDouble() * 2 - 1;
            lp += (n - lp) * (0.25 - t * 0.2);
            s[i] = (float)((lp * 2.2 + Math.Sin(2 * Math.PI * 45 * t) * 0.6) * Math.Exp(-t * 3.5));
        }
        return s;
    }

    public static float[] Sweep(double from, double to, double sec, double vol = 0.5, bool square = false)
    {
        var s = Buf(sec); double ph = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = i / (double)s.Length;
            ph += 2 * Math.PI * (from + (to - from) * t) / Rate;
            double v = square ? Math.Sign(Math.Sin(ph)) * 0.6 : Math.Sin(ph);
            s[i] = (float)(v * vol * (1 - t));
        }
        return s;
    }

    public static float[] Arp(params double[] freqs)
    {
        double step = 0.08;
        var s = Buf(step * freqs.Length + 0.15);
        for (int n = 0; n < freqs.Length; n++)
            for (int i = 0; i < (int)(0.2 * Rate) && (int)(n * step * Rate) + i < s.Length; i++)
            {
                double t = i / (double)Rate;
                s[(int)(n * step * Rate) + i] += (float)(Math.Sin(2 * Math.PI * freqs[n] * t) * 0.35 * Math.Exp(-t * 10));
            }
        return s;
    }

    public static float[] Kick()
    {
        var s = Buf(0.25);
        for (int i = 0; i < s.Length; i++)
        {
            double t = i / (double)Rate;
            s[i] = (float)(Math.Sin(2 * Math.PI * (55 + 120 * Math.Exp(-t * 30)) * t) * Math.Exp(-t * 12) * 0.9);
        }
        return s;
    }

    public static float[] Hat()
    {
        var s = Buf(0.06);
        for (int i = 0; i < s.Length; i++)
            s[i] = (float)((Rng.NextDouble() * 2 - 1) * 0.3 * (1 - i / (double)s.Length));
        return s;
    }

    public static float[] Splat()
    {
        var s = Buf(0.3); double lp = 0;
        for (int i = 0; i < s.Length; i++)
        {
            double t = i / (double)Rate;
            lp += ((Rng.NextDouble() * 2 - 1) - lp) * 0.15;
            s[i] = (float)(lp * 3 * Math.Exp(-t * 9));
        }
        return s;
    }
}
