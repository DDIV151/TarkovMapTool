using System.Drawing.Drawing2D;
using TarkovMapTool.Core;

namespace TarkovMapTool;

/// <summary>
/// 无边框置顶地图浮窗。
/// 定位模式：视口始终跟随玩家并在地图上绘制朝向箭头；
/// 校准模式：右键拖动平移、滚轮缩放、左键选点；锁定时浮窗不可拖动/缩放，右键菜单仍可操作。
/// </summary>
public sealed class MapOverlayForm : Form
{
    private const double DefaultZoom = 0.3;
    private const double ZoomStep = 1.2;
    private const int ResizeHandleSize = 22;

    private static readonly Brush ArrowBrush = new SolidBrush(Color.FromArgb(255, 236, 200, 40));
    private static readonly Pen ArrowPen = new Pen(Color.FromArgb(230, 0, 0, 0), 2f);
    private static readonly Font HintFont = new Font("Microsoft YaHei UI", 9f);
    private static readonly StringFormat CenteredFormat = new StringFormat
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center,
    };

    private readonly ConfigStore _store;
    private readonly MapImageCache _imageCache;
    private readonly MapViewport _normalViewport = new();
    private readonly MapViewport _calibrationViewport = new();
    private readonly List<CalibrationPointRecord> _calibPoints = new();

    private string _currentMap;
    private MapImage? _mapImage;
    private MapConfig? _config;
    private string? _loadedPath;
    private CancellationTokenSource? _loadCts;
    private int _loadGeneration;
    private bool _loadingImage;

    private bool _hasPosition;
    private double _playerX, _playerZ, _playerYaw;

    private bool _locked = true;
    private bool _draggingWindow;
    private bool _resizingWindow;
    private Point _dragStartScreen;
    private Point _windowStartLocation;
    private Point _resizeStartScreen;
    private Size _resizeStartSize;

    private bool _calibrationMode;
    private Action<PointF>? _onCalibrationClick;
    private Point? _panLast;

    public string CurrentMap => _currentMap;
    public bool IsLocked => _locked;

    /// <summary>锁定状态变化（true = 已锁定）。可能来自右键菜单。</summary>
    public event Action<bool>? LockChanged;

    /// <summary>校准模式被 Esc 取消。</summary>
    public event Action? CalibrationCancelled;

    public MapOverlayForm(ConfigStore store, MapImageCache imageCache, string map)
    {
        _store = store;
        _imageCache = imageCache;
        _currentMap = map;
        _normalViewport.SetZoom(DefaultZoom);

        FormBorderStyle = FormBorderStyle.None;
        TopMost = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(16, 18, 22);
        MinimumSize = new Size(120, 120);
        KeyPreview = true;

        SetStyle(ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw, true);

        Paint += OnPaint;
        Load += (_, _) => RefreshConfig();
        MouseDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseUp += OnMouseUp;
        MouseClick += OnMouseClick;
        MouseWheel += OnMouseWheel;
        KeyDown += OnKeyDown;

        _store.ConfigChanged += OnStoreConfigChanged;
    }

    // ---------- 公共接口 ----------

    public void SetMap(string mapName)
    {
        if (_currentMap == mapName) return;
        _currentMap = mapName;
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

    public void UpdatePosition(double x, double z, double yaw)
    {
        double normalizedYaw = yaw + Math.PI;
        if (normalizedYaw > Math.PI) normalizedYaw -= 2 * Math.PI;
        else if (normalizedYaw < -Math.PI) normalizedYaw += 2 * Math.PI;

        if (_hasPosition &&
            Math.Abs(x - _playerX) < 1e-6 &&
            Math.Abs(z - _playerZ) < 1e-6 &&
            Math.Abs(normalizedYaw - _playerYaw) < 1e-6)
        {
            return;
        }

        _playerX = x;
        _playerZ = z;
        _playerYaw = normalizedYaw;
        _hasPosition = true;
        Invalidate();
    }

    public void SetLocked(bool locked)
    {
        if (_locked == locked) return;
        _locked = locked;
        if (!_calibrationMode) Cursor = locked ? Cursors.Default : Cursors.SizeAll;
        Invalidate();
        LockChanged?.Invoke(locked);
    }

    public void ZoomIn() => ZoomBy(ZoomStep);
    public void ZoomOut() => ZoomBy(1 / ZoomStep);

    public void ResetZoom()
    {
        if (_calibrationMode && _mapImage != null)
            _calibrationViewport.Fit(ClientSize.Width, ClientSize.Height, _mapImage.Width, _mapImage.Height, 8);
        else
            _normalViewport.SetZoom(DefaultZoom);
        Invalidate();
    }

    public void EnterCalibrationMode(Action<PointF> onClick)
    {
        _calibrationMode = true;
        _onCalibrationClick = onClick;
        _panLast = null;
        if (_mapImage != null && ClientSize.Width > 0 && ClientSize.Height > 0)
            _calibrationViewport.Fit(ClientSize.Width, ClientSize.Height, _mapImage.Width, _mapImage.Height, 8);
        Cursor = Cursors.Cross;
        Invalidate();
    }

    public void ExitCalibrationMode()
    {
        _calibrationMode = false;
        _onCalibrationClick = null;
        _panLast = null;
        Cursor = _locked ? Cursors.Default : Cursors.SizeAll;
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

    // ---------- 输入 ----------

    private void ZoomBy(double factor)
    {
        if (_calibrationMode)
            _calibrationViewport.ZoomAt(factor, ClientSize.Width / 2.0, ClientSize.Height / 2.0);
        else
            _normalViewport.ZoomAt(factor, ClientSize.Width / 2.0, ClientSize.Height / 2.0);
        Invalidate();
    }

    private bool IsInResizeCorner(Point p) =>
        p.X >= ClientSize.Width - ResizeHandleSize && p.Y >= ClientSize.Height - ResizeHandleSize;

    private void OnMouseDown(object? sender, MouseEventArgs e)
    {
        if (_calibrationMode)
        {
            if (e.Button == MouseButtons.Right)
            {
                _panLast = e.Location;
                Cursor = Cursors.Hand;
            }
            return;
        }

        if (_locked || e.Button != MouseButtons.Left) return;

        if (IsInResizeCorner(e.Location))
        {
            _resizingWindow = true;
            _resizeStartScreen = Cursor.Position;
            _resizeStartSize = Size;
        }
        else
        {
            _draggingWindow = true;
            _dragStartScreen = Cursor.Position;
            _windowStartLocation = Location;
        }
    }

    private void OnMouseMove(object? sender, MouseEventArgs e)
    {
        if (_calibrationMode)
        {
            if (_panLast.HasValue && e.Button == MouseButtons.Right)
            {
                float deltaX = e.X - _panLast.Value.X;
                float deltaY = e.Y - _panLast.Value.Y;
                _calibrationViewport.PanByScreen(deltaX, deltaY);
                _panLast = e.Location;
                Invalidate();
            }
            return;
        }

        if (_locked) return;

        if (_draggingWindow)
        {
            Point screen = Cursor.Position;
            Location = new Point(
                _windowStartLocation.X + screen.X - _dragStartScreen.X,
                _windowStartLocation.Y + screen.Y - _dragStartScreen.Y);
            return;
        }

        if (_resizingWindow)
        {
            Point screen = Cursor.Position;
            Size = new Size(
                Math.Max(MinimumSize.Width, _resizeStartSize.Width + screen.X - _resizeStartScreen.X),
                Math.Max(MinimumSize.Height, _resizeStartSize.Height + screen.Y - _resizeStartScreen.Y));
            return;
        }

        Cursor = IsInResizeCorner(e.Location) ? Cursors.SizeNWSE : Cursors.SizeAll;
    }

    private void OnMouseUp(object? sender, MouseEventArgs e)
    {
        if (_calibrationMode)
        {
            if (e.Button == MouseButtons.Right)
            {
                _panLast = null;
                Cursor = Cursors.Cross;
            }
            return;
        }

        if (e.Button == MouseButtons.Right)
        {
            ShowContextMenu(e.Location);
            return;
        }

        _draggingWindow = false;
        _resizingWindow = false;
        Cursor = _locked ? Cursors.Default : (IsInResizeCorner(e.Location) ? Cursors.SizeNWSE : Cursors.SizeAll);
    }

    private void OnMouseClick(object? sender, MouseEventArgs e)
    {
        if (!_calibrationMode || e.Button != MouseButtons.Left || _mapImage == null) return;
        var (imageX, imageY) = _calibrationViewport.ScreenToImage(e.X, e.Y);
        _onCalibrationClick?.Invoke(new PointF((float)imageX, (float)imageY));
    }

    private void OnMouseWheel(object? sender, MouseEventArgs e)
    {
        if (!_calibrationMode) return;
        double factor = e.Delta > 0 ? 1.1 : 1 / 1.1;
        _calibrationViewport.ZoomAt(factor, e.X, e.Y);
        Invalidate();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_calibrationMode && e.KeyCode == Keys.Escape)
        {
            ExitCalibrationMode();
            CalibrationCancelled?.Invoke();
            e.Handled = true;
        }
    }

    private void ShowContextMenu(Point location)
    {
        var menu = new ContextMenuStrip { BackColor = Color.FromArgb(34, 37, 45), ForeColor = Color.FromArgb(230, 232, 238) };
        var lockItem = new ToolStripMenuItem(_locked ? "解锁并移动浮窗" : "锁定浮窗") { Checked = _locked };
        lockItem.Click += (_, _) => SetLocked(!_locked);
        menu.Items.Add(lockItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("放大", null, (_, _) => ZoomIn());
        menu.Items.Add("缩小", null, (_, _) => ZoomOut());
        menu.Items.Add("重置缩放", null, (_, _) => ResetZoom());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("关闭浮窗", null, (_, _) => Close());

        menu.Closed += (_, _) =>
        {
            if (!IsHandleCreated) return;
            try { BeginInvoke(new Action(() => menu.Dispose())); }
            catch (InvalidOperationException) { }
        };
        menu.Show(this, location);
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
            if (_loadingImage)
            {
                DrawCenteredText(g, "正在加载地图...", _currentMap);
            }
            else
            {
                string message = _loadedPath == null
                    ? $"未配置地图：{_currentMap}"
                    : $"缺少地图图片：{Path.GetFileName(_loadedPath)}";
                DrawCenteredText(g, message, "请将图片放入程序目录的 maps 文件夹");
            }
            return;
        }

        if (_calibrationMode)
        {
            MapRenderer.DrawMap(g, _mapImage, _calibrationViewport, ClientSize.Width, ClientSize.Height,
                allowZoomSurface: false);
            DrawCalibrationPoints(g, _calibrationViewport);
            DrawHint(g, "校准模式：左键点击标记 · 右键拖动平移 · 滚轮缩放 · Esc 取消");
            return;
        }

        if (TryGetPlayerImagePosition(out double imageX, out double imageY))
        {
            _normalViewport.CenterOn(imageX, imageY, ClientSize.Width, ClientSize.Height);
            MapRenderer.DrawMap(g, _mapImage, _normalViewport, ClientSize.Width, ClientSize.Height);
            PointF playerScreen = _normalViewport.ImageToScreen(imageX, imageY);
            DrawPlayerArrow(g, playerScreen.X, playerScreen.Y, _normalViewport.Zoom);
        }
        else
        {
            var fit = new MapViewport();
            fit.Fit(ClientSize.Width, ClientSize.Height, _mapImage.Width, _mapImage.Height);
            MapRenderer.DrawMap(g, _mapImage, fit, ClientSize.Width, ClientSize.Height);
            string hint = _config == null
                ? "未配置地图"
                : (_config.HasAffine ? "等待定位..." : "未校准：请在主界面完成校准");
            DrawHint(g, $"{_currentMap} · {hint}");
        }

        if (!_locked)
        {
            DrawHint(g, "已解锁：拖动移动 · 右下角缩放 · 右键菜单锁定", top: false);
        }
    }

    private bool TryGetPlayerImagePosition(out double imageX, out double imageY)
    {
        imageX = 0;
        imageY = 0;
        if (!_hasPosition || _config == null) return false;
        AffineTransform affine = _config.Affine;
        if (!affine.HasValue) return false;
        if (!affine.TryGetInverse(out AffineTransform inverse)) return false;
        (imageX, imageY) = inverse.ToGame(_playerX, _playerZ);
        return true;
    }

    private void DrawPlayerArrow(Graphics g, float screenX, float screenY, double zoom)
    {
        float arrowLength = Math.Max(14f, 28f * (float)zoom);
        float arrowWidth = Math.Max(5f, 10f * (float)zoom);

        double yaw = _playerYaw;
        float tipX = screenX + arrowLength * (float)Math.Sin(yaw);
        float tipY = screenY - arrowLength * (float)Math.Cos(yaw);

        double perpendicular = yaw + Math.PI / 2;
        float wing1X = screenX + arrowWidth * (float)Math.Sin(perpendicular);
        float wing1Y = screenY - arrowWidth * (float)Math.Cos(perpendicular);
        float wing2X = screenX - arrowWidth * (float)Math.Sin(perpendicular);
        float wing2Y = screenY + arrowWidth * (float)Math.Cos(perpendicular);

        PointF[] triangle =
        {
            new(tipX, tipY),
            new(wing1X, wing1Y),
            new(wing2X, wing2Y),
        };
        g.FillPolygon(ArrowBrush, triangle);
        g.DrawPolygon(ArrowPen, triangle);
    }

    private void DrawCalibrationPoints(Graphics g, MapViewport viewport)
    {
        if (_calibPoints.Count == 0) return;

        using var brush = new SolidBrush(Color.FromArgb(255, 90, 200, 130));
        using var outline = new Pen(Color.Black, 1.5f);
        using var textBrush = new SolidBrush(Color.White);
        using var textBack = new SolidBrush(Color.FromArgb(180, 0, 0, 0));

        for (int i = 0; i < _calibPoints.Count; i++)
        {
            CalibrationPointRecord point = _calibPoints[i];
            PointF screen = viewport.ImageToScreen(point.ImageX, point.ImageY);
            if (screen.X < -20 || screen.Y < -20 || screen.X > ClientSize.Width + 20 || screen.Y > ClientSize.Height + 20)
                continue;

            g.FillEllipse(brush, screen.X - 5, screen.Y - 5, 10, 10);
            g.DrawEllipse(outline, screen.X - 5, screen.Y - 5, 10, 10);

            string label = (i + 1).ToString();
            SizeF size = g.MeasureString(label, HintFont);
            g.FillRectangle(textBack, screen.X + 7, screen.Y - 14, size.Width, size.Height);
            g.DrawString(label, HintFont, textBrush, screen.X + 7, screen.Y - 14);
        }
    }

    private void DrawHint(Graphics g, string text, bool top = true)
    {
        SizeF size = g.MeasureString(text, HintFont);
        float x = 10;
        float y = top ? 10 : ClientSize.Height - size.Height - 14;
        float width = size.Width + 8;
        float height = size.Height + 4;

        using var background = new SolidBrush(Color.FromArgb(170, 0, 0, 0));
        using var foreground = new SolidBrush(Color.FromArgb(255, 240, 242, 246));
        g.FillRectangle(background, x - 4, y - 2, width, height);
        g.DrawString(text, HintFont, foreground, x, y);
    }

    private void DrawCenteredText(Graphics g, string title, string subtitle)
    {
        using var titleBrush = new SolidBrush(Color.FromArgb(255, 230, 232, 238));
        using var subtitleBrush = new SolidBrush(Color.FromArgb(255, 150, 158, 172));
        var bounds = new RectangleF(0, ClientSize.Height / 2f - 40, ClientSize.Width, 80);
        g.DrawString(title, HintFont, titleBrush, bounds, CenteredFormat);
        bounds.Y += 26;
        using var smallFont = new Font("Microsoft YaHei UI", 8.5f);
        g.DrawString(subtitle, smallFont, subtitleBrush, bounds, CenteredFormat);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _store.ConfigChanged -= OnStoreConfigChanged;
            _loadCts?.Cancel();
            _loadCts?.Dispose();
            DetachImage();
        }
        base.Dispose(disposing);
    }
}
