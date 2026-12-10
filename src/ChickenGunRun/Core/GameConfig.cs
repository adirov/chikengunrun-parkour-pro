using System.Text.Json;

namespace ChickenGunRun.Core;

/// <summary>Настройки из config.json рядом с exe.</summary>
public sealed class GameConfig
{
    public string MySqlConnectionString { get; set; } = "Server=localhost;Port=3306;Database=chickengunrun;Uid=root;Pwd=;";
    public int CameraIndex { get; set; } = 0;
    public int CameraWidth { get; set; } = 320;
    public int CameraHeight { get; set; } = 240;
    /// <summary>Сколько кадров в секунду обрабатывать (меньше = легче для ноутбука).</summary>
    public int VisionFps { get; set; } = 30;
    /// <summary>
    /// Как искать руки: "auto" = нейросеть (скелет руки), а если ноутбук её не тянет, лёгкий режим;
    /// "neuro" = всегда нейросеть; "light" = всегда лёгкий режим по цвету кожи.
    /// </summary>
    public string VisionMode { get; set; } = "auto";
    /// <summary>Задержка камеры в мс, вычитается при оценке попадания в такт.</summary>
    public int InputLatencyMs { get; set; } = 120;
    /// <summary>Громкость сирены 0..1000.</summary>
    public int SirenVolume { get; set; } = 1000;
    public int MusicVolume { get; set; } = 800;
    public bool StartInKeyboardMode { get; set; } = false;
    public bool Fullscreen { get; set; } = false;
    /// <summary>Показывать кровь (можно выключить для защиты перед преподами).</summary>
    public bool Blood { get; set; } = true;
    /// <summary>Сглаживание картинки. Выключи на очень слабом ноутбуке, если мало FPS.</summary>
    public bool Antialias { get; set; } = true;
    /// <summary>Сколько кадров в секунду рисует игра (не камера).</summary>
    public int TargetFps { get; set; } = 100;
    /// <summary>Если ноутбук не успевает за TargetFps, игра сама выключает сглаживание фигур.</summary>
    public bool AutoQuality { get; set; } = true;

    public static string BaseDir => AppContext.BaseDirectory;
    static string FilePath => Path.Combine(BaseDir, "config.json");

    public static GameConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<GameConfig>(File.ReadAllText(FilePath), Json.Options) ?? new GameConfig();
        }
        catch { /* битый конфиг: используем значения по умолчанию */ }
        return new GameConfig();
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json.Options)); } catch { }
    }
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
}
