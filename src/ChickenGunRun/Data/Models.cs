using ChickenGunRun.Core;

namespace ChickenGunRun.Data;

public sealed class GestureStat
{
    public int Attempts { get; set; }
    public int Hits { get; set; }
    public int Perfects { get; set; }
    public double Accuracy => Attempts == 0 ? 0 : Hits * 100.0 / Attempts;
}

public sealed class Player
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public int MaxLevel { get; set; } = 1;
    public int Coins { get; set; }
    public string ChickenSkin { get; set; } = "chicken_classic";
    public string BazookaSkin { get; set; } = "bazooka_classic";
    public HashSet<string> OwnedSkins { get; set; } = new() { "chicken_classic", "bazooka_classic" };
    public HashSet<string> Achievements { get; set; } = new();
    public Dictionary<string, GestureStat> GestureStats { get; set; } = new();

    public int Deaths { get; set; }
    public int FoxesKilled { get; set; }
    public int EaglesKilled { get; set; }
    public int AliensKilled { get; set; }
    public int AsteroidsSmashed { get; set; }
    public int BossesKilled { get; set; }
    public long TotalScore { get; set; }
    public int PlayTimeSec { get; set; }
    public int BestCombo { get; set; }

    public GestureStat Stat(Gesture g)
    {
        if (!GestureStats.TryGetValue(g.ToString(), out var s)) GestureStats[g.ToString()] = s = new GestureStat();
        return s;
    }
}

public sealed class RecordRow
{
    public string Name { get; set; }
    public int Level { get; set; }
    public int Score { get; set; }
    public int MaxCombo { get; set; }
    public double Accuracy { get; set; }
    public DateTime PlayedAt { get; set; } = DateTime.Now;
}

public sealed record AchievementDef(string Code, string Title, string Description);
public sealed record SkinDef(string Code, bool IsChicken, string Title, int Price, Color Main, Color Accent);

public static class Catalog
{
    public static readonly AchievementDef[] Achievements =
    {
        new("first_blood", "Первая кровь", "Взорви первого врага"),
        new("eagles_100", "Гроза орлов", "Убей 100 орлов"),
        new("foxes_100", "Лисья шуба", "Убей 100 лис"),
        new("aliens_50", "Люди в чёрном", "Убей 50 пришельцев"),
        new("no_miss", "Снайпер", "Пройди уровень без единого промаха"),
        new("all_perfect", "Метроном", "Пройди уровень только на PERFECT"),
        new("deaths_50", "Курица-гриль", "Умри 50 раз"),
        new("combo_50", "Комбо-машина", "Набери комбо 50"),
        new("rage", "В ярости", "Войди в режим ярости"),
        new("boss_farmer", "Прощай, комбайн", "Победи фермера на 5 уровне"),
        new("boss_ufo", "День независимости", "Победи НЛО-матку на 10 уровне"),
        new("space", "Курица в космосе", "Доберись до 6 уровня"),
        new("endless_100", "Бесконечность не предел", "Продержись 100 жестов в бесконечном режиме"),
        new("rich", "Золотые яйца", "Накопи 1000 монет"),
        new("easter_egg", "Невоспитанный цыплёнок", "Найди секретный жест"),
    };

    public static readonly SkinDef[] Skins =
    {
        new("chicken_classic", true, "Классика", 0, Color.FromArgb(255, 236, 130), Color.FromArgb(230, 60, 50)),
        new("chicken_gold", true, "Золотой", 300, Color.FromArgb(255, 200, 30), Color.FromArgb(255, 120, 0)),
        new("chicken_ninja", true, "Ниндзя", 500, Color.FromArgb(50, 50, 60), Color.FromArgb(200, 30, 30)),
        new("chicken_zombie", true, "Зомби", 700, Color.FromArgb(140, 190, 110), Color.FromArgb(110, 40, 130)),
        new("chicken_rainbow", true, "Радужный", 1200, Color.FromArgb(255, 120, 220), Color.FromArgb(60, 220, 255)),
        new("bazooka_classic", false, "Армейская", 0, Color.FromArgb(70, 100, 60), Color.FromArgb(40, 50, 40)),
        new("bazooka_gold", false, "Золотая", 400, Color.FromArgb(240, 190, 40), Color.FromArgb(160, 110, 10)),
        new("bazooka_pink", false, "Розовая", 400, Color.FromArgb(255, 110, 180), Color.FromArgb(180, 40, 110)),
        new("bazooka_plasma", false, "Плазменная", 1000, Color.FromArgb(60, 230, 255), Color.FromArgb(120, 60, 255)),
    };

    public static SkinDef Skin(string code) => Skins.FirstOrDefault(s => s.Code == code) ?? Skins[0];
}
