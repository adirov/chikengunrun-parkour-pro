using System.Text.Json;
using ChickenGunRun.Core;

namespace ChickenGunRun.Data;

/// <summary>Запасное хранилище в файле local_save.json, если MySQL недоступен.</summary>
public sealed class LocalStore : IDataStore
{
    sealed class SaveFile
    {
        public List<Player> Players { get; set; } = new();
        public List<RecordRow> Records { get; set; } = new();
    }

    readonly string _path = Path.Combine(GameConfig.BaseDir, "local_save.json");
    readonly SaveFile _data;

    public bool Online => false;
    public string Status { get; }

    public LocalStore(string reason)
    {
        Status = "MySQL недоступен, сохранение в файл (" + reason + ")";
        try { _data = File.Exists(_path) ? JsonSerializer.Deserialize<SaveFile>(File.ReadAllText(_path), Json.Options) : null; }
        catch { _data = null; }
        _data ??= new SaveFile();
    }

    void Flush()
    {
        try { File.WriteAllText(_path, JsonSerializer.Serialize(_data, Json.Options)); } catch { }
    }

    public Player Login(string name, string password, out string error)
    {
        error = null;
        string hash = Passwords.Hash(name, password);
        var p = _data.Players.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (p == null)
        {
            p = new Player { Id = _data.Players.Count + 1, Name = name, PasswordHash = hash };
            _data.Players.Add(p);
            Flush();
        }
        else if (p.PasswordHash != hash) { error = "Неверный пароль"; return null; }
        return p;
    }

    public void Save(Player p) => Flush();

    public void AddRecord(Player p, RecordRow r)
    {
        r.Name = p.Name;
        _data.Records.Add(r);
        Flush();
    }

    public List<RecordRow> Leaderboard(int level, int top = 10)
    {
        var best = _data.Records.GroupBy(r => (r.Name, r.Level))
            .Select(g => g.OrderByDescending(r => r.Score).First());
        if (level >= 0)
            return best.Where(r => r.Level == level).OrderByDescending(r => r.Score).Take(top).ToList();
        return best.GroupBy(r => r.Name)
            .Select(g => new RecordRow { Name = g.Key, Level = g.Max(r => r.Level), Score = g.Sum(r => r.Score), MaxCombo = g.Max(r => r.MaxCombo), Accuracy = g.Average(r => r.Accuracy) })
            .OrderByDescending(r => r.Score).Take(top).ToList();
    }
}
