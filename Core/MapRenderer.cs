using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace TarkovMapTool.Core;

/// <summary>把地图按当前视口绘制到 Graphics 上，并根据缩放倍率选择最快的绘制路径。</summary>
public static class MapRenderer
{
    // WrapMode.TileFlipXY 避免缩放时边缘像素与透明区域互相渗透（边缘发黑/发虚）
    private static readonly ImageAttributes TileAttributes = CreateAttributes();

    private static ImageAttributes CreateAttributes()
    {
        var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        return attributes;
    }

    /// <param name="allowZoomSurface">
    /// 是否允许使用“与当前缩放完全一致的全图副本”做 1:1 拷贝。
    /// 浮窗跟随玩家时缩放固定，适合开启；滚轮连续缩放的预览窗口应关闭，
    /// 避免每个滚轮刻度都重建一次全图副本。
    /// </param>
    public static void DrawMap(Graphics g, MapImage image, MapViewport viewport, int viewWidth, int viewHeight,
        bool allowZoomSurface = true)
    {
        // 说明见 allowZoomSurface 参数文档

        if (viewWidth <= 0 || viewHeight <= 0) return;

        // 小倍率时使用精确缩放的全图副本做 1:1 像素拷贝：
        // GDI+ 的双线性缩放比 1:1 拷贝慢两个数量级（实测 4~15ms 对比 0.02ms/帧）。
        if (allowZoomSurface && viewport.Zoom <= 0.5)
        {
            Bitmap? surface = image.GetOrBuildZoomSurface(viewport.Zoom);
            if (surface != null && DrawZoomSurface(g, surface, viewport, viewWidth, viewHeight))
                return;
        }

        DrawFromLevels(g, image, viewport, viewWidth, viewHeight);
    }

    /// <summary>把与 zoom 一致的全图副本按 1:1 拷贝到窗口；返回 false 表示没有可绘制区域。</summary>
    private static bool DrawZoomSurface(Graphics g, Bitmap surface, MapViewport viewport, int viewWidth, int viewHeight)
    {
        double zoom = viewport.Zoom;
        // surface 坐标 = 图像坐标 * zoom；屏幕坐标 = 图像坐标 * zoom - Origin * zoom
        double left = viewport.OriginX * zoom;
        double top = viewport.OriginY * zoom;

        int leftPx = (int)Math.Floor(left);
        int topPx = (int)Math.Floor(top);
        int sourceLeft = Math.Max(0, leftPx);
        int sourceTop = Math.Max(0, topPx);
        int sourceRight = Math.Min(surface.Width, leftPx + viewWidth);
        int sourceBottom = Math.Min(surface.Height, topPx + viewHeight);
        if (sourceRight <= sourceLeft || sourceBottom <= sourceTop) return false;

        int width = sourceRight - sourceLeft;
        int height = sourceBottom - sourceTop;
        var destination = new Rectangle(sourceLeft - leftPx, sourceTop - topPx, width, height);

        InterpolationMode savedInterpolation = g.InterpolationMode;
        PixelOffsetMode savedPixelOffset = g.PixelOffsetMode;
        CompositingMode savedCompositing = g.CompositingMode;
        SmoothingMode savedSmoothing = g.SmoothingMode;
        try
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.SmoothingMode = SmoothingMode.None;
            g.DrawImage(surface, destination, sourceLeft, sourceTop, width, height, GraphicsUnit.Pixel);
        }
        finally
        {
            g.InterpolationMode = savedInterpolation;
            g.PixelOffsetMode = savedPixelOffset;
            g.CompositingMode = savedCompositing;
            g.SmoothingMode = savedSmoothing;
        }
        return true;
    }

    private static void DrawFromLevels(Graphics g, MapImage image, MapViewport viewport, int viewWidth, int viewHeight)
    {
        // 当前窗口可见的图像区域
        double visibleLeft = viewport.OriginX;
        double visibleTop = viewport.OriginY;
        double visibleRight = visibleLeft + viewWidth / viewport.Zoom;
        double visibleBottom = visibleTop + viewHeight / viewport.Zoom;

        double sourceLeft = Math.Max(0, visibleLeft);
        double sourceTop = Math.Max(0, visibleTop);
        double sourceRight = Math.Min(image.Width, visibleRight);
        double sourceBottom = Math.Min(image.Height, visibleBottom);
        if (sourceRight <= sourceLeft || sourceBottom <= sourceTop) return;

        int desiredLevel = MapViewport.DesiredLevelFor(viewport.Zoom);
        Bitmap bitmap = image.GetLevel(desiredLevel, out int actualLevel);
        double levelScale = 1 << actualLevel; // 每个档位像素代表多少个图像像素

        double destinationX = (sourceLeft - viewport.OriginX) * viewport.Zoom;
        double destinationY = (sourceTop - viewport.OriginY) * viewport.Zoom;
        double destinationWidth = (sourceRight - sourceLeft) * viewport.Zoom;
        double destinationHeight = (sourceBottom - sourceTop) * viewport.Zoom;
        var destination = new Rectangle(
            (int)Math.Round(destinationX),
            (int)Math.Round(destinationY),
            Math.Max(1, (int)Math.Round(destinationWidth)),
            Math.Max(1, (int)Math.Round(destinationHeight)));

        float sourceX = (float)(sourceLeft / levelScale);
        float sourceY = (float)(sourceTop / levelScale);
        float sourceWidth = (float)((sourceRight - sourceLeft) / levelScale);
        float sourceHeight = (float)((sourceBottom - sourceTop) / levelScale);

        InterpolationMode savedInterpolation = g.InterpolationMode;
        PixelOffsetMode savedPixelOffset = g.PixelOffsetMode;
        CompositingMode savedCompositing = g.CompositingMode;
        SmoothingMode savedSmoothing = g.SmoothingMode;
        try
        {
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.SmoothingMode = SmoothingMode.None;

            g.DrawImage(
                bitmap,
                destination,
                sourceX, sourceY, sourceWidth, sourceHeight,
                GraphicsUnit.Pixel,
                TileAttributes);
        }
        finally
        {
            g.InterpolationMode = savedInterpolation;
            g.PixelOffsetMode = savedPixelOffset;
            g.CompositingMode = savedCompositing;
            g.SmoothingMode = savedSmoothing;
        }
    }
}
