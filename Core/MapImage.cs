using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace TarkovMapTool.Core;

/// <summary>
/// 解码后的地图图片，以及按 1/2、1/4、1/8、1/16 逐级缩小的高质量副本。
/// 绘制时按当前缩放选择“分辨率刚好够用”的档位，避免每帧从数百万像素的原图重采样。
/// 档位在发布给界面之前由后台线程一次性构建完成，避免绘制线程与构建线程同时使用同一 GDI+ 位图。
/// </summary>
public sealed class MapImage : IDisposable
{
    /// <summary>最多生成 1/16 的缩放档位，覆盖 0.05 以上的缩放倍率。</summary>
    public const int MaxLevel = 4;

    private readonly MemoryStream _encodedStream;
    private readonly Bitmap _baseBitmap;
    private readonly Bitmap?[] _levels;
    private int _builtLevels;
    private int _building;
    private int _disposed;

    // 与当前缩放倍率完全一致的全图副本（仅对较小缩放倍率使用），用于 1:1 blit
    private Bitmap? _zoomSurface;
    private double _zoomSurfaceZoom;

    public string FilePath { get; }
    public int Width => _baseBitmap.Width;
    public int Height => _baseBitmap.Height;
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    private MapImage(string filePath, MemoryStream encodedStream, Bitmap bitmap)
    {
        FilePath = filePath;
        _encodedStream = encodedStream;
        _baseBitmap = bitmap;
        _levels = new Bitmap?[MaxLevel + 1];
        _levels[0] = bitmap;
    }

    /// <summary>读取图片到内存并解码，不锁定源文件。</summary>
    public static MapImage? TryLoad(string filePath)
    {
        MemoryStream? stream = null;
        try
        {
            if (!File.Exists(filePath)) return null;
            byte[] bytes = File.ReadAllBytes(filePath);
            stream = new MemoryStream(bytes, writable: false);
            // 用内存流解码：Bitmap 内部会保留该流，因此由 MapImage 统一持有并释放
            var bitmap = new Bitmap(stream);
            var image = new MapImage(filePath, stream, bitmap);
            stream = null;
            return image;
        }
        catch
        {
            stream?.Dispose();
            return null;
        }
    }

    /// <summary>
    /// 逐级生成缩放档位（1/2、1/4、1/8、1/16）。只应在后台线程调用一次，
    /// 调用完成后返回的图像才可以交给 UI 线程绘制。
    /// </summary>
    public void BuildLevels(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _building, 1) != 0) return;
        try
        {
            for (int k = 1; k <= MaxLevel; k++)
            {
                if (cancellationToken.IsCancellationRequested || IsDisposed) return;

                Bitmap? previous = _levels[k - 1];
                if (previous == null) return;

                int width = Math.Max(1, previous.Width / 2);
                int height = Math.Max(1, previous.Height / 2);
                if (width < 64 && height < 64) return;

                Bitmap? level = null;
                try
                {
                    level = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(level))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.DrawImage(previous, new Rectangle(0, 0, width, height));
                    }
                }
                catch
                {
                    level?.Dispose();
                    return;
                }

                if (IsDisposed || cancellationToken.IsCancellationRequested)
                {
                    level.Dispose();
                    return;
                }

                _levels[k] = level;
                Interlocked.Exchange(ref _builtLevels, k);
            }
        }
        finally
        {
            Volatile.Write(ref _building, 0);
        }
    }

    /// <summary>
    /// 取不超过所需档位且已经构建好的最优位图。
    /// actualLevel 为实际使用的缩小级别（原始图像像素 = 档位像素 * 2^actualLevel）。
    /// </summary>
    public Bitmap GetLevel(int desiredLevel, out int actualLevel)
    {
        int built = Volatile.Read(ref _builtLevels);
        actualLevel = Math.Min(Math.Clamp(desiredLevel, 0, MaxLevel), built);
        return _levels[actualLevel] ?? _baseBitmap;
    }

    /// <summary>
    /// 返回整张地图按指定 zoom 缩放后的副本，用于 1:1 像素拷贝。
    /// 只在缩放倍率较小时（≤ 0.5）使用，避免额外占用与原始图像相当的内存。
    /// 必须在 UI 线程调用（构建耗时一次性完成，之后每帧只需拷贝可见区域）。
    /// </summary>
    public Bitmap? GetOrBuildZoomSurface(double zoom)
    {
        zoom = Math.Clamp(Math.Round(zoom, 4), MapViewport.MinZoom, MapViewport.MaxZoom);
        if (_zoomSurface != null && Math.Abs(_zoomSurfaceZoom - zoom) < 1e-6)
            return _zoomSurface;

        _zoomSurface?.Dispose();
        _zoomSurface = null;

        int targetWidth = Math.Max(1, (int)Math.Round(Width * zoom));
        int targetHeight = Math.Max(1, (int)Math.Round(Height * zoom));
        int desiredLevel = MapViewport.DesiredLevelFor(zoom);
        Bitmap source = GetLevel(desiredLevel, out _);

        Bitmap? surface = null;
        try
        {
            surface = new Bitmap(targetWidth, targetHeight, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(surface))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(source, new Rectangle(0, 0, targetWidth, targetHeight));
            }
        }
        catch
        {
            surface?.Dispose();
            return null;
        }

        _zoomSurface = surface;
        _zoomSurfaceZoom = zoom;
        return surface;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        _zoomSurface?.Dispose();
        _zoomSurface = null;

        for (int k = MaxLevel; k >= 1; k--)
        {
            Bitmap? level = _levels[k];
            _levels[k] = null;
            level?.Dispose();
        }
        _baseBitmap.Dispose();
        _encodedStream.Dispose();
    }
}
