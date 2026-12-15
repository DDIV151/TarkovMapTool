using System.Globalization;
using System.Text.RegularExpressions;

namespace TarkovMapTool.Core;

/// <summary>从截图文件名解析出的一次玩家状态。</summary>
public readonly record struct PlayerSnapshot(double X, double Z, double Yaw);

/// <summary>解析塔科夫截图文件名中的坐标与四元数朝向。只读取文件名，不读取图片内容。</summary>
public static partial class ScreenshotParser
{
    // 形如：2026-10-16[17-52]_-186.91, 15.89, -16.22_-0.05623, -0.57061, 0.04001, -0.81832_12.12 (0).png
    [GeneratedRegex(@"\[\d{2}-\d{2}\]_(-?\d+(?:\.\d+)?), (-?\d+(?:\.\d+)?), (-?\d+(?:\.\d+)?)_(-?\d+(?:\.\d+)?), (-?\d+(?:\.\d+)?), (-?\d+(?:\.\d+)?), (-?\d+(?:\.\d+)?)_",
        RegexOptions.CultureInvariant)]
    private static partial Regex FileNameRegex();

    public static bool TryParseFile(string filePath, out PlayerSnapshot snapshot) =>
        TryParseFileName(Path.GetFileNameWithoutExtension(filePath), out snapshot);

    public static bool TryParseFileName(string? fileNameWithoutExtension, out PlayerSnapshot snapshot)
    {
        snapshot = default;
        if (string.IsNullOrEmpty(fileNameWithoutExtension)) return false;

        Match match = FileNameRegex().Match(fileNameWithoutExtension);
        if (!match.Success) return false;

        if (!TryFloat(match.Groups[1].Value, out double x) ||
            !TryFloat(match.Groups[3].Value, out double z) ||
            !TryFloat(match.Groups[4].Value, out double qx) ||
            !TryFloat(match.Groups[5].Value, out double qy) ||
            !TryFloat(match.Groups[6].Value, out double qz) ||
            !TryFloat(match.Groups[7].Value, out double qw))
        {
            return false;
        }

        double yaw = Math.Atan2(2 * (qw * qy + qx * qz), 1 - 2 * (qy * qy + qx * qx));
        snapshot = new PlayerSnapshot(x, z, yaw);
        return true;
    }

    private static bool TryFloat(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        !double.IsNaN(value) && !double.IsInfinity(value);
}
