using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace TarkovMapTool.Core;

/// <summary>旧版 mapconfig.json 的条目格式（1.x）。</summary>
public sealed class LegacyMapConfig
{
    public string? MapName { get; set; }
    public string? FileName { get; set; }
    public double AffineA { get; set; }
    public double AffineB { get; set; }
    public double AffineC { get; set; }
    public double AffineD { get; set; }
    public double AffineE { get; set; }
    public double AffineF { get; set; }
}

/// <summary>旧版 calibration_points.json 的条目格式。</summary>
public sealed class LegacyCalibrationPoint
{
    public string? MapName { get; set; }
    public double ImageX { get; set; }
    public double ImageY { get; set; }
    public double GameX { get; set; }
    public double GameZ { get; set; }
}

/// <summary>旧版 Properties.Settings（user.config）中与本程序相关的字段。</summary>
public sealed class LegacyUserSettings
{
    public int? MapWindowX { get; set; }
    public int? MapWindowY { get; set; }
    public int? MapWindowWidth { get; set; }
    public int? MapWindowHeight { get; set; }
    public string? ScreenshotPath { get; set; }
    public string? ScreenshotHotkey { get; set; }
    public string? ZoomInHotkey { get; set; }
    public string? ZoomOutHotkey { get; set; }
}

/// <summary>尽力读取旧版本的数据，用于首次启动时无损迁移。</summary>
public static class LegacyMigration
{
    public static List<LegacyMapConfig>? TryReadMapConfig(string directory)
    {
        string path = Path.Combine(directory, "mapconfig.json");
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<List<LegacyMapConfig>>(
                File.ReadAllText(path), ConfigStore.JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static List<LegacyCalibrationPoint>? TryReadCalibrationPoints(string directory)
    {
        string path = Path.Combine(directory, "calibration_points.json");
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<List<LegacyCalibrationPoint>>(
                File.ReadAllText(path), ConfigStore.JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static LegacyUserSettings? TryReadUserSettings()
    {
        try
        {
            string root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "TarkovMapTool");
            if (!Directory.Exists(root)) return null;

            FileInfo? newest = Directory
                .EnumerateFiles(root, "user.config", SearchOption.AllDirectories)
                .Select(p => new FileInfo(p))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();
            if (newest == null) return null;

            XDocument doc = XDocument.Load(newest.FullName);
            var values = doc.Descendants("setting")
                .Where(e => e.Attribute("name") != null)
                .GroupBy(e => e.Attribute("name")!.Value)
                .ToDictionary(g => g.Key, g => g.First().Element("value")?.Value ?? "");

            var settings = new LegacyUserSettings();

            if (TryGetInt(values, "MapWindowX", out int x)) settings.MapWindowX = x;
            if (TryGetInt(values, "MapWindowY", out int y)) settings.MapWindowY = y;
            if (TryGetInt(values, "MapWindowWidth", out int w)) settings.MapWindowWidth = w;
            if (TryGetInt(values, "MapWindowHeight", out int h)) settings.MapWindowHeight = h;

            if (values.TryGetValue("ScreenshotPath", out var screenshotPath) && !string.IsNullOrWhiteSpace(screenshotPath))
                settings.ScreenshotPath = screenshotPath;
            if (values.TryGetValue("ScreenshotHotkey", out var screenshotHotkey) && !string.IsNullOrWhiteSpace(screenshotHotkey))
                settings.ScreenshotHotkey = screenshotHotkey;
            if (values.TryGetValue("ZoomInHotkey", out var zoomInHotkey) && !string.IsNullOrWhiteSpace(zoomInHotkey))
                settings.ZoomInHotkey = zoomInHotkey;
            if (values.TryGetValue("ZoomOutHotkey", out var zoomOutHotkey) && !string.IsNullOrWhiteSpace(zoomOutHotkey))
                settings.ZoomOutHotkey = zoomOutHotkey;

            bool any = settings.MapWindowX != null || settings.MapWindowY != null ||
                       settings.MapWindowWidth != null || settings.MapWindowHeight != null ||
                       settings.ScreenshotPath != null || settings.ScreenshotHotkey != null ||
                       settings.ZoomInHotkey != null || settings.ZoomOutHotkey != null;
            return any ? settings : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool TryGetInt(Dictionary<string, string> values, string key, out int value)
    {
        value = 0;
        return values.TryGetValue(key, out var text) &&
               int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
