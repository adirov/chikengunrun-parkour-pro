namespace ChickenGunRun.Core;

/// <summary>Все жесты, которые игра умеет распознавать.</summary>
public enum Gesture
{
    None = 0,
    Victory,     // ✌  прыжок
    Snap,        // 🫰 выстрел вверх (орёл / НЛО)
    Rock,        // 🤘 дальний прыжок через бездну
    Point,       // ☝  выстрел вперёд (лиса / пришелец)
    Fist,        // 👊 рывок-удар
    ThumbDown,   // 👎 подкат
    Ok,          // 👌 подобрать бонус
    Heart,       // 🫶 мега-базука (двумя руками)
    Shaka,       // 🤙 паркур-сальто
    Middle       // 🖕 пасхалка
}

public sealed record GestureInfo(Gesture Gesture, string Emoji, string Name, string Action, Keys Key, Color Color);

public static class Gestures
{
    public static readonly GestureInfo[] All =
    {
        new(Gesture.Victory,   "✌",  "ВИКТОРИЯ", "Прыжок",          Keys.D1, Color.FromArgb(0, 200, 255)),
        new(Gesture.Snap,      "🫰", "ЩЕЛЧОК",   "Выстрел вверх",   Keys.D2, Color.FromArgb(255, 80, 200)),
        new(Gesture.Rock,      "🤘", "РОК",      "Дальний прыжок",  Keys.D3, Color.FromArgb(170, 90, 255)),
        new(Gesture.Point,     "☝",  "ПАЛЕЦ",    "Выстрел вперёд",  Keys.D4, Color.FromArgb(255, 60, 60)),
        new(Gesture.Fist,      "👊", "КУЛАК",    "Рывок-удар",      Keys.D5, Color.FromArgb(255, 150, 0)),
        new(Gesture.ThumbDown, "👎", "ДИЗЛАЙК",  "Подкат",          Keys.D6, Color.FromArgb(120, 220, 60)),
        new(Gesture.Ok,        "👌", "ОКЕЙ",     "Взять бонус",     Keys.D7, Color.FromArgb(255, 215, 0)),
        new(Gesture.Heart,     "🫶", "СЕРДЦЕ",   "Мега-базука",     Keys.D8, Color.FromArgb(255, 40, 120)),
        new(Gesture.Shaka,     "🤙", "ШАКА",     "Сальто",          Keys.D9, Color.FromArgb(0, 230, 160)),
        new(Gesture.Middle,    "🖕", "СЕКРЕТ",   "???",             Keys.M,  Color.FromArgb(90, 90, 90)),
    };

    /// <summary>Жесты, которые калибруются и встречаются в игре (без пасхалки).</summary>
    public static IEnumerable<GestureInfo> Playable => All.Where(g => g.Gesture != Gesture.Middle);

    public static GestureInfo Info(Gesture g) => All.FirstOrDefault(x => x.Gesture == g);

    public static Gesture FromKey(Keys k) => All.FirstOrDefault(x => x.Key == k || x.Key == k - (Keys.NumPad1 - Keys.D1))?.Gesture ?? Gesture.None;
}
