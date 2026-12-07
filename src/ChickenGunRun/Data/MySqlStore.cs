using MySqlConnector;

namespace ChickenGunRun.Data;

/// <summary>Хранилище в MySQL: игроки, прогресс, рекорды, статистика, достижения, скины.</summary>
public sealed class MySqlStore : IDataStore
{
    readonly string _cs;
    public bool Online => true;
    public string Status => "MySQL подключён";

    public MySqlStore(string connectionString)
    {
        var b = new MySqlConnectionStringBuilder(connectionString) { ConnectionTimeout = 3 };
        _cs = b.ConnectionString;
        using var c = Open(); // проверка соединения, бросит исключение если базы нет
        using var cmd = new MySqlCommand("SELECT COUNT(*) FROM players", c);
        cmd.ExecuteScalar();
    }

    /// <summary>Пробует MySQL, при любой ошибке возвращает локальное хранилище.</summary>
    public static IDataStore Create(string connectionString)
    {
        try { return new MySqlStore(connectionString); }
        catch (Exception ex) { return new LocalStore(ex.Message.Split('\n')[0]); }
    }

    MySqlConnection Open()
    {
        var c = new MySqlConnection(_cs);
        c.Open();
        return c;
    }

    static int Exec(MySqlConnection c, MySqlTransaction tx, string sql, params (string, object)[] ps)
    {
        using var cmd = new MySqlCommand(sql, c, tx);
        foreach (var (n, v) in ps) cmd.Parameters.AddWithValue(n, v);
        return cmd.ExecuteNonQuery();
    }

    public Player Login(string name, string password, out string error)
    {
        error = null;
        string hash = Passwords.Hash(name, password);
        using var c = Open();
        var p = new Player { Name = name, PasswordHash = hash };

        using (var cmd = new MySqlCommand("SELECT id, name, password_hash FROM players WHERE name=@n", c))
        {
            cmd.Parameters.AddWithValue("@n", name);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                if (r.GetString(2) != hash) { error = "Неверный пароль"; return null; }
                p.Id = r.GetInt32(0); p.Name = r.GetString(1);
            }
        }

        if (p.Id == 0)
        {
            using var tx = c.BeginTransaction();
            using (var ins = new MySqlCommand("INSERT INTO players (name, password_hash) VALUES (@n, @h)", c, tx))
            {
                ins.Parameters.AddWithValue("@n", name);
                ins.Parameters.AddWithValue("@h", hash);
                ins.ExecuteNonQuery();
                p.Id = (int)ins.LastInsertedId;
            }
            Exec(c, tx, "INSERT INTO progress (player_id) VALUES (@id)", ("@id", p.Id));
            Exec(c, tx, "INSERT INTO player_stats (player_id) VALUES (@id)", ("@id", p.Id));
            Exec(c, tx, "INSERT INTO player_skins (player_id, code) VALUES (@id,'chicken_classic'),(@id,'bazooka_classic')", ("@id", p.Id));
            tx.Commit();
            return p;
        }

        using (var cmd = new MySqlCommand("SELECT max_level, coins, chicken_skin, bazooka_skin FROM progress WHERE player_id=@id", c))
        {
            cmd.Parameters.AddWithValue("@id", p.Id);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                p.MaxLevel = r.GetInt32(0); p.Coins = r.GetInt32(1);
                p.ChickenSkin = r.GetString(2); p.BazookaSkin = r.GetString(3);
            }
        }
        using (var cmd = new MySqlCommand("SELECT deaths, foxes_killed, eagles_killed, aliens_killed, asteroids_smashed, bosses_killed, total_score, play_time_sec, best_combo FROM player_stats WHERE player_id=@id", c))
        {
            cmd.Parameters.AddWithValue("@id", p.Id);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                p.Deaths = r.GetInt32(0); p.FoxesKilled = r.GetInt32(1); p.EaglesKilled = r.GetInt32(2);
                p.AliensKilled = r.GetInt32(3); p.AsteroidsSmashed = r.GetInt32(4); p.BossesKilled = r.GetInt32(5);
                p.TotalScore = r.GetInt64(6); p.PlayTimeSec = r.GetInt32(7); p.BestCombo = r.GetInt32(8);
            }
        }
        using (var cmd = new MySqlCommand("SELECT gesture, attempts, hits, perfects FROM gesture_stats WHERE player_id=@id", c))
        {
            cmd.Parameters.AddWithValue("@id", p.Id);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                p.GestureStats[r.GetString(0)] = new GestureStat { Attempts = r.GetInt32(1), Hits = r.GetInt32(2), Perfects = r.GetInt32(3) };
        }
        using (var cmd = new MySqlCommand("SELECT code FROM player_achievements WHERE player_id=@id", c))
        {
            cmd.Parameters.AddWithValue("@id", p.Id);
            using var r = cmd.ExecuteReader();
            while (r.Read()) p.Achievements.Add(r.GetString(0));
        }
        using (var cmd = new MySqlCommand("SELECT code FROM player_skins WHERE player_id=@id", c))
        {
            cmd.Parameters.AddWithValue("@id", p.Id);
            using var r = cmd.ExecuteReader();
            while (r.Read()) p.OwnedSkins.Add(r.GetString(0));
        }
        return p;
    }

    public void Save(Player p)
    {
        try
        {
            using var c = Open();
            using var tx = c.BeginTransaction();
            Exec(c, tx, "UPDATE progress SET max_level=@m, coins=@c, chicken_skin=@cs, bazooka_skin=@bs WHERE player_id=@id",
                ("@m", p.MaxLevel), ("@c", p.Coins), ("@cs", p.ChickenSkin), ("@bs", p.BazookaSkin), ("@id", p.Id));
            Exec(c, tx, @"UPDATE player_stats SET deaths=@d, foxes_killed=@f, eagles_killed=@e, aliens_killed=@a,
                          asteroids_smashed=@as, bosses_killed=@b, total_score=@ts, play_time_sec=@pt, best_combo=@bc WHERE player_id=@id",
                ("@d", p.Deaths), ("@f", p.FoxesKilled), ("@e", p.EaglesKilled), ("@a", p.AliensKilled), ("@as", p.AsteroidsSmashed),
                ("@b", p.BossesKilled), ("@ts", p.TotalScore), ("@pt", p.PlayTimeSec), ("@bc", p.BestCombo), ("@id", p.Id));
            foreach (var (g, s) in p.GestureStats)
                Exec(c, tx, @"INSERT INTO gesture_stats (player_id, gesture, attempts, hits, perfects) VALUES (@id,@g,@a,@h,@p)
                              ON DUPLICATE KEY UPDATE attempts=@a, hits=@h, perfects=@p",
                    ("@id", p.Id), ("@g", g), ("@a", s.Attempts), ("@h", s.Hits), ("@p", s.Perfects));
            foreach (var code in p.Achievements)
                Exec(c, tx, "INSERT IGNORE INTO player_achievements (player_id, code) VALUES (@id,@c)", ("@id", p.Id), ("@c", code));
            foreach (var code in p.OwnedSkins)
                Exec(c, tx, "INSERT IGNORE INTO player_skins (player_id, code) VALUES (@id,@c)", ("@id", p.Id), ("@c", code));
            tx.Commit();
        }
        catch (MySqlException) { /* сеть пропала во время игры: не роняем игру */ }
    }

    public void AddRecord(Player p, RecordRow r)
    {
        try
        {
            using var c = Open();
            Exec(c, null, "INSERT INTO records (player_id, level, score, max_combo, accuracy) VALUES (@id,@l,@s,@m,@a)",
                ("@id", p.Id), ("@l", r.Level), ("@s", r.Score), ("@m", r.MaxCombo), ("@a", Math.Round(r.Accuracy, 2)));
        }
        catch (MySqlException) { }
    }

    public List<RecordRow> Leaderboard(int level, int top = 10)
    {
        var list = new List<RecordRow>();
        try
        {
            using var c = Open();
            string sql = level >= 0
                ? "SELECT name, level, best_score, best_combo FROM leaderboard WHERE level=@l ORDER BY best_score DESC LIMIT @t"
                : "SELECT name, MAX(level), SUM(best_score), MAX(best_combo) FROM leaderboard GROUP BY name ORDER BY SUM(best_score) DESC LIMIT @t";
            using var cmd = new MySqlCommand(sql, c);
            cmd.Parameters.AddWithValue("@l", level);
            cmd.Parameters.AddWithValue("@t", top);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new RecordRow { Name = r.GetString(0), Level = r.GetInt32(1), Score = Convert.ToInt32(r.GetValue(2)), MaxCombo = r.GetInt32(3) });
        }
        catch (MySqlException) { }
        return list;
    }
}
