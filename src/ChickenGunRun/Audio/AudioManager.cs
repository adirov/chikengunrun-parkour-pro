using System.Diagnostics;

namespace ChickenGunRun.Audio;

public enum Sfx { Shot, Explosion, Jump, Death, Perfect, Good, Miss, PowerUp, Kick, Hat, Splat, Boss, Rage, Click }

/// <summary>
/// Музыка, эффекты и сирена. Музыка служит часами ритма: позиция трека в миллисекундах
/// и есть игровое время, поэтому всё идёт строго в такт.
/// </summary>
public sealed class AudioManager : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "ChickenGunRunSfx");
    readonly Dictionary<Sfx, string[]> _aliases = new();
    readonly Dictionary<Sfx, int> _rr = new();
    bool _sirenOn;
    readonly int _sirenVolume, _musicVolume;

    // Часы ритма
    bool _hasMusic, _musicPlaying;
    readonly Stopwatch _fallback = new();
    double _fallbackOffset;
    double _musicLengthMs, _lastPos, _wrapAdd, _rate = 1;

    /// <summary>Во сколько раз время трека идёт быстрее реального.</summary>
    public double Rate => _rate;
    public double MusicLengthSec => _hasMusic ? _musicLengthMs / 1000.0 : 0;

    public AudioManager(int sirenVolume, int musicVolume)
    {
        _sirenVolume = sirenVolume; _musicVolume = musicVolume;
        Directory.CreateDirectory(_dir);
        Make(Sfx.Shot, SoundGen.Shot(), 2);
        Make(Sfx.Explosion, SoundGen.Explosion(), 3);
        Make(Sfx.Jump, SoundGen.Sweep(300, 900, 0.15, 0.4));
        Make(Sfx.Death, SoundGen.Sweep(700, 80, 0.9, 0.6, true));
        Make(Sfx.Perfect, SoundGen.Arp(880, 1320, 1760));
        Make(Sfx.Good, SoundGen.Arp(660, 990));
        Make(Sfx.Miss, SoundGen.Sweep(220, 110, 0.25, 0.5, true));
        Make(Sfx.PowerUp, SoundGen.Arp(523, 659, 784, 1046, 1318));
        Make(Sfx.Kick, SoundGen.Kick(), 2);
        Make(Sfx.Hat, SoundGen.Hat(), 2);
        Make(Sfx.Splat, SoundGen.Splat(), 2);
        Make(Sfx.Boss, SoundGen.Sweep(60, 40, 1.2, 0.9, true));
        Make(Sfx.Rage, SoundGen.Sweep(200, 1600, 0.6, 0.5, true));
        Make(Sfx.Click, SoundGen.Sweep(1200, 1100, 0.04, 0.3));
        var siren = Path.Combine(_dir, "siren.wav");
        SoundGen.Write(siren, SoundGen.Siren());
        Mci.Open(siren, "siren");
    }

    void Make(Sfx s, float[] data, int voices = 1)
    {
        var path = Path.Combine(_dir, s + ".wav");
        SoundGen.Write(path, data);
        var list = new string[voices];
        for (int i = 0; i < voices; i++)
        {
            list[i] = $"sfx_{s}_{i}".ToLowerInvariant();
            Mci.Open(path, list[i]);
        }
        _aliases[s] = list;
    }

    public void Play(Sfx s)
    {
        if (!_aliases.TryGetValue(s, out var a)) return;
        int i = _rr.GetValueOrDefault(s);
        _rr[s] = (i + 1) % a.Length;
        Mci.Send($"play {a[i]} from 0");
    }

    public void Siren(bool on)
    {
        if (on == _sirenOn) return;
        _sirenOn = on;
        if (on)
        {
            Mci.Send($"setaudio siren volume to {_sirenVolume}");
            Mci.Send("play siren from 0 repeat");
        }
        else Mci.Send("stop siren");
    }

    // ---------- Музыка и часы ----------

    /// <summary>Загружает трек. Если файла нет, часы идут по таймеру, а бит играет встроенный метроном.</summary>
    public bool LoadMusic(string file, double speed = 1.0)
    {
        StopMusic();
        _rate = Math.Clamp(speed, 0.5, 2.0);
        _hasMusic = file != null && File.Exists(file) && Mci.Open(file, "music");
        if (_hasMusic)
        {
            Mci.Send("set music time format milliseconds");
            double.TryParse(Mci.Send("status music length"), out _musicLengthMs);
            Mci.Send($"setaudio music volume to {_musicVolume}");
            if (Math.Abs(_rate - 1) > 0.001) Mci.Send($"set music speed {(int)(_rate * 1000)}");
        }
        _fallback.Reset(); _fallbackOffset = 0; _lastPos = 0; _wrapAdd = 0;
        return _hasMusic;
    }

    public bool HasMusic => _hasMusic;

    public void PlayMusic()
    {
        _musicPlaying = true;
        if (_hasMusic) Mci.Send(_lastPos > 0 ? "resume music" : "play music from 0 repeat");
        else _fallback.Start();
    }

    public void PauseMusic()
    {
        _musicPlaying = false;
        if (_hasMusic) Mci.Send("pause music");
        else _fallback.Stop();
    }

    public void StopMusic()
    {
        _musicPlaying = false;
        if (_hasMusic) { Mci.Send("stop music"); Mci.Send("close music"); }
        _hasMusic = false;
        _fallback.Reset();
    }

    public void MusicVolume(int v) { if (_hasMusic) Mci.Send($"setaudio music volume to {v}"); }

    /// <summary>Текущее время трека в секундах (монотонно, даже если трек зациклился).</summary>
    public double MusicTime
    {
        get
        {
            if (!_hasMusic) return _fallback.Elapsed.TotalSeconds * _rate + _fallbackOffset;
            if (!double.TryParse(Mci.Send("status music position"), out var pos)) return (_lastPos + _wrapAdd) / 1000.0;
            if (pos + 1000 < _lastPos && _musicLengthMs > 0) _wrapAdd += _musicLengthMs;
            _lastPos = pos;
            return (pos + _wrapAdd) / 1000.0;
        }
    }

    public bool MusicPlaying => _musicPlaying;

    public void Dispose()
    {
        Mci.Send("close all");
    }
}
