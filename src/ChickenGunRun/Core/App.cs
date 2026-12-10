using ChickenGunRun.Audio;
using ChickenGunRun.Data;
using ChickenGunRun.Game;
using ChickenGunRun.Vision;

namespace ChickenGunRun.Core;

/// <summary>Всё общее для сцен: настройки, звук, камера, база, текущий игрок.</summary>
public sealed class App : IDisposable
{
    public GameConfig Config;
    public AudioManager Audio;
    public GestureClassifier Classifier;
    public CameraService Camera;
    public GestureInput Input;
    public IDataStore Store;
    public Player Player;
    public LevelSet Levels;
    public Scene Scene { get; private set; }
    public AlertKind Alert;
    /// <summary>Автопрохождение (F5): цыплёнок сам проходит уровень. Рекорды и достижения не засчитываются.</summary>
    public bool Autoplay;
    /// <summary>Реальное время с запуска, секунды.</summary>
    public double Now;
    public readonly Random Rng = new();
    public Action ExitRequested;

    readonly List<(string title, string text, double until)> _toasts = new();

    public void SetScene(Scene s)
    {
        Scene?.Leave();
        Scene = s;
        s.Enter();
    }

    public void Toast(string title, string text) => _toasts.Add((title, text, Now + 4));

    public void DrawToasts(Graphics g)
    {
        _toasts.RemoveAll(t => t.until < Now);
        float y = 96;
        foreach (var t in _toasts.Take(3))
        {
            Ui.Panel(g, new RectangleF(Ui.W / 2f - 190, y, 380, 46), Color.FromArgb(230, 30, 30, 50), Color.Gold);
            Ui.Star(g, Ui.W / 2f - 168, y + 23, 13, Color.Gold);
            Ui.Text(g, t.title, Ui.W / 2f, y + 14, 16, Color.Gold, center: true);
            Ui.Text(g, t.text, Ui.W / 2f, y + 33, 12, Color.White, center: true, bold: false);
            y += 52;
        }
    }

    /// <summary>Выдаёт достижение, если его ещё нет.</summary>
    public void Unlock(string code)
    {
        if (Autoplay || Player == null || !Player.Achievements.Add(code)) return;
        var def = Catalog.Achievements.FirstOrDefault(a => a.Code == code);
        if (def != null) Toast(def.Title, def.Description);
        Audio.Play(Sfx.PowerUp);
    }

    public void Dispose()
    {
        Camera?.Dispose();
        Audio?.Dispose();
    }
}
