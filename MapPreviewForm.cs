using System.Drawing.Drawing2D;
using TarkovMapTool.Core;

namespace TarkovMapTool;

/// <summary>
/// 独立地图预览窗口：滚轮缩放、拖动平移、悬停显示游戏坐标、绘制校准点并支持校准选点。
/// </summary>
public sealed class MapPreviewForm : Form
{
    private static readonly Font InfoFont = new("Microsoft YaHei UI", 9f);
    private static readonly StringFormat CenteredFormat = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center,
    };

    private readonly ConfigStore _store;
    private readonly MapImageCache _imageCache;
    private readonly MapViewport _viewport = new();
    private readonly List<CalibrationPointRecord> _calibPoints = new();

    private string _currentMap;
    private MapImage? _mapImage;
    private MapConfig? _config;
    private string? _loadedPath;
    private CancellationTokenSource? _loadCts;
    private int _loadGeneration;
    private bool _loadingImage;
    private bool _fitPending = true;

    private bool _calibrationMode;
    private Action<PointF>? _onCalibrationClick;

    private bool _panning;
    private bool _panMoved;
    private Point _panStart;
    private Point _panLast;

    private bool _hasMouse;
    private double _mouseImageX, _mouseImageY;

    public event Action? CalibrationCancelled;

    public MapPreviewForm(ConfigStore store, MapImageCache imageCache, string mapName)
    {
        _store = store;
        _imageCache = imageCache;
        _currentMap = mapName;
        _config = store.FindMap(mapName);

        Text = $"地图预览 - {mapName}";
        Size = new Size(880, 640);
        MinimumSize = new Size(400, 300);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(16, 18, 22);
        KeyPreview = true;

        SetStyle(ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw, true);

        Paint += OnPaint;
        MouseDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseUp += OnMouseUp;
        MouseWheel += OnMouseWheel;
        MouseLeave += (_, _) => { _hasMouse = false; Invalidate(); };
        KeyDown += OnKeyDown;
        Load += (_, _) => RefreshConfig();
        FormClosed += OnFormClosed;

        _store.ConfigChanged += OnStoreConfigChanged;
    }

    // ---------- 公共接口 ----------

    public void SetMap(string mapName)
    {
        if (_currentMap == mapName) return;
        _currentMap = mapName;
        Text = $"地图预览 - {mapName}";
        _fitPending = true;
        _config = _store.FindMap(mapName);
        _ = LoadImageAsync(_config == null ? null : ConfigStore.MapImagePath(_config));
    }

    public void SetCalibrationPoints(IReadOnlyList<CalibrationPointRecord>? points)
    {
        _calibPoints.Clear();
        if (points != null)
        {
            foreach (CalibrationPointRecord p in points) _calibPoints.Add(p);
        }
        Invalidate();
    }

    public void EnterCalibrationMode(Action<PointF> callback)
    {
        _calibrationMode = true;
        _onCalibrationClick = callback;
        Cursor = Cursors.Cross;
        Invalidate();
    }

    public void ExitCalibrationMode()
    {
        _calibrationMode = false;
        _onCalibrationClick = null;
        Cursor = Cursors.Default;
        Invalidate();
    }

    // ---------- 配置与图片加载 ----------

    private void OnStoreConfigChanged()
    {
        if (IsDisposed) return;
        if (IsHandleCreated && InvokeRequired)
        {
            try { BeginInvoke(new Action(() => { if (!IsDisposed) RefreshConfig(); })); }
            catch (InvalidOperationException) { }
        }
        else if (IsHandleCreated)
        {
            RefreshConfig();
        }
    }

    private void RefreshConfig()
    {
        if (IsDisposed) return;
        _config = _store.FindMap(_currentMap);
        string? newPath = _config == null ? null : ConfigStore.MapImagePath(_config);
        if (!string.Equals(newPath, _loadedPath, StringComparison.OrdinalIgnoreCase))
        {
            _ = LoadImageAsync(newPath);
        }
        else
        {
            Invalidate();
        }
    }

    private async Task LoadImageAsync(string? path)
    {
        int generation = ++_loadGeneration;
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
        DetachImage();
        _loadedPath = path;
        _loadingImage = !string.IsNullOrEmpty(path);
        Invalidate();

        if (string.IsNullOrEmpty(path)) return;

        var cts = new CancellationTokenSource();
        _loadCts = cts;
        try
        {
            MapImage? image = await _imageCache.GetAsync(path, cts.Token);
            if (IsDisposed || generation != _loadGeneration || cts.IsCancellationRequested) return;

            _mapImage = image;
            _loadingImage = false;
            if (image != null && _fitPending) FitImage();
            Invalidate();
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            if (generation == _loadGeneration)
            {
                _loadingImage = false;
                Invalidate();
            }
        }
    }

    private void DetachImage()
    {
        _mapImage = null;
        _loadingImage = false;
    }

    private void FitImage()
    {
        if (_mapImage == null) return;
        _viewport.Fit(ClientSize.Width, ClientSize.Height, _mapImage.Width, _mapImage.Height, 8);
        _fitPending = false;
    }

    private void OnFormClosed(object? sender, FormClosedEventArgs e)
    {
        _store.ConfigChanged -= OnStoreConfigChanged;
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        DetachImage();
    }

    // ---------- 输入 ----------

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        _panning = true;
        _panMoved = false;
        _panStart = e.Location;
        _panLast = e.Location;
        Cursor = Cursors.Hand;
    }

    private void OnMouseMove(object? sender, MouseEventArgs e)
    {
        (double imageX, double imageY) = _viewport.ScreenToImage(e.X, e.Y);
        _mouseImageX = imageX;
        _mouseImageY = imageY;
        _hasMouse = true;

        if (_panning)
        {
            if (Math.Abs(e.X - _panStart.X) > 2 || Math.Abs(e.Y - _panStart.Y) > 2)
                _panMoved = true;

            if (_panMoved)
            {
                _viewport.PanByScreen(e.X - _panLast.X, e.Y - _panLast.Y);
                _panLast = e.Location;
            }
        }

        // 鼠标移动时需要刷新坐标读数与视图
        Invalidate();
    }

    private void OnMouseUp(object? sender, MouseEventArgs e)
    {
        _panning = false;
        Cursor = _calibrationMode ? Cursors.Cross : Cursors.Default;

        if (_calibrationMode && e.Button == MouseButtons.Left && !_panMoved && _mapImage != null)
        {
            var (imageX, imageY) = _viewport.ScreenToImage(e.X, e.Y);
            _onCalibrationClick?.Invoke(new PointF((float)imageX, (float)imageY));
        }
    }

    private void OnMouseWheel(object? sender, MouseEventArgs e)
    {
        if (_mapImage == null) return;
        double factor = e.Delta > 0 ? 1.1 : 1 / 1.1;
        _viewport.ZoomAt(factor, e.X, e.Y);
        Invalidate();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Escape when _calibrationMode:
                ExitCalibrationMode();
                CalibrationCancelled?.Invoke();
                e.Handled = true;
                break;
            case Keys.F:
            case Keys.Home:
                FitImage();
                Invalidate();
                e.Handled = true;
                break;
            case Keys.Add:
            case Keys.Oemplus:
                _viewport.ZoomAt(1.2, ClientSize.Width / 2.0, ClientSize.Height / 2.0);
                Invalidate();
                e.Handled = true;
                break;
            case Keys.Subtract:
            case Keys.OemMinus:
                _viewport.ZoomAt(1 / 1.2, ClientSize.Width / 2.0, ClientSize.Height / 2.0);
                Invalidate();
                e.Handled = true;
                break;
            case Keys.Left: PanByKey(60, 0); e.Handled = true; break;
            case Keys.Right: PanByKey(-60, 0); e.Handled = true; break;
            case Keys.Up: PanByKey(0, 60); e.Handled = true; break;
            case Keys.Down: PanByKey(0, -60); e.Handled = true; break;
        }
    }

    private void PanByKey(float deltaX, float deltaY)
    {
        if (_mapImage == null) return;
        _viewport.PanByScreen(deltaX, deltaY);
        Invalidate();
    }

    // ---------- 绘制 ----------

    private void OnPaint(object? sender, PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        if (_mapImage == null)
        {
            g.Clear(BackColor);
            string message = _loadingImage
                ? "正在加载地图..."
                : _loadedPath == null
                    ? $"未配置地图：{_currentMap}"
                    : $"缺少地图图片：{Path.GetFileName(_loadedPath)}";
            using var titleBrush = new SolidBrush(Color.FromArgb(255, 230, 232, 238));
            using var subtitleBrush = new SolidBrush(Color.FromArgb(255, 150, 158, 172));
            var bounds = new RectangleF(0, ClientSize.Height / 2f - 40, ClientSize.Width, 80);
            g.DrawString(message, InfoFont, titleBrush, bounds, CenteredFormat);
            bounds.Y += 26;
            using var smallFont = new Font("Microsoft YaHei UI", 8.5f);
            g.DrawString("请将图片放入程序目录的 maps 文件夹", smallFont, subtitleBrush, bounds, CenteredFormat);
            return;
        }

        if (_fitPending && ClientSize.Width > 0 && ClientSize.Height > 0)
            FitImage();

        // 预览窗口经常用滚轮连续缩放，关闭全图副本缓存，避免每个刻度重建全图
        MapRenderer.DrawMap(g, _mapImage, _viewport, ClientSize.Width, ClientSize.Height,
            allowZoomSurface: false);
        DrawCalibrationPoints(g);

        // 左上角信息面板
        string mouseLine;
        if (_hasMouse)
        {
            mouseLine = $"缩放 {_viewport.Zoom * 100:F0}%   像素({_mouseImageX:F0}, {_mouseImageY:F0})";
            if (_config != null && _config.HasAffine)
            {
                var (gx, gz) = _config.Affine.ToGame(_mouseImageX, _mouseImageY);
                mouseLine += $"   游戏({gx:F2}, {gz:F2})";
            }
            else
            {
                mouseLine += "   游戏(未校准)";
            }
        }
        else
        {
            mouseLine = $"缩放 {_viewport.Zoom * 100:F0}%";
        }

        string helpLine = _calibrationMode
            ? "校准模式：左键点击标记位置 · 拖动平移 · 滚轮缩放 · Esc 取消"
            : "左键/右键拖动平移 · 滚轮缩放 · F 适应窗口 · 方向键平移";

        DrawInfoPanel(g, $"{_currentMap}   {mouseLine}", helpLine);
    }

    private void DrawCalibrationPoints(Graphics g)
    {
        if (_calibPoints.Count == 0) return;

        using var brush = new SolidBrush(Color.FromArgb(255, 90, 200, 130));
        using var outline = new Pen(Color.Black, 1.5f);
        using var textBrush = new SolidBrush(Color.White);
        using var textBack = new SolidBrush(Color.FromArgb(180, 0, 0, 0));

        for (int i = 0; i < _calibPoints.Count; i++)
        {
            CalibrationPointRecord point = _calibPoints[i];
            PointF screen = _viewport.ImageToScreen(point.ImageX, point.ImageY);
            if (screen.X < -20 || screen.Y < -20 || screen.X > ClientSize.Width + 20 || screen.Y > ClientSize.Height + 20)
                continue;

            g.FillEllipse(brush, screen.X - 5, screen.Y - 5, 10, 10);
            g.DrawEllipse(outline, screen.X - 5, screen.Y - 5, 10, 10);

            string label = (i + 1).ToString();
            SizeF size = g.MeasureString(label, InfoFont);
            g.FillRectangle(textBack, screen.X + 7, screen.Y - 14, size.Width, size.Height);
            g.DrawString(label, InfoFont, textBrush, screen.X + 7, screen.Y - 14);
        }
    }

    private void DrawInfoPanel(Graphics g, string line1, string line2)
    {
        SizeF size1 = g.MeasureString(line1, InfoFont);
        SizeF size2 = g.MeasureString(line2, InfoFont);
        float width = Math.Max(size1.Width, size2.Width) + 16;
        float height = size1.Height + size2.Height + 14;

        using var background = new SolidBrush(Color.FromArgb(180, 12, 14, 18));
        using var foreground = new SolidBrush(Color.FromArgb(255, 236, 238, 244));
        using var muted = new SolidBrush(Color.FromArgb(255, 170, 178, 192));
        g.FillRectangle(background, 8, 8, width, height);
        g.DrawString(line1, InfoFont, foreground, 16, 12);
        g.DrawString(line2, InfoFont, muted, 16, 12 + size1.Height + 2);
    }
}
