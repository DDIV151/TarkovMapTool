using System.Text.Json.Serialization;

namespace TarkovMapTool.Core;

/// <summary>一条已记录的校准点：地图像素坐标与游戏坐标的对应关系。</summary>
public sealed class CalibrationPointRecord
{
    public double ImageX { get; set; }
    public double ImageY { get; set; }
    public double GameX { get; set; }
    public double GameZ { get; set; }

    public CalibrationPointRecord Clone() => new()
    {
        ImageX = ImageX,
        ImageY = ImageY,
        GameX = GameX,
        GameZ = GameZ,
    };
}

/// <summary>单张地图的配置与校准数据。</summary>
public sealed class MapConfig
{
    public string MapName { get; set; } = "";
    public string FileName { get; set; } = "";

    // 仿射矩阵参数：gx = A*px + B*py + C, gz = D*px + E*py + F
    public double AffineA { get; set; }
    public double AffineB { get; set; }
    public double AffineC { get; set; }
    public double AffineD { get; set; }
    public double AffineE { get; set; }
    public double AffineF { get; set; }

    /// <summary>最近一次校准拟合的均方根误差（像素-游戏坐标误差折算后的 RMSE）。</summary>
    public double LastRmsError { get; set; }

    /// <summary>保存的校准点，重新打开程序后可继续查看和修正。</summary>
    public List<CalibrationPointRecord> CalibrationPoints { get; set; } = new();

    [JsonIgnore]
    public bool HasAffine =>
        Math.Abs(AffineA) > 1e-9 || Math.Abs(AffineB) > 1e-9 ||
        Math.Abs(AffineD) > 1e-9 || Math.Abs(AffineE) > 1e-9;

    [JsonIgnore]
    public AffineTransform Affine => AffineTransform.FromMapConfig(this);
}

/// <summary>应用的全部持久化配置。旧版本分散在 user.config 与 mapconfig.json 中。</summary>
public sealed class AppConfig
{
    public int SchemaVersion { get; set; } = ConfigStore.CurrentSchemaVersion;

    public string ScreenshotPath { get; set; } = "";
    public string ScreenshotHotkey { get; set; } = "";
    public string ZoomInHotkey { get; set; } = "";
    public string ZoomOutHotkey { get; set; } = "";

    public int MapWindowX { get; set; } = 100;
    public int MapWindowY { get; set; } = 100;
    public int MapWindowWidth { get; set; } = 150;
    public int MapWindowHeight { get; set; } = 150;

    public string SelectedMap { get; set; } = "海关";

    public List<MapConfig> Maps { get; set; } = new();
}
