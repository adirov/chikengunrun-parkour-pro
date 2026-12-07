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

    public void Draw(Graphics g, double time)
    {
        for (int i = 0; i < Items.Count; i++)
        {
            var it = Items[i];
            bool en = it.Enabled?.Invoke() != false;
            bool sel = i == Index;
            float y = Y + i * Step;
            if (sel)
            {
                float pulse = (float)(Math.Sin(time * 6) * 4);
                Ui.Panel(g, new RectangleF(X - 250 - pulse, y - Step / 2 + 2, 500 + pulse * 2, Step - 4), Color.FromArgb(200, 255, 200, 0));
            }
            string text = it.Text + (it.Hint != null ? "   " + it.Hint() : "");
            Ui.Text(g, text, X, y, Size, !en ? Color.Gray : sel ? Color.Black : Color.White, center: true, outline: !sel);
        }
    }
}
