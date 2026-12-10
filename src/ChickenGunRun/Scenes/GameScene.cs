using ChickenGunRun.Audio;
using ChickenGunRun.Core;
using ChickenGunRun.Data;
using ChickenGunRun.Game;

namespace ChickenGunRun.Scenes;

/// <summary>
/// Сам уровень. Всё привязано к времени музыки t: положение каждого препятствия считается
/// формулой от (время события - t), поэтому игра идёт строго в такт и повтор смерти
/// получается бесплатно: достаточно нарисовать мир для прошлого момента времени.
/// </summary>
public sealed partial class GameScene : Scene
{
    const float ChickX = 220, GroundY = 410;
    const double PerfectWindow = 0.14, LateWindow = 0.24;

    enum Phase { Playing, Alert, Resume, Paused, Dying, Replay, Dead, Complete }
    enum ActionType { Jump, LongJump, Flip, Slide, Smash }
    readonly record struct ChickAction(ActionType Type, double T0, double T1);
    sealed class Boom { public double Time; public float X, Y, Size; public Color Blood; public bool Spawned; public bool Gore; }
    readonly record struct RocketShot(double T0, double T1, PointF From, PointF To);
    readonly record struct Popup(string Text, Color Color, double Born, float X, float Y, float Size);

    readonly LevelDef _def;
    readonly bool _training;
    readonly ChartGenerator _gen;
    readonly List<ChartEvent> _events;
    readonly Backdrop _bg;
    readonly Particles _fx = new();
    readonly List<ChickAction> _actions = new();
    readonly List<(double t0, bool up)> _shots = new();
    readonly List<Boom> _booms = new();
    readonly List<RocketShot> _rockets = new();
    readonly List<Popup> _popups = new();
    readonly SkinDef _skin, _gun;

    Phase _phase = Phase.Playing;
    double _t, _clockDelta, _speed, _resumeAt, _phaseSince, _replayT, _lastBeatIdx = -1;
    double _deathTime = double.MaxValue, _slowUntil, _shake, _playTime, _eggUntil;
    EventKind _deathKind;
    string _deathText = "";
    int _cursor;                 // индекс первого неразрешённого события
    int _score, _combo, _maxCombo, _streak, _hits, _perfects, _misses, _total, _coinsEarned;
    bool _shield, _egg, _newRecord;
    bool _autoUsed;              // за уровень хоть раз включали автопрохождение: рекорд не пишем
    double _rageUntil = -1, _pepperUntil = -1;
    int _bossHp, _bossMaxHp;
    double _bossStart = double.MaxValue, _bossDeadAt = double.MaxValue, _bossHurtAt = -9;

    public override bool RequiresHands => !_training && _phase is Phase.Playing or Phase.Alert or Phase.Resume;

    public GameScene(App app, LevelDef def, bool training) : base(app)
    {
        _def = def; _training = training;
        _gen = new ChartGenerator(def);
        // Музыку грузим сразу: по длине песни считаем, сколько препятствий влезает
        app.Audio.LoadMusic(def.MusicPath, def.Speed);
        int count = def.Events;
        if (count <= 0)
        {
            double len = app.Audio.MusicLengthSec - def.OffsetMs / 1000.0 - 8 * def.Beat - 4;
            count = len > 20 ? (int)(len / (def.Beat * def.BeatsPerEvent * 1.12)) : 40;
        }
        _events = def.Endless ? new List<ChartEvent>() : _gen.Build(Math.Clamp(count, 16, 400));
        if (def.Endless) for (int i = 0; i < 30; i++) _events.Add(_gen.Next(false, false));
        _bg = new Backdrop(def);
        _skin = Catalog.Skin(app.Player.ChickenSkin);
        _gun = Catalog.Skin(app.Player.BazookaSkin);
        _speed = (400 + (def.Endless ? 40 : def.Special ? 100 : def.Number * 16));
        var boss = _events.Where(e => e.BossPhase).ToList();
        if (boss.Count > 0)
        {
            _bossStart = boss[0].Time - def.Beat * 6;
            _bossHp = _bossMaxHp = boss.Count(e => e.IsEnemy);
        }
    }

    bool Space => _bg.Space;
    bool Rage => _t < _rageUntil;
    bool Pepper => _t < _pepperUntil;
    Color BloodColor => !App.Config.Blood ? Color.White : Space ? Color.FromArgb(80, 255, 60) : Color.FromArgb(200, 0, 0);

    public override void Enter()
    {
        App.Audio.PlayMusic();
        if (App.Alert != AlertKind.None) AlertChanged(App.Alert);
    }

    public override void Leave()
    {
        // только пауза: при перезапуске новая сцена уже загрузила свою музыку
        App.Audio.PauseMusic();
        SaveProgress();
        _bg.Dispose();
    }

    void SetPhase(Phase p) { _phase = p; _phaseSince = App.Now; }

    public override void AlertChanged(AlertKind alert)
    {
        if (alert != AlertKind.None && _phase is Phase.Playing or Phase.Resume)
        {
            App.Audio.PauseMusic();
            SetPhase(Phase.Alert);
        }
        else if (alert == AlertKind.None && _phase == Phase.Alert)
        {
            _resumeAt = App.Now + 3;
            SetPhase(Phase.Resume);
        }
    }

    // ------------------------------------------------------------------ обновление

    public override void Update(double dt)
    {
        bool slow = App.Now < _slowUntil;
        _fx.Update((float)(dt * (slow || _phase == Phase.Replay ? 0.3 : 1)), GroundY, _phase == Phase.Playing ? (float)_speed : 0);
        _shake = Math.Max(0, _shake - dt * 30);
        _popups.RemoveAll(p => App.Now - p.Born > 1.1);

        switch (_phase)
        {
            case Phase.Playing: UpdatePlaying(dt); break;
            case Phase.Resume:
                if (App.Now >= _resumeAt) { App.Audio.PlayMusic(); SetPhase(Phase.Playing); }
                break;
            case Phase.Dying:
                if (App.Now - _phaseSince > 0.9) { _replayT = _deathTime - 2.2; SetPhase(Phase.Replay); }
                break;
            case Phase.Replay:
                double before = _replayT;
                _replayT += dt * 0.4;
                if (before < _deathTime && _replayT >= _deathTime) { DeathGore(); App.Audio.Play(Sfx.Splat); }
                if (_replayT > _deathTime + 0.7)
                {
                    if (_def.Endless) Finish(false);
                    else SetPhase(Phase.Dead);
                }
                break;
            case Phase.Dead:
                // заново можно и жестом 👊, чтобы не тянуться к клавиатуре
                if (App.Now - _phaseSince > 0.6 && App.Input.ShownAfter(Core.Gesture.Fist, _phaseSince + 0.5, out _)) Restart();
                break;
        }
    }

    void UpdatePlaying(double dt)
    {
        _playTime += dt;
        if (App.Autoplay) _autoUsed = true;
        _t = App.Audio.MusicTime - _def.OffsetMs / 1000.0;
        _clockDelta = _t - App.Now;

        // Без своей песни играет встроенный бит: бочка на удар, хэт между ударами
        if (!App.Audio.HasMusic)
        {
            double idx = Math.Floor(_t / (_def.Beat / 2));
            if (idx != _lastBeatIdx) { _lastBeatIdx = idx; App.Audio.Play(idx % 2 == 0 ? Sfx.Kick : Sfx.Hat); }
        }

        if (_def.Endless)
        {
            while (_events.Count - _cursor < 20) _events.Add(_gen.Next(false, false));
            _speed = 440 + Math.Min(320, _cursor * 2.5);
        }

        // Взрывы, время которых подошло
        foreach (var b in _booms)
            if (!b.Spawned && _t >= b.Time)
            {
                b.Spawned = true;
                App.Audio.Play(Sfx.Explosion);
                _fx.Emit(ParticleKind.Spark, b.X, b.Y, 16, Color.Orange, 1.4f);
                _fx.Emit(ParticleKind.Smoke, b.X, b.Y, 6, Color.Gray, 0.4f);
                if (b.Gore)
                {
                    _fx.Emit(ParticleKind.Blood, b.X, b.Y, App.Config.Blood ? 34 : 0, b.Blood, 1.3f);
                    _fx.Emit(ParticleKind.Debris, b.X, b.Y, 8, Space ? Color.Silver : Color.FromArgb(240, 120, 30));
                    if (App.Config.Blood) App.Audio.Play(Sfx.Splat);
                }
                else _fx.Emit(ParticleKind.Debris, b.X, b.Y, 18, Color.FromArgb(150, 110, 70));
                _shake = Math.Max(_shake, b.Size / 8);
            }

        // старые эффекты больше не нужны даже для повтора смерти
        _booms.RemoveAll(b => b.Time < _t - 6);
        _rockets.RemoveAll(r => r.T1 < _t - 6);
        _shots.RemoveAll(s => s.t0 < _t - 6);
        _actions.RemoveAll(a => a.T1 < _t - 6);

        if (_rageUntil > 0 && _t >= _rageUntil) { _rageUntil = -1; _streak = 0; }

        // Пасхалка
        if (!_egg && App.Input.IsShown(Core.Gesture.Middle))
        {
            _egg = true; _eggUntil = App.Now + 2; _score += 666;
            Pop("НА ТЕБЕ! +666", Color.HotPink, 26);
            App.Unlock("easter_egg");
        }

        Judge();

        // Конец уровня
        if (!_def.Endless && _cursor >= _events.Count && _t > _events[^1].Time + 2.5) Finish(true);
    }

    /// <summary>Проверяет ближайшее препятствие: показан ли нужный жест и насколько в такт.</summary>
    void Judge()
    {
        while (_cursor < _events.Count && _events[_cursor].Resolved) _cursor++;
        if (_cursor >= _events.Count) return;
        var e = _events[_cursor];
        double prev = _cursor > 0 ? _events[_cursor - 1].Time : e.Time - 2;
        double windowStart = e.Time - Math.Min(1.0, (e.Time - prev) * 0.75);
        if (_t < windowStart) return;

        // Автопрохождение: нужный жест "показывается" сам ровно в такт
        if (App.Autoplay)
        {
            if (_t >= e.Time) Hit(e, Rating.Perfect);
            return;
        }

        // Время трека идёт в rate раз быстрее реального (если песня ускорена)
        double rate = App.Audio.Rate;
        double since = App.Now - (_t - windowStart) / rate; // в реальном времени
        bool ok = App.Input.ShownAfter(e.G1, since, out double at1);
        double at2 = at1;
        if (ok && e.TwoHands) ok = App.Input.ShownAfter(e.G2, since, out at2);

        if (ok)
        {
            double latency = App.Input.KeyboardMode ? 0 : App.Config.InputLatencyMs / 1000.0;
            double shown = _t + (Math.Max(at1, at2) - App.Now - latency) * rate;
            var rating = Math.Abs(shown - e.Time) <= PerfectWindow * rate ? Rating.Perfect : Rating.Good;
            Hit(e, rating);
        }
        else if (_t > e.Time + LateWindow * rate) Miss(e);
    }

    void CountStat(ChartEvent e, bool hit, bool perfect)
    {
        if (_training || _autoUsed) return;
        foreach (var gst in new[] { e.G1, e.G2 })
        {
            if (gst == Core.Gesture.None) continue;
            var s = App.Player.Stat(gst);
            s.Attempts++;
            if (hit) s.Hits++;
            if (perfect) s.Perfects++;
        }
    }

    void Hit(ChartEvent e, Rating rating, bool auto = false)
    {
        e.Rating = rating; e.ResolvedAt = _t; e.Auto = auto;
        _total++; _hits++; _combo++; _streak++;
        if (rating == Rating.Perfect) _perfects++;
        _maxCombo = Math.Max(_maxCombo, _combo);
        if (!auto) CountStat(e, true, rating == Rating.Perfect);

        double mult = (1 + Math.Min(4, _combo / 10)) * (Rage ? 2 : 1) * (Pepper ? 1.5 : 1) * (e.TwoHands ? 2 : 1);
        int gain = (int)((rating == Rating.Perfect ? 300 : 100) * mult);
        _score += gain;
        Pop(rating == Rating.Perfect ? "PERFECT" : "GOOD", rating == Rating.Perfect ? Color.Gold : Color.DeepSkyBlue, 30);
        Pop("+" + gain, Color.White, 16, 34);
        if (!auto) App.Audio.Play(rating == Rating.Perfect ? Sfx.Perfect : Sfx.Good);

        if (_streak >= 20 && !Rage)
        {
            _rageUntil = _t + 12;
            App.Audio.Play(Sfx.Rage);
            Pop("ЯРОСТЬ! x2", Color.OrangeRed, 44, -60);
            App.Unlock("rage");
        }
        if (_combo >= 50) App.Unlock("combo_50");

        double land = Math.Max(e.Time + 0.36, _t + 0.45);
        switch (e.Kind)
        {
            case EventKind.Jump: Act(ActionType.Jump, land); break;
            case EventKind.LongJump: Act(ActionType.LongJump, Math.Max(e.Time + 0.45, _t + 0.6)); break;
            case EventKind.Flip: Act(ActionType.Flip, Math.Max(e.Time + 0.42, _t + 0.55)); break;
            case EventKind.Slide: Act(ActionType.Slide, Math.Max(e.Time + 0.3, _t + 0.4)); break;
            case EventKind.Smash:
                Act(ActionType.Smash, Math.Max(e.Time + 0.15, _t + 0.3));
                _booms.Add(new Boom { Time = Math.Max(_t, e.Time - 0.06), X = ChickX + 70, Y = GroundY - 40, Size = 50, Blood = BloodColor });
                if (Space && !_training && !_autoUsed) App.Player.AsteroidsSmashed++;
                break;
            case EventKind.ShootFront: Shoot(e, 0, false); break;
            case EventKind.ShootUp: Shoot(e, 0, true); break;
            case EventKind.JumpShoot: Act(ActionType.Jump, land); Shoot(e, 0, false); break;
            case EventKind.SlideShoot: Act(ActionType.Slide, Math.Max(e.Time + 0.3, _t + 0.4)); Shoot(e, 0, true); break;
            case EventKind.Mega:
                for (int i = 0; i < 3; i++) Shoot(e, i, i == 1);
                _shake = 14;
                break;
            case EventKind.Pickup: TakePower(e.Power); break;
        }

        if (e.BossPhase && e.IsEnemy)
        {
            _bossHp--; _bossHurtAt = _t + 0.12;
            var bp = BossPos(_t);
            _rockets.Add(new RocketShot(_t + 0.05, _t + 0.3, new PointF(ChickX + 30, GroundY - 40), bp));
            _booms.Add(new Boom { Time = _t + 0.3, X = bp.X, Y = bp.Y, Size = 70, Blood = BloodColor });
            if (e.BossFinal)
            {
                _bossDeadAt = _t + 0.5;
                for (int i = 0; i < 8; i++)
                    _booms.Add(new Boom { Time = _t + 0.4 + i * 0.15, X = bp.X + App.Rng.Next(-120, 120), Y = bp.Y + App.Rng.Next(-80, 80), Size = 110, Blood = BloodColor, Gore = true });
                App.Audio.Play(Sfx.Boss);
                if (!_training && !_autoUsed) { App.Player.BossesKilled++; App.Unlock(_def.Number == 5 ? "boss_farmer" : "boss_ufo"); }
            }
        }
    }

    void Act(ActionType type, double until)
    {
        _actions.Add(new ChickAction(type, _t, until));
        if (type != ActionType.Slide) App.Audio.Play(Sfx.Jump);
    }

    /// <summary>Цыплёнок достаёт базуку, ракета летит к врагу, враг взрывается. Слоу-мо.</summary>
    void Shoot(ChartEvent e, int idx, bool up)
    {
        _shots.Add((_t, up));
        var target = EnemyPos(e, _t + 0.12, idx, up);
        target.Y -= up ? 0 : 30;
        _rockets.Add(new RocketShot(_t, _t + 0.12, new PointF(ChickX + 40, GroundY - 40), target));
        _booms.Add(new Boom { Time = _t + 0.12, X = target.X, Y = target.Y, Size = e.Kind == EventKind.Mega ? 90 : 64, Blood = BloodColor, Gore = true });
        App.Audio.Play(Sfx.Shot);
        _slowUntil = App.Now + 0.45;
        if (_training || _autoUsed) return;
        var p = App.Player;
        if (Space) { p.AliensKilled++; if (p.AliensKilled >= 50) App.Unlock("aliens_50"); }
        else if (up) { p.EaglesKilled++; if (p.EaglesKilled >= 100) App.Unlock("eagles_100"); }
        else { p.FoxesKilled++; if (p.FoxesKilled >= 100) App.Unlock("foxes_100"); }
        App.Unlock("first_blood");
    }

    void TakePower(PowerUp power)
    {
        App.Audio.Play(Sfx.PowerUp);
        _fx.Emit(ParticleKind.Spark, ChickX + 20, GroundY - 70, 24, Color.Gold);
        switch (power)
        {
            case PowerUp.Egg: _shield = true; Pop("ЗОЛОТОЕ ЯЙЦО: ЩИТ", Color.Gold, 24, -50); break;
            case PowerUp.Pepper: _pepperUntil = _t + 10; Pop("ПЕРЕЦ: ОЧКИ x1.5", Color.OrangeRed, 24, -50); break;
            case PowerUp.MegaBazooka:
                Pop("МЕГА-БАЗУКА!", Color.Red, 30, -50);
                // взрывает всех врагов, которые уже на подходе
                foreach (var ev in _events.Skip(_cursor).Where(ev => !ev.Resolved && ev.IsEnemy && !ev.BossFinal && ev.Time < _t + 5).ToList())
                    Hit(ev, Rating.Perfect, auto: true);
                _shake = 16;
                break;
        }
    }

    void Miss(ChartEvent e)
    {
        CountStat(e, false, false);
        _total++; _misses++;
        if (e.Kind == EventKind.Pickup || _training || _shield)
        {
            // бонус просто пролетает мимо; в тренировке и со щитом цыплёнок выживает
            e.Rating = Rating.Miss; e.ResolvedAt = _t;
            _combo = 0; _streak = 0; _rageUntil = -1;
            App.Audio.Play(Sfx.Miss);
            if (e.Kind != EventKind.Pickup && _shield && !_training)
            {
                _shield = false;
                Pop("ЩИТ СЛОМАН", Color.Gold, 26);
                _fx.Emit(ParticleKind.Debris, ChickX, GroundY - 40, 20, Color.Gold);
            }
            else Pop("MISS", Color.Red, 30);
            return;
        }
        Die(e);
    }

    void Die(ChartEvent e)
    {
        e.Rating = Rating.Miss; e.ResolvedAt = _t;
        _deathTime = _t; _deathKind = e.Kind;
        string[] texts = { "ПОТРАЧЕНО", "ТЫ ЛОХ", "КУРИЦА-ГРИЛЬ", "В СУП!" };
        _deathText = texts[App.Rng.Next(texts.Length)];
        App.Audio.PauseMusic();
        App.Audio.Play(Sfx.Death);
        App.Audio.Play(Sfx.Splat);
        DeathGore();
        _shake = 18;
        App.Player.Deaths++;
        if (App.Player.Deaths >= 50) App.Unlock("deaths_50");
        SetPhase(Phase.Dying);
    }

    void DeathGore()
    {
        if (FellInGap) return;
        if (App.Config.Blood) _fx.Emit(ParticleKind.Blood, ChickX, GroundY - 30, 50, Color.FromArgb(200, 0, 0), 1.4f);
        _fx.Emit(ParticleKind.Feather, ChickX, GroundY - 30, 26, _skin.Main);
    }

    bool FellInGap => _deathKind == EventKind.LongJump || Space && _deathKind is EventKind.Jump or EventKind.JumpShoot;

    void Pop(string text, Color c, float size, float dy = 0) =>
        _popups.Add(new Popup(text, c, App.Now, ChickX + 20, GroundY - 150 + dy, size));

    // ------------------------------------------------------------------ итоги

    void Finish(bool completed)
    {
        if (_phase == Phase.Complete) return;
        App.Audio.PauseMusic();
        SetPhase(Phase.Complete);
        if (_training) return;
        var p = App.Player;
        if (_autoUsed)
        {
            // автопрохождение открывает следующий уровень, но без монет, рекордов и достижений
            if (completed && !_def.Special && _def.Number >= p.MaxLevel) p.MaxLevel = _def.Number + 1;
            SaveProgress();
            return;
        }
        _coinsEarned = _score / 150;
        p.Coins += _coinsEarned;
        p.TotalScore += _score;
        var best = App.Store.Leaderboard(_def.Number, 1).FirstOrDefault();
        _newRecord = best == null || _score > best.Score;
        if (completed)
        {
            if (!_def.Special && _def.Number >= p.MaxLevel) p.MaxLevel = _def.Number + 1;
            if (_misses == 0) App.Unlock("no_miss");
            if (_misses == 0 && _perfects == _hits) App.Unlock("all_perfect");
            if (p.MaxLevel >= 6) App.Unlock("space");
        }
        if (_def.Endless && _hits >= 100) App.Unlock("endless_100");
        if (p.Coins >= 1000) App.Unlock("rich");
        App.Store.AddRecord(p, new RecordRow { Level = _def.Number, Score = _score, MaxCombo = _maxCombo, Accuracy = Accuracy });
        SaveProgress();
    }

    double Accuracy => _total == 0 ? 0 : _hits * 100.0 / _total;

    void SaveProgress()
    {
        if (_training) return;
        var p = App.Player;
        p.PlayTimeSec += (int)_playTime; _playTime = 0;
        p.BestCombo = Math.Max(p.BestCombo, _maxCombo);
        App.Store.Save(p);
    }

    void Restart() => App.SetScene(new GameScene(App, _def, _training));

    public override void KeyDown(Keys key)
    {
        switch (_phase)
        {
            case Phase.Playing when key == Keys.Escape:
                App.Audio.PauseMusic(); SetPhase(Phase.Paused); break;
            case Phase.Paused:
                if (key == Keys.Enter) { _resumeAt = App.Now + 3; SetPhase(Phase.Resume); }
                else if (key == Keys.R) Restart();
                else if (key == Keys.Escape) App.SetScene(new MenuScene(App));
                break;
            case Phase.Dead:
                if (key is Keys.Enter or Keys.R or Keys.Space) Restart();
                else if (key == Keys.Escape) App.SetScene(new MenuScene(App));
                break;
            case Phase.Replay when key is Keys.Enter or Keys.Space:
                if (_def.Endless) Finish(false); else SetPhase(Phase.Dead);
                break;
            case Phase.Complete:
                if (key == Keys.Enter)
                {
                    bool next = !_training && !_def.Endless && !_def.Special && _def.Number < 10 && _deathTime == double.MaxValue;
                    if (next) App.SetScene(new GameScene(App, App.Levels.Get(_def.Number + 1), false));
                    else if (_def.Endless) Restart();
                    else App.SetScene(new MenuScene(App));
                }
                else if (key == Keys.R) Restart();
                else if (key == Keys.Escape) App.SetScene(new MenuScene(App));
                break;
        }
    }
}
