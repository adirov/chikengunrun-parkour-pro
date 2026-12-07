using System.Text.Json;
using ChickenGunRun.Core;

namespace ChickenGunRun.Game;

public sealed class LevelDef
{
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string Music { get; set; }
    public double Bpm { get; set; } = 120;
    public int OffsetMs { get; set; }
    public int Events { get; set; } = 40;
    public double BeatsPerEvent { get; set; } = 2;
    /// <summary>Название песни, показывается в выборе уровня.</summary>
    public string Track { get; set; } = "";
    /// <summary>Скорость воспроизведения: 1.15 = песня и уровень на 15% быстрее.</summary>
    public double Speed { get; set; } = 1.0;
    /// <summary>Сложность 1..10 для SPECIAL уровней (у обычных равна номеру).</summary>
    public int Difficulty { get; set; }
    /// <summary>Для SPECIAL уровней: true = космос.</summary>
    public bool SpaceTheme { get; set; }

    public bool Endless => Number == 0;
    public bool Special => Number > 100;
    public bool Space => Special ? SpaceTheme : Number >= 6;
    public bool Boss => Number == 5 || Number == 10;
    public double Beat => 60.0 / Bpm;
    public string MusicPath => string.IsNullOrEmpty(Music) ? null : Path.Combine(GameConfig.BaseDir, Music.Replace('/', Path.DirectorySeparatorChar));
}

public sealed class LevelSet
{
    public List<LevelDef> Levels { get; set; } = new();
    public LevelDef Endless { get; set; } = new() { Number = 0, Title = "Бесконечность", Bpm = 130 };
    /// <summary>Бонусные уровни, номера 101, 102...</summary>
    public List<LevelDef> Specials { get; set; } = new();

    static string FilePath => Path.Combine(GameConfig.BaseDir, "levels.json");

    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json.Options)); } catch { }
    }

    /// <summary>Порядок плиток в выборе уровня: 1, 2, 3, SPECIAL, SPECIAL, 4 ... 10.</summary>
    public List<LevelDef> Ordered()
    {
        var list = Levels.OrderBy(l => l.Number).ToList();
        int at = Math.Min(3, list.Count);
        list.InsertRange(at, Specials);
        return list;
    }

    public static LevelSet Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<LevelSet>(File.ReadAllText(FilePath), Json.Options);
                if (s != null && s.Levels.Count > 0) return s;
            }
        }
        catch { }
        var d = new LevelSet();
        for (int i = 1; i <= 10; i++)
            d.Levels.Add(new LevelDef { Number = i, Title = "Уровень " + i, Bpm = 96 + i * 5, Events = 30 + i * 3, BeatsPerEvent = i < 3 ? 4 : i < 5 ? 3 : 2 });
        return d;
    }

    public LevelDef Get(int number) => number == 0 ? Endless : number > 100 ? Specials.First(l => l.Number == number) : Levels.First(l => l.Number == number);
}

/// <summary>Что за препятствие. В городе и в космосе выглядит по-разному, жест один и тот же.</summary>
public enum EventKind
{
    Jump,        // ✌  машина / прыжок на соседнюю планету
    LongJump,    // 🤘 бездна / далёкая планета
    Flip,        // 🤙 грузовик / метеоритный дождь
    Slide,       // 👎 шлагбаум / низкий астероид
    Smash,       // 👊 ящики / каменный астероид
    ShootFront,  // ☝  лиса / пришелец
    ShootUp,     // 🫰 орёл / летающая тарелка
    Pickup,      // 👌 бонус
    Mega,        // 🫶 стая врагов, мега-базука
    JumpShoot,   // ✌+☝ двумя руками: машина и лиса сразу
    SlideShoot   // 👎+🫰 двумя руками: шлагбаум и орёл сразу
}

public enum Rating { None, Perfect, Good, Miss }
public enum PowerUp { Egg, Pepper, MegaBazooka }

public sealed class ChartEvent
{
    public double Time;
    public EventKind Kind;
    public Gesture G1, G2;
    public PowerUp Power;
    public bool BossPhase, BossFinal;
    public int Variant;                // для разнообразия картинки
    public Rating Rating;
    public double ResolvedAt = double.MaxValue; // когда игрок показал жест (или умер)
    public bool Auto;                  // уничтожено мега-базукой

    public bool Resolved => Rating != Rating.None;
    public bool IsEnemy => Kind is EventKind.ShootFront or EventKind.ShootUp or EventKind.Mega;
    public bool TwoHands => G2 != Gesture.None;

    public static (Gesture, Gesture) GesturesFor(EventKind k) => k switch
    {
        EventKind.Jump => (Gesture.Victory, Gesture.None),
        EventKind.LongJump => (Gesture.Rock, Gesture.None),
        EventKind.Flip => (Gesture.Shaka, Gesture.None),
        EventKind.Slide => (Gesture.ThumbDown, Gesture.None),
        EventKind.Smash => (Gesture.Fist, Gesture.None),
        EventKind.ShootFront => (Gesture.Point, Gesture.None),
        EventKind.ShootUp => (Gesture.Snap, Gesture.None),
        EventKind.Pickup => (Gesture.Ok, Gesture.None),
        EventKind.Mega => (Gesture.Heart, Gesture.None),
        EventKind.JumpShoot => (Gesture.Victory, Gesture.Point),
        EventKind.SlideShoot => (Gesture.ThumbDown, Gesture.Snap),
        _ => (Gesture.None, Gesture.None)
    };
}

/// <summary>Строит расписание препятствий по ударам бита. Один и тот же уровень всегда одинаковый.</summary>
public sealed class ChartGenerator
{
    readonly LevelDef _def;
    readonly Random _rng;
    double _nextBeat = 8; // 8 ударов на разгон
    int _count;
    EventKind _prev = EventKind.Pickup;

    public ChartGenerator(LevelDef def)
    {
        _def = def;
        _rng = new Random(def.Endless ? Environment.TickCount : 1000 + def.Number * 77);
    }

    /// <param name="events">сколько препятствий всего</param>
    public List<ChartEvent> Build(int events)
    {
        var list = new List<ChartEvent>();
        int bossEvents = _def.Boss ? 12 : 0;
        for (int i = 0; i < events - bossEvents; i++) list.Add(Next(false, false));
        if (_def.Boss)
        {
            _nextBeat += 8; // пауза перед боссом
            for (int i = 0; i < bossEvents; i++) list.Add(Next(true, i == bossEvents - 1));
        }
        return list;
    }

    /// <summary>Сложность 1..10. В бесконечном режиме растёт со временем.</summary>
    int Difficulty => _def.Endless ? Math.Min(10, 2 + _count / 12) : _def.Difficulty > 0 ? _def.Difficulty : Math.Clamp(_def.Number, 1, 10);

    public ChartEvent Next(bool boss, bool bossFinal)
    {
        int diff = Difficulty;
        var e = new ChartEvent { Time = _nextBeat * _def.Beat, BossPhase = boss, BossFinal = bossFinal, Variant = _rng.Next(1000) };
        e.Kind = bossFinal ? EventKind.Mega : Pick(diff, boss);
        if (e.Kind == EventKind.Pickup) e.Power = (PowerUp)_rng.Next(3);
        (e.G1, e.G2) = ChartEvent.GesturesFor(e.Kind);
        _prev = e.Kind;
        _count++;

        double step = _def.BeatsPerEvent;
        if (_def.Endless) step = Math.Max(1, 4 - _count / 20);
        // Иногда даём передышку или, на сложных уровнях, быстрый двойной удар
        if (!boss && _rng.Next(8) == 0) step += 2;
        else if (diff >= 7 && step >= 2 && _rng.Next(5) == 0) step -= 1;
        if (e.TwoHands || e.Kind == EventKind.Mega) step = Math.Max(step, 3);
        _nextBeat += step;
        return e;
    }

    EventKind Pick(int diff, bool boss)
    {
        var pool = new List<EventKind>();
        if (boss)
        {
            pool.AddRange(new[] { EventKind.ShootFront, EventKind.ShootFront, EventKind.ShootUp, EventKind.Jump, EventKind.Slide });
        }
        else
        {
            // Жесты вводятся постепенно, чтобы игрок успевал их выучить
            pool.AddRange(new[] { EventKind.Jump, EventKind.Jump, EventKind.ShootFront, EventKind.ShootFront });
            if (diff >= 1) pool.Add(EventKind.LongJump);
            if (diff >= 2) { pool.Add(EventKind.Slide); pool.Add(EventKind.ShootUp); pool.Add(EventKind.Pickup); }
            if (diff >= 3) { pool.Add(EventKind.Smash); pool.Add(EventKind.Flip); }
            if (diff >= 4) { pool.Add(EventKind.JumpShoot); pool.Add(EventKind.Mega); }
            if (diff >= 6) { pool.Add(EventKind.SlideShoot); pool.Add(EventKind.ShootFront); pool.Add(EventKind.ShootUp); }
            if (diff >= 8) { pool.Add(EventKind.JumpShoot); pool.Add(EventKind.Mega); }
        }
        EventKind k;
        int guard = 0;
        do { k = pool[_rng.Next(pool.Count)]; }
        while ((k == _prev && _rng.Next(3) != 0 || k == EventKind.Pickup && _prev == EventKind.Pickup) && ++guard < 10);
        return k;
    }
}
