using ChickenGunRun.Audio;
using ChickenGunRun.Core;
using ChickenGunRun.Data;
using ChickenGunRun.Game;
using ChickenGunRun.Vision;

namespace ChickenGunRun.Scenes;

/// <summary>
/// Калибровка: игрок показывает каждый жест, а игра запоминает, как именно он складывает пальцы.
/// В режиме нейросети это необязательное уточнение. В лёгком режиме сначала берётся проба
/// цвета кожи, и калибровка сильно влияет на точность.
/// </summary>
public sealed class CalibrationScene : MenuBase
{
    readonly List<Gesture> _steps = new() { Gesture.None };
    readonly List<float[]> _samples = new();
    int _step = -1;               // -1 = проба кожи
    bool _recording, _done;
    double _recordUntil;
    VisionSnapshot _lastSnap;
    protected override string Title => "КАЛИБРОВКА ЖЕСТОВ";
    protected override float Dim => 0.7f;

    bool Neuro => App.Camera?.Neuro == true;

    public CalibrationScene(App app) : base(app)
    {
        // В режиме нейросети сердце 🫶 определяется по двум рукам без образцов, а проба кожи не нужна
        _steps.AddRange(Gestures.All.Select(g => g.Gesture).Where(g => !(Neuro && g == Gesture.Heart)));
        if (Neuro) _step = 0;
    }

    public override void Enter() { if (App.Camera != null && !Neuro) App.Camera.SampleSkinPreview = true; }
    public override void Leave() { if (App.Camera != null) App.Camera.SampleSkinPreview = false; }

    public override void Update(double dt)
    {
        base.Update(dt);
        if (!_recording) return;
        var snap = App.Camera.Snapshot;
        if (!ReferenceEquals(snap, _lastSnap) && snap.Hands > 0)
        {
            _lastSnap = snap;
            var v = _steps[_step] == Gesture.Heart && snap.CombinedVector != null ? snap.CombinedVector : snap.Vectors[0];
            _samples.Add(v);
        }
        if (Time >= _recordUntil)
        {
            _recording = false;
            if (_samples.Count >= 5)
            {
                App.Classifier.ReplaceSamples(_steps[_step], _samples.TakeLast(30));
                App.Audio.Play(Sfx.Perfect);
                Next();
            }
            else App.Audio.Play(Sfx.Miss); // руку не было видно: пробуем ещё раз
        }
    }

    void Next()
    {
        _step++;
        if (_step == 0) App.Camera.SampleSkinPreview = false;
        if (_step >= _steps.Count) { _done = true; App.Classifier.Save(); }
    }

    protected override void DrawContent(Graphics g)
    {
        float cx = Ui.W / 2f - 100;
        if (!App.Input.CameraAvailable)
        {
            Ui.Text(g, "Камера не найдена", cx, 220, 34, Color.Orange, center: true);
            Ui.Text(g, "Калибровка нужна только для игры жестами. Подключи веб-камеру и перезапусти игру.", cx, 270, 16, Color.White, center: true);
            Footer(g, "ESC: назад");
            return;
        }
        if (_done)
        {
            Ui.Text(g, "ГОТОВО!", cx, 220, 60, Color.Lime, center: true);
            Ui.Text(g, "Жесты сохранены. Проверь их: значок жеста появляется над окном камеры.", cx, 280, 16, Color.White, center: true);
            Footer(g, "ESC: в меню");
            return;
        }
        Ui.Text(g, Neuro ? $"Шаг {_step + 1} из {_steps.Count}" : $"Шаг {_step + 2} из {_steps.Count + 1}", cx, 110, 16, Color.Silver, center: true);
        if (_step < 0)
        {
            Ui.Text(g, "ЦВЕТ КОЖИ", cx, 180, 40, Color.White, center: true);
            Ui.Text(g, "Поднеси ладонь так, чтобы она закрыла розовую рамку в окне камеры,", cx, 240, 17, Color.White, center: true);
            Ui.Text(g, "и нажми ПРОБЕЛ. Сзади не должно быть ярких ламп и окон.", cx, 264, 17, Color.White, center: true);
        }
        else
        {
            var gesture = _steps[_step];
            var info = Gestures.Info(gesture);
            if (gesture == Gesture.None)
            {
                g.DrawImage(Ui.GestureIcon(Gesture.None, 170), cx - 85, 100);
                Ui.Text(g, "ОТКРЫТАЯ ЛАДОНЬ: положение отдыха между жестами", cx, 290, 20, Color.White, center: true);
            }
            else
            {
                g.DrawImage(Ui.GestureIcon(gesture, 170), cx - 85, 130);
                Ui.Text(g, $"{info.Name}: {info.Action}" + (gesture == Gesture.Heart ? " (двумя руками)" : gesture == Gesture.Middle ? " (секретный, можно пропустить)" : ""), cx, 320, 20, info.Color, center: true);
            }
            if (_recording)
            {
                float k = (float)Math.Clamp(1 - (_recordUntil - Time) / 2.0, 0, 1);
                g.FillRectangle(Ui.Brush(Color.FromArgb(160, 0, 0, 0)), cx - 200, 360, 400, 22);
                g.FillRectangle(Ui.Brush(Color.Red), cx - 200, 360, 400 * k, 22);
                Ui.Text(g, $"● ЗАПИСЬ: держи жест и слегка двигай рукой  ({_samples.Count})", cx, 400, 17, Color.Red, center: true);
            }
            else
            {
                Ui.Text(g, "Покажи жест в камеру и нажми ПРОБЕЛ. Запись идёт 2 секунды.", cx, 370, 17, Color.White, center: true);
                if (Neuro) Ui.Text(g, "Жесты работают и без калибровки. Она нужна, только если какой-то жест не узнаётся.", cx, 396, 13, Color.Silver, center: true, bold: false);
            }
        }
        Footer(g, "ПРОБЕЛ: записать    S: пропустить жест    DELETE: сбросить калибровку    ESC: назад");
    }

    public override void KeyDown(Keys key)
    {
        if (key == Keys.Escape) { Back(); return; }
        if (!App.Input.CameraAvailable || _done || _recording) return;
        if (key == Keys.Delete)
        {
            App.Classifier.ClearSamples();
            App.Classifier.Save();
            App.Audio.Play(Sfx.Miss);
        }
        else if (key == Keys.S) Next();
        else if (key == Keys.Space)
        {
            if (_step < 0) { App.Camera.SampleSkinRequested = true; App.Audio.Play(Sfx.Good); Next(); }
            else { _samples.Clear(); _recording = true; _recordUntil = Time + 2; App.Audio.Play(Sfx.Click); }
        }
    }
}

/// <summary>Магазин скинов цыплёнка и базуки за монеты.</summary>
public sealed class SkinsScene : MenuBase
{
    int _index;
    string _message = "";
    protected override string Title => "СКИНЫ";
    public SkinsScene(App app) : base(app) { }

    protected override void DrawContent(Graphics g)
    {
        var p = App.Player;
        Ui.Text(g, $"Монеты: {p.Coins}", 40, 96, 20, Color.Gold);
        for (int i = 0; i < Catalog.Skins.Length; i++)
        {
            var s = Catalog.Skins[i];
            bool sel = i == _index, owned = p.OwnedSkins.Contains(s.Code);
            bool active = p.ChickenSkin == s.Code || p.BazookaSkin == s.Code;
            float y = 130 + i * 38 + (sel ? (float)Math.Sin(Time * 25) * 1.5f : 0);
            float x = 40 + (float)Math.Sin(Time * 2 + i) * 4;
            Ui.Panel(g, new RectangleF(x, y, 420, 34), sel ? Color.FromArgb(240, 255, 200, 0) : Color.FromArgb(190, 20, 20, 40), null, 6);
            g.FillEllipse(Ui.Brush(s.Main), x + 8, y + 7, 20, 20);
            Ui.Text(g, (s.IsChicken ? "Цыплёнок: " : "Базука: ") + s.Title, x + 38, y + 6, 17, sel ? Color.Black : Color.White, outline: !sel);
            string state = active ? "НАДЕТО" : owned ? "КУПЛЕНО" : s.Price + " монет";
            Ui.Text(g, state, x + 300, y + 7, 15, active ? Color.Green : owned ? (sel ? Color.Black : Color.Silver) : (sel ? Color.DarkRed : Color.Gold), outline: !sel);
        }
        // Предпросмотр
        var cur = Catalog.Skins[_index];
        var skin = cur.IsChicken ? cur : Catalog.Skin(p.ChickenSkin);
        var gun = cur.IsChicken ? Catalog.Skin(p.BazookaSkin) : cur;
        Ui.Panel(g, new RectangleF(500, 120, 210, 220), Color.FromArgb(200, 15, 15, 35), Color.Gold);
        Sprites.Chicken(g, 590, 300, skin, gun, Time * 14, 0, 1, 1, false, false, 2.4f, Time);
        Ui.Text(g, _message, 250, 482, 16, Color.OrangeRed, center: true);
        Footer(g, "↑↓: выбор    ENTER: купить / надеть    ESC: назад");
    }

    public override void KeyDown(Keys key)
    {
        int n = Catalog.Skins.Length;
        if (key == Keys.Up) { _index = (_index + n - 1) % n; App.Audio.Play(Sfx.Click); }
        else if (key == Keys.Down) { _index = (_index + 1) % n; App.Audio.Play(Sfx.Click); }
        else if (key is Keys.Enter or Keys.Space) Apply();
        else base.KeyDown(key);
    }

    void Apply()
    {
        var p = App.Player;
        var s = Catalog.Skins[_index];
        if (!p.OwnedSkins.Contains(s.Code))
        {
            if (p.Coins < s.Price) { _message = "Не хватает монет. Играй и копи!"; App.Audio.Play(Sfx.Miss); return; }
            p.Coins -= s.Price;
            p.OwnedSkins.Add(s.Code);
            App.Audio.Play(Sfx.PowerUp);
        }
        else App.Audio.Play(Sfx.Good);
        if (s.IsChicken) p.ChickenSkin = s.Code; else p.BazookaSkin = s.Code;
        _message = "";
        App.Store.Save(p);
    }
}

public sealed class LeaderboardScene : MenuBase
{
    int _level = -1; // -1 общий зачёт, 0 бесконечный, 1..10 уровни
    List<RecordRow> _rows;
    protected override string Title => "ТАБЛИЦА ЛИДЕРОВ";
    public LeaderboardScene(App app) : base(app) => Load();

    void Load() => _rows = App.Store.Leaderboard(_level);

    protected override void DrawContent(Graphics g)
    {
        float cx = Ui.W / 2f - 100;
        string tab = _level == -1 ? "ОБЩИЙ ЗАЧЁТ" : _level == 0 ? "БЕСКОНЕЧНЫЙ РЕЖИМ" : "УРОВЕНЬ " + _level;
        Ui.Text(g, "◄  " + tab + "  ►", cx, 104, 22, Color.White, center: true);
        Ui.Panel(g, new RectangleF(cx - 300, 126, 600, 350), Color.FromArgb(205, 15, 15, 35), Color.Gold);
        if (_rows.Count == 0) Ui.Text(g, "Пока никто не играл. Будь первым!", cx, 290, 20, Color.Silver, center: true);
        for (int i = 0; i < _rows.Count; i++)
        {
            var r = _rows[i];
            bool me = r.Name == App.Player.Name;
            float y = 138 + i * 33;
            float x = cx - 280 + (i < 3 ? (float)Math.Sin(Time * 4 + i) * 3 : 0);
            var c = i == 0 ? Color.Gold : i == 1 ? Color.Silver : i == 2 ? Color.FromArgb(205, 127, 50) : Color.White;
            if (me) g.FillRectangle(Ui.Brush(Color.FromArgb(70, 255, 255, 0)), cx - 292, y - 2, 584, 30);
            Ui.Text(g, (i + 1) + ".", x, y, 20, c);
            Ui.Text(g, r.Name, x + 50, y, 20, c);
            Ui.Text(g, r.Score.ToString("N0"), x + 330, y, 20, c);
            Ui.Text(g, "комбо " + r.MaxCombo, x + 460, y + 3, 14, Color.Silver);
        }
        Footer(g, "←→: уровень    ESC: назад");
    }

    public override void KeyDown(Keys key)
    {
        if (key == Keys.Left) { _level = _level <= -1 ? 10 : _level - 1; Load(); App.Audio.Play(Sfx.Click); }
        else if (key == Keys.Right) { _level = _level >= 10 ? -1 : _level + 1; Load(); App.Audio.Play(Sfx.Click); }
        else base.KeyDown(key);
    }
}

public sealed class AchievementsScene : MenuBase
{
    protected override string Title => "ДОСТИЖЕНИЯ";
    public AchievementsScene(App app) : base(app) { }

    protected override void DrawContent(Graphics g)
    {
        var have = App.Player.Achievements;
        for (int i = 0; i < Catalog.Achievements.Length; i++)
        {
            var a = Catalog.Achievements[i];
            bool got = have.Contains(a.Code);
            float x = 24 + i % 2 * 348, y = 100 + i / 2 * 48 + (got ? (float)Math.Sin(Time * 3 + i) * 2 : 0);
            Ui.Panel(g, new RectangleF(x, y, 338, 42), got ? Color.FromArgb(215, 70, 55, 0) : Color.FromArgb(190, 25, 25, 35), got ? Color.Gold : null, 6);
            if (got) Ui.Star(g, x + 22, y + 21, 14, Color.Gold); else Ui.Lock(g, x + 22, y + 22, 22, Color.Gray);
            Ui.Text(g, a.Title, x + 44, y + 3, 16, got ? Color.Gold : Color.Silver);
            Ui.Text(g, a.Description, x + 44, y + 23, 12, Color.White, bold: false);
        }
        Footer(g, $"Получено {have.Count} из {Catalog.Achievements.Length}    ESC: назад");
    }
}

public sealed class StatsScene : MenuBase
{
    protected override string Title => "СТАТИСТИКА";
    public StatsScene(App app) : base(app) { }

    protected override void DrawContent(Graphics g)
    {
        var p = App.Player;
        Ui.Panel(g, new RectangleF(24, 96, 300, 380), Color.FromArgb(205, 15, 15, 35), Color.Gold);
        var fav = Gestures.Playable.OrderByDescending(x => p.Stat(x.Gesture).Hits).First();
        (string, string)[] rows =
        {
            ("Игрок", p.Name),
            ("Всего очков", p.TotalScore.ToString("N0")),
            ("Время в игре", $"{p.PlayTimeSec / 60} мин"),
            ("Смертей", p.Deaths.ToString()),
            ("Лучшее комбо", p.BestCombo.ToString()),
            ("Убито лис", p.FoxesKilled.ToString()),
            ("Убито орлов", p.EaglesKilled.ToString()),
            ("Убито пришельцев", p.AliensKilled.ToString()),
            ("Разбито астероидов", p.AsteroidsSmashed.ToString()),
            ("Побеждено боссов", p.BossesKilled.ToString()),
            ("Любимый жест", p.Stat(fav.Gesture).Hits > 0 ? fav.Name : "нет"),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            Ui.Text(g, rows[i].Item1, 38, 106 + i * 33, 15, Color.Silver);
            Ui.Text(g, rows[i].Item2, 200, 104 + i * 33, 17, Color.White);
        }

        Ui.Panel(g, new RectangleF(336, 96, 380, 380), Color.FromArgb(205, 15, 15, 35), Color.Gold);
        Ui.Text(g, "Точность жестов", 350, 102, 16, Color.Gold);
        int row = 0;
        foreach (var info in Gestures.Playable)
        {
            var s = p.Stat(info.Gesture);
            float y = 130 + row++ * 38;
            g.DrawImage(Ui.GestureIcon(info.Gesture, 34), 346, y - 4);
            Ui.Text(g, info.Name, 388, y + 2, 13, info.Color);
            g.FillRectangle(Ui.Brush(Color.FromArgb(120, 0, 0, 0)), 470, y + 4, 170, 14);
            float k = (float)Math.Min(1, s.Accuracy / 100) * (float)Math.Min(1, Time * 1.5);
            g.FillRectangle(Ui.Brush(info.Color), 470, y + 4, 170 * k, 14);
            Ui.Text(g, s.Attempts == 0 ? "нет" : $"{s.Accuracy:0}%", 648, y + 1, 14, Color.White);
        }
        Footer(g, "ESC: назад");
    }
}
