namespace ChickenGunRun.Core;

/// <summary>Экран игры: меню, уровень, калибровка и т.д.</summary>
public abstract class Scene
{
    protected readonly App App;
    protected Scene(App app) => App = app;

    /// <summary>Нужны ли руки в кадре (тревога «ДЕРЖИ РУКИ В КАМЕРЕ»).</summary>
    public virtual bool RequiresHands => false;

    public virtual void Enter() { }
    public virtual void Leave() { }
    public abstract void Update(double dt);
    public abstract void Draw(Graphics g);
    public virtual void KeyDown(Keys key) { }
    public virtual void MouseMove(Point p) { }
    public virtual void MouseClick(Point p) { }
    /// <summary>Вызывается, когда тревога закончилась и можно продолжать.</summary>
    public virtual void AlertChanged(AlertKind alert) { }
}

public enum AlertKind { None, NoPlayer, NoHands }

/// <summary>Вертикальное меню: стрелки, Enter и мышь.</summary>
public sealed class MenuList
{
    public sealed record Item(string Text, Action Action, Func<bool> Enabled = null, Func<string> Hint = null);

    public readonly List<Item> Items = new();
    public int Index;
    public float X = Ui.W / 2f, Y = 190, Step = 38, Size = 24;

    public void Add(string text, Action action, Func<bool> enabled = null, Func<string> hint = null) => Items.Add(new Item(text, action, enabled, hint));

    public void KeyDown(Keys k, App app)
    {
        if (k == Keys.Up || k == Keys.W) { Index = (Index - 1 + Items.Count) % Items.Count; app.Audio.Play(Audio.Sfx.Click); }
        else if (k == Keys.Down || k == Keys.S) { Index = (Index + 1) % Items.Count; app.Audio.Play(Audio.Sfx.Click); }
        else if (k == Keys.Enter || k == Keys.Space) Activate(app);
    }

    void Activate(App app)
    {
        var it = Items[Index];
        if (it.Enabled?.Invoke() == false) { app.Audio.Play(Audio.Sfx.Miss); return; }
        app.Audio.Play(Audio.Sfx.Good);
        it.Action();
    }

    int Hit(Point p)
    {
        for (int i = 0; i < Items.Count; i++)
            if (Math.Abs(p.Y - (Y + i * Step)) < Step / 2 && Math.Abs(p.X - X) < 260) return i;
        return -1;
    }

    public void MouseMove(Point p) { int i = Hit(p); if (i >= 0) Index = i; }
    public void MouseClick(Point p, App app) { int i = Hit(p); if (i >= 0) { Index = i; Activate(app); } }

    /// <summary>Кнопки не стоят на месте: качаются, а выбранная ещё и трясётся.</summary>
    public void Draw(Graphics g, double time)
    {
        for (int i = 0; i < Items.Count; i++)
        {
            var it = Items[i];
            bool en = it.Enabled?.Invoke() != false;
            bool sel = i == Index;
            float y = Y + i * Step;
            var st = g.Save();
            float wobX = (float)Math.Sin(time * 2.2 + i * 1.3) * 5;
            float rot = (float)Math.Sin(time * 1.7 + i * 0.9) * 1.6f;
            if (sel) { wobX += (float)Math.Sin(time * 31) * 2.5f; rot += (float)Math.Sin(time * 23) * 1.2f; }
            g.TranslateTransform(X + wobX, y);
            g.RotateTransform(rot);
            float w = sel ? 520 : 440, h = Step - 6;
            var fill = !en ? Color.FromArgb(170, 40, 40, 50) : sel ? Color.FromArgb(245, 255, 200, 0) : Color.FromArgb(190, 20, 20, 40);
            // скошенная плашка
            g.FillPolygon(Ui.Brush(Color.FromArgb(150, 0, 0, 0)), new PointF[] { new(-w / 2 + 16, -h / 2 + 5), new(w / 2 + 6, -h / 2 + 5), new(w / 2 - 6, h / 2 + 5), new(-w / 2 + 4, h / 2 + 5) });
            g.FillPolygon(Ui.Brush(fill), new PointF[] { new(-w / 2 + 12, -h / 2), new(w / 2, -h / 2), new(w / 2 - 12, h / 2), new(-w / 2, h / 2) });
            if (sel) g.FillPolygon(Ui.Brush(Color.FromArgb(230, 30, 30)), new PointF[] { new(-w / 2 + 12, -h / 2), new(-w / 2 + 26, -h / 2), new(-w / 2 + 14, h / 2), new(-w / 2, h / 2) });
            string text = it.Text + (it.Hint != null ? "   " + it.Hint() : "");
            Ui.Text(g, text, 0, 0, sel ? Size + 3 : Size, !en ? Color.Gray : sel ? Color.Black : Color.White, center: true, outline: !sel);
            g.Restore(st);
        }
    }
}
