using System.Drawing;

namespace TarkovMapTool.Core;

/// <summary>
/// 图像坐标与屏幕坐标之间的换算：屏幕坐标 = (图像坐标 - Origin) * Zoom。
/// 浮窗、预览窗、校准模式共用同一套实现。
/// </summary>
public sealed class MapViewport
{
    public const double MinZoom = 0.05;
    public const double MaxZoom = 5.0;

    /// <summary>屏幕像素 / 图像像素。</summary>
    public double Zoom { get; private set; } = 0.3;

    /// <summary>屏幕左上角对应的图像坐标。</summary>
    public double OriginX { get; private set; }
    public double OriginY { get; private set; }

    public void SetZoom(double zoom) => Zoom = Math.Clamp(zoom, MinZoom, MaxZoom);

    public PointF ImageToScreen(double imageX, double imageY) =>
        new((float)((imageX - OriginX) * Zoom), (float)((imageY - OriginY) * Zoom));

    public (double X, double Y) ScreenToImage(double screenX, double screenY) =>
        (OriginX + screenX / Zoom, OriginY + screenY / Zoom);

    /// <summary>以屏幕上的某个点为锚点缩放。</summary>
    public void ZoomAt(double factor, double screenX, double screenY)
    {
        double oldZoom = Zoom;
        double newZoom = Math.Clamp(oldZoom * factor, MinZoom, MaxZoom);
        if (Math.Abs(newZoom - oldZoom) < 1e-12) return;

        double imageX = OriginX + screenX / oldZoom;
        double imageY = OriginY + screenY / oldZoom;
        Zoom = newZoom;
        OriginX = imageX - screenX / newZoom;
        OriginY = imageY - screenY / newZoom;
    }

    /// <summary>拖动屏幕内容（像素增量）。</summary>
    public void PanByScreen(double deltaX, double deltaY)
    {
        OriginX -= deltaX / Zoom;
        OriginY -= deltaY / Zoom;
    }

    /// <summary>把指定图像坐标放在窗口中心。</summary>
    public void CenterOn(double imageX, double imageY, int viewWidth, int viewHeight)
    {
        OriginX = imageX - viewWidth / 2.0 / Zoom;
        OriginY = imageY - viewHeight / 2.0 / Zoom;
    }

    /// <summary>把整张图缩放到窗口内并居中。</summary>
    public void Fit(int viewWidth, int viewHeight, int imageWidth, int imageHeight, double padding = 0)
    {
        if (viewWidth <= 0 || viewHeight <= 0 || imageWidth <= 0 || imageHeight <= 0) return;

        double availableWidth = Math.Max(1, viewWidth - padding * 2);
        double availableHeight = Math.Max(1, viewHeight - padding * 2);
        Zoom = Math.Clamp(
            Math.Min(availableWidth / imageWidth, availableHeight / imageHeight),
            MinZoom, MaxZoom);
        OriginX = (imageWidth - viewWidth / Zoom) / 2.0;
        OriginY = (imageHeight - viewHeight / Zoom) / 2.0;
    }

    /// <summary>根据缩放倍率选择缩放档位：保证档位位图的像素密度不低于屏幕显示密度。</summary>
    public static int DesiredLevelFor(double zoom)
    {
        if (zoom <= 0) return MapImage.MaxLevel;
        int level = (int)Math.Floor(Math.Log2(1.0 / zoom));
        return Math.Clamp(level, 0, MapImage.MaxLevel);
    }
}
