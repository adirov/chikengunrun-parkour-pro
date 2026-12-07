namespace ChickenGunRun.Core;

/// <summary>Команда проекта. Показывается в интро и на экране «Авторы».</summary>
public static class Team
{
    public static readonly (string Name, string Role, Color Color)[] Members =
    {
        ("Адиров Эмильхан", "ГЛАВНЫЙ РАЗРАБОТЧИК", Color.FromArgb(255, 80, 80)),
        ("Еремин Константин", "РАЗРАБОТЧИК / МУЗЫКАЛЬНОЕ СОПРОВОЖДЕНИЕ", Color.FromArgb(0, 200, 255)),
        ("Серик Анель", "ДИЗАЙНЕР / КРЕАТИВЩИК", Color.FromArgb(255, 110, 220)),
        ("Азаматулы Бернар", "ТЕСТИРОВЩИК", Color.FromArgb(120, 230, 80)),
    };
}
