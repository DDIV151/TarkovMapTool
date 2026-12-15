using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TarkovMapTool.Core;

/// <summary>
/// 统一管理全部持久化数据：设置、地图列表、校准矩阵与校准点。
/// 文件位于 %APPDATA%\TarkovMapTool\config.json，原子写入并保留上一份备份。
/// </summary>
public sealed class ConfigStore
{
    public const int CurrentSchemaVersion = 2;
    private const string BackupSuffix = ".bak";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly (string MapName, string FileName)[] DefaultMaps =
    {
        ("中心区", "Center.png"),
        ("塔科夫街区", "Streets.png"),
        ("海岸线", "Shoreline.png"),
        ("立交桥", "Interchange.png"),
        ("森林", "Woods.png"),
        ("灯塔", "Lighthouse.png"),
        ("储备站", "Reserve.png"),
        ("海关", "Customs.png"),
        ("工厂", "Factory.png"),
        ("实验室", "Labs.png"),
        ("迷宫", "Labyrinth.png"),
        ("码头", "Docks.png"),
    };

    private readonly string _legacyDirectory;

    public AppConfig Config { get; private set; }
    public string ConfigFilePath { get; }
    public string? LoadWarning { get; private set; }
    public string? LastSaveError { get; private set; }

    /// <summary>配置被保存/修改后触发；事件始终在调用 Save 的线程上触发。</summary>
    public event Action? ConfigChanged;

    public ConfigStore(string? directory = null, string? legacyDirectory = null)
    {
        string dir = directory ?? ChooseWritableDirectory();
        _legacyDirectory = legacyDirectory ?? AppContext.BaseDirectory;
        ConfigFilePath = Path.Combine(dir, "config.json");
        Config = new AppConfig();
        Load();
    }

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TarkovMapTool");

    /// <summary>
    /// 优先使用 %APPDATA%\TarkovMapTool；若该目录不可写（受限环境/安全软件拦截），
    /// 依次回退到 &lt;exe&gt;\data 与 %LOCALAPPDATA%\TarkovMapTool。
    /// </summary>
    private static string ChooseWritableDirectory()
    {
        string appData = DefaultDirectory;
        if (IsDirectoryWritable(appData)) return appData;

        string exeData = Path.Combine(AppContext.BaseDirectory, "data");
        if (IsDirectoryWritable(exeData)) return exeData;

        string local = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TarkovMapTool");
        if (IsDirectoryWritable(local)) return local;

        return appData;
    }

    private static bool IsDirectoryWritable(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            string probe = Path.Combine(directory, ".write-test-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "x");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string MapImagePath(MapConfig map) =>
        Path.Combine(AppContext.BaseDirectory, "maps", map.FileName);

    public static IReadOnlyList<(string MapName, string FileName)> DefaultMapList => DefaultMaps;

    public MapConfig? FindMap(string mapName) =>
        Config.Maps.FirstOrDefault(m => m.MapName == mapName);

    /// <summary>保存配置：先写临时文件再替换，写入前把旧文件复制为 .bak。</summary>
    public bool TrySave(out string? error)
    {
        error = null;
        try
        {
            string? dir = Path.GetDirectoryName(ConfigFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(ConfigFilePath))
                File.Copy(ConfigFilePath, ConfigFilePath + BackupSuffix, overwrite: true);

            string tmp = ConfigFilePath + ".tmp";
            string json = JsonSerializer.Serialize(Config, JsonOptions);
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, ConfigFilePath, overwrite: true);

            LastSaveError = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            LastSaveError = ex.Message;
            return false;
        }
    }

    public void Save()
    {
        TrySave(out _);
        ConfigChanged?.Invoke();
    }

    public bool UpdateCalibration(string mapName, double affA, double affB, double affC,
        double affD, double affE, double affF, double rmsError,
        IReadOnlyList<CalibrationPointRecord>? points = null)
    {
        MapConfig? item = FindMap(mapName);
        if (item == null) return false;

        item.AffineA = affA;
        item.AffineB = affB;
        item.AffineC = affC;
        item.AffineD = affD;
        item.AffineE = affE;
        item.AffineF = affF;
        item.LastRmsError = rmsError;
        if (points != null)
            item.CalibrationPoints = points.Select(p => p.Clone()).ToList();

        Save();
        return true;
    }

    public void SetCalibrationPoints(string mapName, IEnumerable<CalibrationPointRecord> points)
    {
        MapConfig? item = FindMap(mapName);
        if (item == null) return;
        item.CalibrationPoints = points.Select(p => p.Clone()).ToList();
        Save();
    }

    // ---------- 加载与迁移 ----------

    private void Load()
    {
        var warnings = new List<string>();
        AppConfig? loaded = null;
        bool shouldPersist = false;

        if (File.Exists(ConfigFilePath))
        {
            if (TryReadConfig(ConfigFilePath, out loaded))
            {
            }
            else
            {
                string backup = BackupCorruptConfig();
                warnings.Add($"配置文件损坏，已另存为 {Path.GetFileName(backup)}");
                if (TryReadConfig(ConfigFilePath + BackupSuffix, out loaded))
                    warnings.Add("已从备份配置恢复。");
            }
        }
        else
        {
            loaded = MigrateLegacy();
            shouldPersist = true;
        }

        Config = Normalize(loaded, ref shouldPersist);
        if (shouldPersist) TrySave(out _);
        LoadWarning = warnings.Count == 0 ? null : string.Join(" ", warnings);
    }

    private static bool TryReadConfig(string path, out AppConfig? config)
    {
        config = null;
        try
        {
            if (!File.Exists(path)) return false;
            config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), JsonOptions);
            return config != null;
        }
        catch
        {
            config = null;
            return false;
        }
    }

    private string BackupCorruptConfig()
    {
        string backup = Path.Combine(
            Path.GetDirectoryName(ConfigFilePath) ?? ".",
            $"config.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        try
        {
            File.Copy(ConfigFilePath, backup, overwrite: true);
        }
        catch
        {
            // 备份失败不影响后续从默认配置启动
        }
        return backup;
    }

    private AppConfig Normalize(AppConfig? source, ref bool changed)
    {
        AppConfig cfg = source ?? new AppConfig();
        if (cfg.SchemaVersion != CurrentSchemaVersion) changed = true;
        cfg.SchemaVersion = CurrentSchemaVersion;
        cfg.ScreenshotPath ??= "";
        cfg.ScreenshotHotkey ??= "";
        cfg.ZoomInHotkey ??= "";
        cfg.ZoomOutHotkey ??= "";
        cfg.SelectedMap ??= "海关";
        cfg.Maps ??= new List<MapConfig>();

        // 去掉空条目，保证点列表非空
        cfg.Maps.RemoveAll(m => m == null);
        foreach (MapConfig map in cfg.Maps)
        {
            map.MapName ??= "";
            map.FileName ??= "";
            map.CalibrationPoints ??= new List<CalibrationPointRecord>();
            map.CalibrationPoints.RemoveAll(p => p == null);
        }

        // 补齐默认地图，并修正为空的文件名
        foreach (var (name, fileName) in DefaultMaps)
        {
            MapConfig? existing = cfg.Maps.FirstOrDefault(m => m.MapName == name);
            if (existing == null)
            {
                cfg.Maps.Add(new MapConfig { MapName = name, FileName = fileName });
                changed = true;
            }
            else if (string.IsNullOrWhiteSpace(existing.FileName))
            {
                existing.FileName = fileName;
                changed = true;
            }
        }

        cfg.Maps.RemoveAll(m => string.IsNullOrWhiteSpace(m.MapName));
        if (!cfg.Maps.Any(m => m.MapName == cfg.SelectedMap))
            cfg.SelectedMap = "海关";

        return cfg;
    }

    private AppConfig? MigrateLegacy()
    {
        AppConfig cfg = new();
        bool found = false;

        List<LegacyMapConfig>? legacyMaps = LegacyMigration.TryReadMapConfig(_legacyDirectory);
        if (legacyMaps != null)
        {
            found = true;
            foreach (LegacyMapConfig lm in legacyMaps)
            {
                if (string.IsNullOrWhiteSpace(lm.MapName)) continue;
                cfg.Maps.Add(new MapConfig
                {
                    MapName = lm.MapName!,
                    FileName = lm.FileName ?? "",
                    AffineA = lm.AffineA,
                    AffineB = lm.AffineB,
                    AffineC = lm.AffineC,
                    AffineD = lm.AffineD,
                    AffineE = lm.AffineE,
                    AffineF = lm.AffineF,
                });
            }
        }

        List<LegacyCalibrationPoint>? legacyPoints = LegacyMigration.TryReadCalibrationPoints(_legacyDirectory);
        if (legacyPoints != null)
        {
            found = true;
            foreach (LegacyCalibrationPoint lp in legacyPoints)
            {
                if (string.IsNullOrWhiteSpace(lp.MapName)) continue;
                MapConfig? map = cfg.Maps.FirstOrDefault(m => m.MapName == lp.MapName);
                if (map == null)
                {
                    map = new MapConfig { MapName = lp.MapName! };
                    cfg.Maps.Add(map);
                }
                map.CalibrationPoints.Add(new CalibrationPointRecord
                {
                    ImageX = lp.ImageX,
                    ImageY = lp.ImageY,
                    GameX = lp.GameX,
                    GameZ = lp.GameZ,
                });
            }
        }

        LegacyUserSettings? legacySettings = LegacyMigration.TryReadUserSettings();
        if (legacySettings != null)
        {
            found = true;
            if (legacySettings.MapWindowX is int x) cfg.MapWindowX = x;
            if (legacySettings.MapWindowY is int y) cfg.MapWindowY = y;
            if (legacySettings.MapWindowWidth is int w && w > 0) cfg.MapWindowWidth = w;
            if (legacySettings.MapWindowHeight is int h && h > 0) cfg.MapWindowHeight = h;
            if (legacySettings.ScreenshotPath != null) cfg.ScreenshotPath = legacySettings.ScreenshotPath;
            if (legacySettings.ScreenshotHotkey != null) cfg.ScreenshotHotkey = legacySettings.ScreenshotHotkey;
            if (legacySettings.ZoomInHotkey != null) cfg.ZoomInHotkey = legacySettings.ZoomInHotkey;
            if (legacySettings.ZoomOutHotkey != null) cfg.ZoomOutHotkey = legacySettings.ZoomOutHotkey;
        }

        return found ? cfg : null;
    }
}
