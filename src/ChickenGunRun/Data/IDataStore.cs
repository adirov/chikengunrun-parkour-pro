namespace ChickenGunRun.Data;

public interface IDataStore
{
    /// <summary>true = MySQL, false = локальный файл.</summary>
    bool Online { get; }
    string Status { get; }

    /// <summary>Вход или регистрация. Возвращает null и текст ошибки при неверном пароле.</summary>
    Player Login(string name, string password, out string error);

    /// <summary>Сохраняет прогресс, статистику, скины и достижения игрока.</summary>
    void Save(Player p);

    void AddRecord(Player p, RecordRow r);

    /// <summary>Топ игроков по лучшему счёту. level: -1 = сумма лучших по всем уровням.</summary>
    List<RecordRow> Leaderboard(int level, int top = 10);
}

public static class Passwords
{
    public static string Hash(string name, string password)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(name.ToLowerInvariant() + ":" + password));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
