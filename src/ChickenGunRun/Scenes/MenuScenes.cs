using ChickenGunRun.Audio;
using ChickenGunRun.Core;
using ChickenGunRun.Data;
using ChickenGunRun.Game;

namespace ChickenGunRun.Scenes;

/// <summary>Общая основа экранов меню: живой фон, заголовок, ESC = назад.</summary>
public abstract class MenuBase : Scene
{
    protected double Time;
    protected virtual string Title => "";
    protected virtual float Dim => 0.55f;
    protected MenuBase(App app) : base(app) { }

    public override void Update(double dt)
    {
        Time += dt;
        MenuShow.Instance.Update(dt, App.Config.Blood);
    }

    public override void Draw(Graphics g)
    {
        MenuShow.Instance.Draw(g, App.Player, Dim);
        if (Title != "") Shaky(g, Title, Ui.W / 2f, 52, 44, Color.Gold);
        DrawContent(g);
    }

    protected abstract void DrawContent(Graphics g);

    /// <summary>Заголовок, который слегка качается и подпрыгивает.</summary>
    protected void Shaky(Graphics g, string text, float x, float y, float size, Color c)
    {
        var st = g.Save();
        g.TranslateTransform(x, y + (float)Math.Sin(Time * 5) * 3);
        g.RotateTransform((float)Math.Sin(Time * 2.3) * 2);
        Ui.Text(g, text, 4, 4, size, Color.FromArgb(230, 200, 20, 20), center: true, outline: false);
        Ui.Text(g, text, 0, 0, size, c, center: true);
        g.Restore(st);
    }

    protected void Footer(Graphics g, string text) => Ui.Text(g, text, 16, Ui.H - 40, 14, Color.Silver);

    public override void KeyDown(Keys key)
    {
        if (key == Keys.Escape) Back();
    }

    protected virtual void Back()
    {
        App.Audio.Play(Sfx.Click);
        App.SetScene(new MenuScene(App));
    }
}

/// <summary>Главное меню.</summary>
public sealed class MenuScene : MenuBase
{
    readonly MenuList _menu = new() { X = 330, Y = 158, Step = 31, Size = 18 };
    protected override float Dim => 0.25f;

    public MenuScene(App app) : base(app)
    {
        var p = app.Player;
        _menu.Add("ИГРАТЬ", () => App.SetScene(new LevelSelectScene(App, false)));
        _menu.Add("БЕСКОНЕЧНЫЙ РЕЖИМ", () => App.SetScene(new GameScene(App, App.Levels.Endless, false)),
            () => p.MaxLevel >= 11, () => p.MaxLevel >= 11 ? "" : "пройди 10 уровней");
        _menu.Add("ТРЕНИРОВКА", () => App.SetScene(new LevelSelectScene(App, true)));
        _menu.Add("КАЛИБРОВКА ЖЕСТОВ", () => App.SetScene(new CalibrationScene(App)),
            null, () => App.Classifier.IsCalibrated ? "готово" : "");
        _menu.Add("СКИНЫ", () => App.SetScene(new SkinsScene(App)));
        _menu.Add("ТАБЛИЦА ЛИДЕРОВ", () => App.SetScene(new LeaderboardScene(App)));
        _menu.Add("ДОСТИЖЕНИЯ", () => App.SetScene(new AchievementsScene(App)),
            null, () => $"{p.Achievements.Count}/{Catalog.Achievements.Length}");
        _menu.Add("СТАТИСТИКА", () => App.SetScene(new StatsScene(App)));
        _menu.Add("НАСТРОЙКИ", () => App.SetScene(new SettingsScene(App)));
        _menu.Add("АВТОРЫ", () => App.SetScene(new CreditsScene(App)));
        _menu.Add("ВЫХОД", () => App.ExitRequested?.Invoke());
    }

    protected override void DrawContent(Graphics g)
    {
        // Логотип: трясётся и пульсирует
        var st = g.Save();
        float pulse = 1 + (float)Math.Sin(Time * 6) * 0.03f;
        g.TranslateTransform(Ui.W / 2f, 62);
        g.RotateTransform((float)Math.Sin(Time * 1.9) * 2.5f);
        g.ScaleTransform(pulse, pulse);
        Ui.Text(g, "CHIKENGUNRUN", 5, 5, 74, Color.FromArgb(230, 200, 0, 0), center: true, outline: false);
        Ui.Text(g, "CHIKENGUNRUN", 0, 0, 74, Color.Gold, center: true);
        g.Restore(st);
        st = g.Save();
        g.TranslateTransform(Ui.W / 2f + 190, 112);
        g.RotateTransform(-6 + (float)Math.Sin(Time * 9) * 3);
        Ui.Panel(g, new RectangleF(-120, -18, 240, 36), Color.FromArgb(240, 220, 20, 20), Color.White, 4);
        Ui.Text(g, "PARKOUR PRO", 0, 0, 26, Color.White, center: true);
        g.Restore(st);

        _menu.Draw(g, Time);

        var p = App.Player;
        Ui.Panel(g, new RectangleF(Ui.W - 250, 150, 236, 96), Color.FromArgb(200, 15, 15, 35), Color.Gold);
        Ui.Text(g, p.Name, Ui.W - 238, 158, 18, Color.White);
        Ui.Text(g, $"Монеты: {p.Coins}", Ui.W - 238, 186, 15, Color.Gold);
        Ui.Text(g, $"Открыт уровень: {Math.Min(10, p.MaxLevel)}", Ui.W - 238, 206, 15, Color.Silver);
        Ui.Text(g, App.Store.Online ? "● MySQL подключён" : "● MySQL нет: сохранение в файл", Ui.W - 238, 226, 11, App.Store.Online ? Color.LightGreen : Color.Orange, bold: false);
        Footer(g, "↑↓ или мышь: выбор    ENTER: ок    F2: камера/клавиатура    F11: на весь экран");
    }

    public override void KeyDown(Keys key) => _menu.KeyDown(key, App);
    public override void MouseMove(Point p) => _menu.MouseMove(p);
    public override void MouseClick(Point p) => _menu.MouseClick(p, App);
}

/// <summary>Интро при каждом запуске: логотип влетает со взрывом, потом команда.</summary>
public sealed class IntroScene : MenuBase
{
    const double TeamStart = 2.6, PerMember = 1.5;
    double End => TeamStart + Team.Members.Length * PerMember + 1.2;
    int _lastBoom = -1;
    protected override float Dim => 0.5f;

    public IntroScene(App app) : base(app) { }

    public override void Update(double dt)
    {
        base.Update(dt);
        // удар на появление логотипа и каждого участника
        int idx = Time < 0.7 ? -1 : Time < TeamStart ? 0 : 1 + (int)((Time - TeamStart) / PerMember);
        if (idx != _lastBoom && idx <= Team.Members.Length)
        {
            _lastBoom = idx;
            App.Audio.Play(idx == 0 ? Sfx.Explosion : Sfx.Kick);
        }
        if (Time > End) App.SetScene(new MenuScene(App));
    }

    protected override void DrawContent(Graphics g)
    {
        float cx = Ui.W / 2f;
        if (Time < 0.7)
        {
            g.FillRectangle(Ui.Brush(Color.FromArgb((int)(255 * (1 - Time / 0.7)), 0, 0, 0)), 0, 0, Ui.W, Ui.H);
            return;
        }
        // Логотип падает сверху и трясётся от удара
        double lt = Time - 0.7;
        float drop = (float)Math.Min(1, lt / 0.18);
        float scale = 3.2f - 2.2f * drop;
        float shake = lt is > 0.18 and < 0.6 ? (float)((0.6 - lt) * 30) : 0;
        var st = g.Save();
        g.TranslateTransform(cx + (float)Math.Sin(Time * 90) * shake, (Time < TeamStart ? 220 : 80) + (float)Math.Cos(Time * 70) * shake);
        g.ScaleTransform(scale * (Time < TeamStart ? 1 : 0.62f), scale * (Time < TeamStart ? 1 : 0.62f));
        g.RotateTransform((float)Math.Sin(Time * 2) * 2);
        Ui.Text(g, "CHIKENGUNRUN", 6, 6, 92, Color.FromArgb(230, 200, 0, 0), center: true, outline: false);
        Ui.Text(g, "CHIKENGUNRUN", 0, 0, 92, Color.Gold, center: true);
        Ui.Text(g, "PARKOUR PRO", 0, 70, 40, Color.White, center: true);
        g.Restore(st);
        if (lt is > 0.18 and < 0.4) g.FillRectangle(Ui.Brush(Color.FromArgb((int)(220 * (0.4 - lt) / 0.22), 255, 255, 255)), 0, 0, Ui.W, Ui.H);

        if (Time >= TeamStart)
        {
            Ui.Text(g, "НАД ИГРОЙ РАБОТАЛИ", cx, 170, 18, Color.Silver, center: true);
            for (int i = 0; i < Team.Members.Length; i++)
            {
                double mt = Time - TeamStart - i * PerMember;
                if (mt < 0) break;
                var m = Team.Members[i];
                // строка вылетает сбоку и встаёт на место с отскоком
                float k = (float)Math.Min(1, mt / 0.25);
                float ease = 1 - (1 - k) * (1 - k);
                float x = cx + (i % 2 == 0 ? -1 : 1) * (1 - ease) * 700 + (mt < 0.5 ? (float)Math.Sin(mt * 60) * (float)(0.5 - mt) * 16 : 0);
                float y = 215 + i * 68;
                var s2 = g.Save();
                g.TranslateTransform(x, y);
                g.RotateTransform((float)Math.Sin(Time * 2 + i) * 1.2f);
                g.FillPolygon(Ui.Brush(Color.FromArgb(225, 15, 15, 35)), new PointF[] { new(-330, -28), new(340, -28), new(322, 28), new(-348, 28) });
                g.FillPolygon(Ui.Brush(m.Color), new PointF[] { new(-330, -28), new(-312, -28), new(-330, 28), new(-348, 28) });
                Ui.Text(g, m.Name.ToUpper(), 0, -9, 28, Color.White, center: true);
                Ui.Text(g, m.Role, 0, 15, 14, m.Color, center: true);
                g.Restore(s2);
            }
        }
        if (Time > 1.5 && (int)(Time * 2) % 2 == 0) Ui.Text(g, "нажми любую клавишу", 16, Ui.H - 40, 14, Color.Silver);
    }

    public override void KeyDown(Keys key) { if (Time > 1.2) App.SetScene(new MenuScene(App)); }
    public override void MouseClick(Point p) { if (Time > 1.2) App.SetScene(new MenuScene(App)); }
}

public sealed class CreditsScene : MenuBase
{
    protected override string Title => "АВТОРЫ";
    public CreditsScene(App app) : base(app) { }

    protected override void DrawContent(Graphics g)
    {
        float cx = Ui.W / 2f - 60;
        for (int i = 0; i < Team.Members.Length; i++)
        {
            var m = Team.Members[i];
            var st = g.Save();
            g.TranslateTransform(cx + (float)Math.Sin(Time * 2.4 + i * 1.4) * 8, 150 + i * 76);
            g.RotateTransform((float)Math.Sin(Time * 1.8 + i) * 1.8f);
            g.FillPolygon(Ui.Brush(Color.FromArgb(225, 15, 15, 35)), new PointF[] { new(-330, -30), new(340, -30), new(322, 30), new(-348, 30) });
            g.FillPolygon(Ui.Brush(m.Color), new PointF[] { new(-330, -30), new(-312, -30), new(-330, 30), new(-348, 30) });
            Ui.Text(g, $"{i + 1}", -290, 0, 34, m.Color, center: true);
            Ui.Text(g, m.Name.ToUpper(), 10, -10, 28, Color.White, center: true);
            Ui.Text(g, m.Role, 10, 15, 14, m.Color, center: true);
            g.Restore(st);
        }
        Ui.Text(g, "C# WinForms  •  OpenCV  •  MySQL", cx, 452, 16, Color.Silver, center: true);
        Footer(g, "ESC: назад");
    }
}

/// <summary>Выбор уровня (обычная игра или тренировка).</summary>
public sealed class LevelSelectScene : MenuBase
{
    readonly bool _training;
    readonly List<LevelDef> _levels;
    int _index;
    const int Cols = 6;
    protected override string Title => _training ? "ТРЕНИРОВКА" : "ВЫБОР УРОВНЯ";

    public LevelSelectScene(App app, bool training) : base(app)
    {
        _training = training;
        _levels = app.Levels.Ordered();
        int want = Math.Clamp(app.Player.MaxLevel, 1, 10);
        _index = Math.Max(0, _levels.FindIndex(l => l.Number == want));
    }

    /// <summary>SPECIAL уровни открываются после 3 уровня.</summary>
    bool Unlocked(LevelDef d) => _training || (d.Special ? App.Player.MaxLevel >= 4 : d.Number <= App.Player.MaxLevel);
    static RectangleF Tile(int i) => new(18 + i % Cols * 117, 118 + i / Cols * 152, 108, 136);

    protected override void DrawContent(Graphics g)
    {
        for (int i = 0; i < _levels.Count; i++)
        {
            var def = _levels[i];
            var r = Tile(i);
            bool sel = i == _index, open = Unlocked(def);
            var st = g.Save();
            g.TranslateTransform(r.X + r.Width / 2, r.Y + r.Height / 2 + (float)Math.Sin(Time * 3 + i * 0.8) * 4);
            g.RotateTransform((float)Math.Sin(Time * 2 + i) * (sel ? 4 : 1.5f));
            if (sel) g.ScaleTransform(1.1f, 1.1f);
            var box = new RectangleF(-54, -68, 108, 136);
            var fill = !open ? Color.FromArgb(210, 40, 40, 45) : def.Special ? Color.FromArgb(235, 150, 20, 90)
                : def.Space ? Color.FromArgb(230, 50, 20, 110) : Color.FromArgb(230, 20, 80, 130);
            Ui.Panel(g, box, fill, sel ? Color.Gold : Color.FromArgb(120, 255, 255, 255));
            if (!open) Ui.Lock(g, 0, -24, 44, Color.Gray);
            else if (def.Special) Ui.Star(g, 0, -26, 26, Color.White);
            else Ui.Text(g, def.Number.ToString(), 0, -26, 46, Color.White, center: true);
            Ui.Text(g, def.Title, 0, 16, 12, open ? Color.Gold : Color.Gray, center: true);
            Ui.Text(g, def.Special ? "SPECIAL" : def.Boss ? "БОСС" : def.Space ? "космос" : "город", 0, 38, 11,
                def.Boss || def.Special ? Color.OrangeRed : Color.Silver, center: true);
            g.Restore(st);
        }
        var cur = _levels[_index];
        bool hasFile = File.Exists(cur.MusicPath ?? "");
        float cx = Ui.W / 2f - 120;
        if (cur.Track != "") Ui.Text(g, "♪ " + cur.Track, cx, 432, 17, Color.White, center: true);
        Ui.Text(g, $"Темп {cur.Bpm * cur.Speed:0} уд/мин  •  " +
                   (hasFile ? "песня найдена" : $"нет файла {cur.Music}, играет встроенный бит"), cx, 458, 13, hasFile ? Color.LightGreen : Color.Orange, center: true);
        Footer(g, "←→↑↓: выбор    ENTER: играть    ESC: назад");
    }

    void Start()
    {
        if (!Unlocked(_levels[_index])) { App.Audio.Play(Sfx.Miss); return; }
        App.Audio.Play(Sfx.Good);
        App.SetScene(new GameScene(App, _levels[_index], _training));
    }

    public override void KeyDown(Keys key)
    {
        int old = _index, n = _levels.Count;
        switch (key)
        {
            case Keys.Left: _index = (_index + n - 1) % n; break;
            case Keys.Right: _index = (_index + 1) % n; break;
            case Keys.Up: if (_index - Cols >= 0) _index -= Cols; break;
            case Keys.Down: if (_index + Cols < n) _index += Cols; break;
            case Keys.Enter: case Keys.Space: Start(); return;
            default: base.KeyDown(key); return;
        }
        if (old != _index) App.Audio.Play(Sfx.Click);
    }

    public override void MouseMove(Point p) { for (int i = 0; i < _levels.Count; i++) if (Tile(i).Contains(p)) _index = i; }
    public override void MouseClick(Point p) { for (int i = 0; i < _levels.Count; i++) if (Tile(i).Contains(p)) { _index = i; Start(); return; } }
}

/// <summary>
/// Настройка темпа песни. Включаешь трек, стучишь ПРОБЕЛОМ в такт, игра считает BPM и сдвиг
/// первого удара и записывает их в levels.json. Так любая песня попадает в ритм без поиска BPM в интернете.
/// </summary>
public sealed class TempoScene : MenuBase
{
    readonly List<LevelDef> _levels;
    readonly List<double> _taps = new();
    int _index;
    bool _loaded;
    string _message = "";
    protected override string Title => "НАСТРОЙКА ТЕМПА";
    protected override float Dim => 0.75f;

    public TempoScene(App app) : base(app)
    {
        _levels = app.Levels.Ordered();
        _levels.Add(app.Levels.Endless);
    }

    LevelDef Cur => _levels[_index];
    public override void Enter() => Load();
    public override void Leave() => App.Audio.StopMusic();

    void Load()
    {
        _taps.Clear();
        _loaded = App.Audio.LoadMusic(Cur.MusicPath);
        if (_loaded) App.Audio.PlayMusic();
        _message = "";
    }

    protected override void DrawContent(Graphics g)
    {
        float cx = Ui.W / 2f - 110;
        var d = Cur;
        string name = d.Endless ? "Бесконечный режим" : d.Special ? "SPECIAL: " + d.Title : $"Уровень {d.Number}: {d.Title}";
        Ui.Text(g, "◄  " + name + "  ►", cx, 104, 22, Color.White, center: true);
        Ui.Text(g, d.Track == "" ? d.Music : "♪ " + d.Track, cx, 132, 15, Color.Silver, center: true);
        if (!_loaded)
        {
            Ui.Text(g, "Файл не найден: " + d.Music, cx, 230, 24, Color.Orange, center: true);
            Ui.Text(g, "Положи mp3 с таким именем в папку Music рядом с игрой.", cx, 266, 16, Color.White, center: true);
        }
        else
        {
            // круг мигает по текущим Bpm и OffsetMs: если мигает в такт песне, всё настроено верно
            double t = App.Audio.MusicTime - d.OffsetMs / 1000.0;
            double phase = t / d.Beat % 1; if (phase < 0) phase += 1;
            float r = 54 + (float)(1 - phase) * 26;
            g.FillEllipse(Ui.Brush(Color.FromArgb((int)(255 * (1 - phase * 0.8)), 255, 200, 0)), cx - r, 232 - r, r * 2, r * 2);
            Ui.Text(g, $"{d.Bpm:0.0}", cx, 226, 38, Color.Black, center: true, outline: false);
            Ui.Text(g, "уд/мин", cx, 254, 13, Color.Black, center: true, outline: false);
            Ui.Text(g, $"Сдвиг первого удара: {d.OffsetMs} мс      Ударов записано: {_taps.Count}", cx, 336, 16, Color.White, center: true);
            Ui.Text(g, "Стучи ПРОБЕЛОМ ровно в такт песне, минимум 8 раз. Потом нажми ENTER.", cx, 366, 16, Color.Gold, center: true);
            Ui.Text(g, "↑↓: темп ±0.5     [ ]: сдвиг ±10 мс     R: начать заново", cx, 392, 14, Color.Silver, center: true);
        }
        Ui.Text(g, _message, cx, 430, 18, Color.Lime, center: true);
        Footer(g, "←→: уровень    ПРОБЕЛ: удар    ENTER: посчитать и сохранить    ESC: назад");
    }

    /// <summary>Прямая через точки (номер удара, время): наклон = длина удара, сдвиг = первый удар.</summary>
    void Compute()
    {
        int n = _taps.Count;
        if (n < 8) { _message = "Нужно минимум 8 ударов"; App.Audio.Play(Sfx.Miss); return; }
        double mx = (n - 1) / 2.0, my = _taps.Average(), num = 0, den = 0;
        for (int i = 0; i < n; i++) { num += (i - mx) * (_taps[i] - my); den += (i - mx) * (i - mx); }
        double beat = num / den;
        if (beat < 0.2 || beat > 1.5) { _message = "Не получилось, попробуй ещё раз ровнее"; _taps.Clear(); return; }
        double first = my - beat * mx;
        var d = Cur;
        d.Bpm = Math.Round(60.0 / beat * 2) / 2;      // до половинки
        double off = first % d.Beat; if (off < 0) off += d.Beat;
        d.OffsetMs = (int)(off * 1000);
        Save("Сохранено: " + d.Bpm.ToString("0.0") + " уд/мин. Круг должен мигать в такт.");
        _taps.Clear();
    }

    void Save(string message)
    {
        App.Levels.Save();
        _message = message;
        App.Audio.Play(Sfx.Perfect);
    }

    public override void KeyDown(Keys key)
    {
        var d = Cur;
        switch (key)
        {
            case Keys.Left: _index = (_index + _levels.Count - 1) % _levels.Count; Load(); break;
            case Keys.Right: _index = (_index + 1) % _levels.Count; Load(); break;
            case Keys.Space when _loaded:
                double t = App.Audio.MusicTime;
                if (_taps.Count > 0 && t - _taps[^1] > 2.5) _taps.Clear(); // долгая пауза: считаем заново
                _taps.Add(t);
                App.Audio.Play(Sfx.Hat);
                break;
            case Keys.Enter when _loaded: Compute(); break;
            case Keys.R: Load(); break;
            case Keys.Up: d.Bpm += 0.5; Save("Темп " + d.Bpm.ToString("0.0")); break;
            case Keys.Down: d.Bpm = Math.Max(40, d.Bpm - 0.5); Save("Темп " + d.Bpm.ToString("0.0")); break;
            case Keys.OemOpenBrackets: d.OffsetMs = Math.Max(0, d.OffsetMs - 10); Save("Сдвиг " + d.OffsetMs + " мс"); break;
            case Keys.OemCloseBrackets: d.OffsetMs += 10; Save("Сдвиг " + d.OffsetMs + " мс"); break;
            default: base.KeyDown(key); break;
        }
    }
}

/// <summary>Настройки. Сохраняются в config.json.</summary>
public sealed class SettingsScene : MenuBase
{
    readonly MenuList _menu = new() { X = Ui.W / 2f - 60, Y = 118, Step = 36, Size = 18 };
    protected override string Title => "НАСТРОЙКИ";

    public SettingsScene(App app) : base(app)
    {
        var c = app.Config;
        string OnOff(bool b) => b ? "ВКЛ" : "ВЫКЛ";
        _menu.Add("Управление", () => { if (App.Input.CameraAvailable) App.Input.KeyboardMode = !App.Input.KeyboardMode; },
            null, () => App.Input.KeyboardMode ? "КЛАВИАТУРА" : "КАМЕРА");
        _menu.Add("Кровь", () => c.Blood = !c.Blood, null, () => OnOff(c.Blood));
        _menu.Add("Сглаживание графики", () => c.Antialias = !c.Antialias, null, () => c.Antialias ? "ВКЛ (красивее)" : "ВЫКЛ (быстрее)");
        _menu.Add("Громкость музыки", () => c.MusicVolume = (c.MusicVolume + 200) % 1200, null, () => c.MusicVolume / 10 + "%");
        _menu.Add("Громкость сирены", () => c.SirenVolume = c.SirenVolume >= 1000 ? 200 : c.SirenVolume + 200, null, () => c.SirenVolume / 10 + "%");
        _menu.Add("Кадров камеры в секунду", () => c.VisionFps = c.VisionFps switch { 10 => 15, 15 => 20, 20 => 30, _ => 10 },
            null, () => c.VisionFps + " (после перезапуска)");
        _menu.Add("Задержка камеры", () => c.InputLatencyMs = (c.InputLatencyMs + 40) % 400, null, () => c.InputLatencyMs + " мс");
        _menu.Add("На весь экран при запуске", () => c.Fullscreen = !c.Fullscreen, null, () => OnOff(c.Fullscreen));
        _menu.Add("НАСТРОЙКА ТЕМПА ПЕСЕН", () => { App.Config.Save(); App.SetScene(new TempoScene(App)); });
        _menu.Add("НАЗАД", Back);
    }

    protected override void DrawContent(Graphics g)
    {
        _menu.Draw(g, Time);
        Footer(g, "ENTER: изменить    ESC: назад    F3 / F4: проверить тревоги (игрок / руки)");
    }

    protected override void Back() { App.Config.Save(); base.Back(); }
    public override void KeyDown(Keys key) { if (key == Keys.Escape) Back(); else _menu.KeyDown(key, App); }
    public override void MouseMove(Point p) => _menu.MouseMove(p);
    public override void MouseClick(Point p) => _menu.MouseClick(p, App);
}
