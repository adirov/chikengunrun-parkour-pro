using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Drawing.Text;
using ChickenGunRun.Core;
using ChickenGunRun.Scenes;

namespace ChickenGunRun;

/// <summary>
/// Главное окно. Игра рисуется в буфер 960x540 и растягивается на окно:
/// так нагрузка одинаковая на любом экране, и слабый ноутбук справляется.
/// Игровой цикл свой (не таймер WinForms, у того потолок около 64 кадров): кадры идут
/// с частотой TargetFps из config.json, по умолчанию 100. Камера работает в своём потоке
/// и на частоту игры не влияет. Готовый кадр выводится в окно через StretchDIBits,
/// это в несколько раз быстрее, чем растягивать картинку средствами GDI+.
/// </summary>
public sealed class GameForm : Form
{
    readonly App _app;
    readonly IntPtr _pixels = Marshal.AllocHGlobal(Ui.W * Ui.H * 4);
    readonly Bitmap _buffer;
    // запасной таймер: пока окно таскают мышкой, обычный цикл стоит, а музыка идёт
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };
    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _last, _noPlayer, _noHands, _fps, _fpsAcc; int _fpsFrames;
    double _nextFrame, _lastFrame, _frameStep;
    int _slowSeconds;
    bool _lowQuality, _closed;
    BITMAPINFOHEADER _bmi;
    Bitmap _preview;
    bool _fullscreen;

    public GameForm(App app)
    {
        _app = app;
        _buffer = new Bitmap(Ui.W, Ui.H, Ui.W * 4, PixelFormat.Format32bppPArgb, _pixels);
        _bmi = new BITMAPINFOHEADER { biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = Ui.W, biHeight = -Ui.H, biPlanes = 1, biBitCount = 32 };
        _frameStep = 1.0 / Math.Clamp(app.Config.TargetFps, 20, 240);
        Text = "Chikengunrun Parkour Pro";
        ClientSize = new Size(1280, 720);
        MinimumSize = new Size(640, 400);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.Black;
        KeyPreview = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        app.ExitRequested = Close;
        app.SetScene(new IntroScene(app));
        if (app.Config.Fullscreen) ToggleFullscreen();
        timeBeginPeriod(1); // точный Sleep(1), иначе Windows спит по 15 мс
        Application.Idle += OnIdle;
        _timer.Tick += (_, _) => { if (_clock.Elapsed.TotalSeconds - _lastFrame > 0.05) Frame(); };
        _timer.Start();
    }

    /// <summary>Пока в очереди окна нет сообщений (клавиши, мышь), крутим кадры игры.</summary>
    void OnIdle(object sender, EventArgs e)
    {
        while (!_closed && !PeekMessage(out _, IntPtr.Zero, 0, 0, 0))
        {
            double wait = _nextFrame - _clock.Elapsed.TotalSeconds;
            if (wait > 0.0015) Thread.Sleep(1);
            else if (wait > 0) Thread.SpinWait(40);
            else Frame();
        }
    }

    void Frame()
    {
        if (_closed) return;
        double now = _clock.Elapsed.TotalSeconds;
        _nextFrame = Math.Max(_nextFrame + _frameStep, now - _frameStep);
        _lastFrame = now;
        Tick(now);
        if (WindowState == FormWindowState.Minimized) { Thread.Sleep(20); return; }
        Render();
        Present();
    }

    void Tick(double now)
    {
        double dt = Math.Min(0.1, now - _last);
        _last = now;
        _app.Now = now;
        _fpsAcc += dt; _fpsFrames++;
        if (_fpsAcc >= 1)
        {
            _fps = _fpsFrames / _fpsAcc; _fpsAcc = 0; _fpsFrames = 0;
            // Ноутбук не успевает: через 3 секунды подряд выключаем сглаживание фигур, это самая дорогая часть
            _slowSeconds = _fps < 0.6 / _frameStep ? _slowSeconds + 1 : 0;
            if (_slowSeconds >= 3 && _app.Config.AutoQuality) _lowQuality = true;
        }

        _app.Input.Update(now);
        UpdateAlert(dt);
        _app.Scene.Update(dt);

        var p = _app.Camera?.TakePreview();
        if (p != null) { _preview?.Dispose(); _preview = p; }
    }

    /// <summary>Сирена и красный экран, если камера потеряла игрока или руки.</summary>
    void UpdateAlert(double dt)
    {
        var input = _app.Input;
        // в автопрохождении игрок может отойти от камеры; F3/F4 при этом всё равно работают
        bool auto = _app.Autoplay;
        _noPlayer = input.PlayerVisible || auto && !input.SimulateNoPlayer ? 0 : _noPlayer + dt;
        _noHands = input.HandsVisible || !_app.Scene.RequiresHands || auto && !input.SimulateNoHands ? 0 : _noHands + dt;
        var alert = _noPlayer > 0.8 ? AlertKind.NoPlayer : _noHands > 2.0 ? AlertKind.NoHands : AlertKind.None;
        if (alert != _app.Alert)
        {
            _app.Alert = alert;
            _app.Audio.Siren(alert != AlertKind.None);
            _app.Scene.AlertChanged(alert);
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    /// <summary>Windows просит перерисовать окно (размер, перекрытие): чистим поля и выводим последний кадр.</summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Color.Black);
        Present();
    }

    /// <summary>Рисует кадр игры в буфер 960x540.</summary>
    void Render()
    {
        using (var g = Graphics.FromImage(_buffer))
        {
            g.SmoothingMode = _app.Config.Antialias && !_lowQuality ? SmoothingMode.AntiAlias : SmoothingMode.HighSpeed;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.Low;
            _app.Scene.Draw(g);
            DrawCamera(g);
            _app.DrawToasts(g);
            DrawAlert(g);
            Ui.Text(g, $"{_fps:0} FPS", 6, Ui.H - 16, 10, Color.FromArgb(160, 255, 255, 255), outline: false, bold: false);
            if (_app.Autoplay)
                Ui.Text(g, "АВТОПРОХОЖДЕНИЕ ВКЛ (F5)  рекорды не засчитываются", 60, Ui.H - 18, 12, Color.Lime, outline: true);
        }
    }

    /// <summary>Выводит буфер в окно, растягивая до его размера.</summary>
    void Present()
    {
        if (_closed || !IsHandleCreated) return;
        var r = Viewport();
        if (r.Width <= 0 || r.Height <= 0) return;
        IntPtr dc = GetDC(Handle);
        if (dc == IntPtr.Zero) return;
        SetStretchBltMode(dc, 3); // COLORONCOLOR: без сглаживания, быстро
        StretchDIBits(dc, r.X, r.Y, r.Width, r.Height, 0, 0, Ui.W, Ui.H, _pixels, ref _bmi, 0, 0x00CC0020);
        ReleaseDC(Handle, dc);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

    [DllImport("user32.dll")] static extern bool PeekMessage(out MSG msg, IntPtr hWnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern int StretchDIBits(IntPtr dc, int x, int y, int w, int h, int sx, int sy, int sw, int sh,
        IntPtr bits, ref BITMAPINFOHEADER info, uint usage, uint rop);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

    /// <summary>Область окна с сохранением пропорций 16:9.</summary>
    Rectangle Viewport()
    {
        float s = Math.Min(ClientSize.Width / (float)Ui.W, ClientSize.Height / (float)Ui.H);
        int w = (int)(Ui.W * s), h = (int)(Ui.H * s);
        return new Rectangle((ClientSize.Width - w) / 2, (ClientSize.Height - h) / 2, w, h);
    }

    Point ToVirtual(Point p)
    {
        var r = Viewport();
        return new Point((p.X - r.X) * Ui.W / Math.Max(1, r.Width), (p.Y - r.Y) * Ui.H / Math.Max(1, r.Height));
    }

    /// <summary>Видео с камеры всегда на экране: игрок видит себя и рамки распознавания.</summary>
    void DrawCamera(Graphics g)
    {
        const int w = 224, h = 168;
        var r = new Rectangle(Ui.W - w - 10, Ui.H - h - 10, w, h);
        var input = _app.Input;
        g.FillRectangle(Ui.Brush(Color.FromArgb(220, 10, 10, 20)), r);
        if (_preview != null && input.CameraAvailable)
        {
            g.DrawImage(_preview, r);
        }
        else
        {
            Ui.Text(g, "КАМЕРА НЕ НАЙДЕНА", r.X + w / 2f, r.Y + 100, 14, Color.Orange, center: true);
        }
        var border = _app.Alert != AlertKind.None ? Color.Red : input.KeyboardMode ? Color.Orange : Color.Lime;
        using (var pen = new Pen(border, 3)) g.DrawRectangle(pen, r);

        string mode = input.KeyboardMode ? "КЛАВИАТУРА (1-9)  F2: камера" : $"КАМЕРА {(input.Vision.Neuro ? "ИИ" : "ЛАЙТ")} {input.Vision.Fps:0} к/с  F2: клавиши";
        g.FillRectangle(Ui.Brush(Color.FromArgb(180, 0, 0, 0)), r.X, r.Bottom - 18, w, 18);
        Ui.Text(g, mode, r.X + 5, r.Bottom - 16, 11, border, outline: false);

        // Какие жесты сейчас видит игра
        int i = 0;
        foreach (var gest in input.Current.Take(2))
            g.DrawImage(Ui.GestureIcon(gest, 44), r.X + 4 + i++ * 46, r.Y + 4);
    }

    void DrawAlert(Graphics g)
    {
        if (_app.Alert == AlertKind.None) return;
        bool blink = (int)(_app.Now * 4) % 2 == 0;
        g.FillRectangle(Ui.Brush(Color.FromArgb(blink ? 150 : 95, 255, 0, 0)), 0, 0, Ui.W, Ui.H);
        using (var pen = new Pen(Color.FromArgb(blink ? 255 : 120, 255, 0, 0), 24)) g.DrawRectangle(pen, 0, 0, Ui.W, Ui.H);
        if (blink)
        {
            string text = _app.Alert == AlertKind.NoPlayer ? "ИГРОК НЕ НАЙДЕН" : "ДЕРЖИ РУКИ В КАМЕРЕ";
            Ui.Panel(g, new RectangleF(Ui.W / 2f - 360, Ui.H / 2f - 60, 720, 120), Color.FromArgb(240, 180, 0, 0), Color.Yellow, 6);
            Ui.Text(g, text, Ui.W / 2f, Ui.H / 2f, 52, Color.Yellow, center: true);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var input = _app.Input;
        if (e.Alt) return; // Alt+F4 и другие системные сочетания не трогаем
        switch (e.KeyCode)
        {
            case Keys.F2:
                if (input.CameraAvailable) input.KeyboardMode = !input.KeyboardMode;
                break;
            case Keys.F3: input.SimulateNoPlayer = !input.SimulateNoPlayer; break;
            case Keys.F4: input.SimulateNoHands = !input.SimulateNoHands; break;
            case Keys.F5: _app.Autoplay = !_app.Autoplay; break;
            case Keys.F11: ToggleFullscreen(); break;
            default:
                input.KeyDown(e.KeyCode, _app.Now);
                _app.Scene.KeyDown(e.KeyCode);
                break;
        }
        e.Handled = e.SuppressKeyPress = true;
    }

    protected override void OnKeyUp(KeyEventArgs e) => _app.Input.KeyUp(e.KeyCode);
    protected override void OnMouseMove(MouseEventArgs e) => _app.Scene.MouseMove(ToVirtual(e.Location));
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) _app.Scene.MouseClick(ToVirtual(e.Location)); }

    void ToggleFullscreen()
    {
        _fullscreen = !_fullscreen;
        FormBorderStyle = _fullscreen ? FormBorderStyle.None : FormBorderStyle.Sizable;
        WindowState = _fullscreen ? FormWindowState.Maximized : FormWindowState.Normal;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _closed = true;
        Application.Idle -= OnIdle;
        _timer.Stop();
        timeEndPeriod(1);
        _app.Scene.Leave();
        base.OnFormClosed(e);
    }
}
