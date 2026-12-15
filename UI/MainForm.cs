using System.Runtime.InteropServices;
using TarkovMapTool.Core;

namespace TarkovMapTool.UI;

public sealed partial class MainForm : Form
{
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const int WM_HOTKEY = 0x0312;
    private const int MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_SHIFT = 0x0004;
    private const int HOTKEY_ID_SCREENSHOT = 1, HOTKEY_ID_ZOOM_IN = 2, HOTKEY_ID_ZOOM_OUT = 3;
    private const string IdleStatus = "就绪";

    private readonly ConfigStore _store;
    private readonly MapImageCache _imageCache;
    private readonly ScreenshotMonitor _screenshotMonitor;
    private readonly System.Windows.Forms.Timer _statusTimer;
    private readonly List<CalibrationPointRecord> _calibPoints = new();

    private AppConfig Config => _store.Config;

    private string _selectedMap = "海关";
    private MapOverlayForm? _overlay;
    private MapPreviewForm? _preview;
    private bool _isUnlocked;
    private bool _waitingForCalibClick;
    private bool _suppressMapSelection;
    private bool _updatingCalibUi;

    public MainForm(ConfigStore store)
    {
        _store = store;
        _imageCache = new MapImageCache();
        _screenshotMonitor = new ScreenshotMonitor();
        _screenshotMonitor.SnapshotDetected += OnSnapshotDetected;

        InitializeComponent();

        _statusTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            ResetIdleStatus();
        };

        LoadSettingsIntoUi();
        LoadDraftFromConfig();
        SyncMapList();
        UpdateMapHeader();
        UpdateCalibUi();
        UpdateOverlayUi();

        _store.ConfigChanged += OnStoreConfigChanged;
        FormClosed += OnMainFormClosed;
        KeyPreview = true;

        InitializeScreenshotWatcher();
        if (!string.IsNullOrEmpty(_store.LoadWarning))
            SetStatus(_store.LoadWarning, Theme.Warning, 8000);
        else if (!string.IsNullOrEmpty(_store.LastSaveError))
            SetStatus("配置无法保存：" + _store.LastSaveError, Theme.Danger, 8000);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.EnableDarkTitleBar(this);
    }

    // ---------- 设置与状态 ----------

    private void LoadSettingsIntoUi()
    {
        _selectedMap = !string.IsNullOrWhiteSpace(Config.SelectedMap) && _store.FindMap(Config.SelectedMap) != null
            ? Config.SelectedMap
            : "海关";

        _screenshotPathBox.Text = string.IsNullOrEmpty(Config.ScreenshotPath) ? "未选择截图目录" : Config.ScreenshotPath;
        _screenshotHotkeyBox.Text = FormatHotkey(Config.ScreenshotHotkey);
        _zoomInHotkeyBox.Text = FormatHotkey(Config.ZoomInHotkey);
        _zoomOutHotkeyBox.Text = FormatHotkey(Config.ZoomOutHotkey);
    }

    private static string FormatHotkey(string hotkey) =>
        string.IsNullOrWhiteSpace(hotkey) ? "未设置" : hotkey;

    private void SetStatus(string text, Color? color = null, int durationMs = 0)
    {
        _statusBarLabel.Text = text;
        _statusBarLabel.ForeColor = color ?? Theme.TextMuted;
        _statusTimer.Stop();
        if (durationMs > 0)
        {
            _statusTimer.Interval = durationMs;
            _statusTimer.Start();
        }
    }

    private void ResetIdleStatus()
    {
        _statusBarLabel.Text = IdleStatus;
        _statusBarLabel.ForeColor = Theme.TextMuted;
    }

    private void OnStoreConfigChanged()
    {
        if (IsDisposed) return;
        if (IsHandleCreated && InvokeRequired)
        {
            try { BeginInvoke(new Action(() => { if (!IsDisposed) ApplyConfigChanged(); })); }
            catch (InvalidOperationException) { }
        }
        else if (IsHandleCreated)
        {
            ApplyConfigChanged();
        }
    }

    private void ApplyConfigChanged()
    {
        SyncMapList();
        UpdateMapHeader();
    }

    // ---------- 地图列表与标题 ----------

    private void SyncMapList()
    {
        _suppressMapSelection = true;
        try
        {
            _mapList.BeginUpdate();
            _mapList.Items.Clear();
            int selectedIndex = 0;
            for (int i = 0; i < Config.Maps.Count; i++)
            {
                MapConfig map = Config.Maps[i];
                (string status, Color color) = DescribeMapStatus(map);
                _mapList.Items.Add(new MapListItem
                {
                    MapName = map.MapName,
                    StatusText = status,
                    StatusColor = color,
                });
                if (map.MapName == _selectedMap) selectedIndex = i;
            }
            if (_mapList.Items.Count > 0) _mapList.SelectedIndex = selectedIndex;
            _mapList.EndUpdate();
        }
        finally
        {
            _suppressMapSelection = false;
        }
    }

    private (string Text, Color Color) DescribeMapStatus(MapConfig map)
    {
        bool imageMissing = !File.Exists(ConfigStore.MapImagePath(map));
        if (imageMissing) return ("缺少地图图片", Theme.Danger);
        if (!map.HasAffine) return ("未校准", Theme.Warning);
        if (map.LastRmsError > 0) return ($"已校准 · RMSE {map.LastRmsError:F2}", Theme.Success);
        return ("已校准", Theme.Success);
    }

    private void MapList_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_suppressMapSelection) return;
        if (_mapList.SelectedItem is not MapListItem item) return;
        if (item.MapName == _selectedMap) return;
        SelectMap(item.MapName);
    }

    private void SelectMap(string mapName)
    {
        if (mapName == _selectedMap) return;

        _overlay?.ExitCalibrationMode();
        _preview?.ExitCalibrationMode();
        _waitingForCalibClick = false;

        _selectedMap = mapName;
        _overlay?.SetMap(mapName);
        _preview?.SetMap(mapName);

        LoadDraftFromConfig();
        PushPointsToViews();
        UpdateMapHeader();
        UpdateCalibUi();

        Config.SelectedMap = mapName;
        _store.Save();
        if (_store.LastSaveError != null)
            SetStatus("保存配置失败：" + _store.LastSaveError, Theme.Danger, 5000);
    }

    private void UpdateMapHeader()
    {
        MapConfig? map = _store.FindMap(_selectedMap);
        _mapTitleLabel.Text = _selectedMap;

        if (map == null)
        {
            _mapStatusLabel.Text = "未找到地图配置";
            _mapStatusLabel.ForeColor = Theme.Danger;
            return;
        }

        if (!File.Exists(ConfigStore.MapImagePath(map)))
        {
            _mapStatusLabel.Text = $"缺少地图图片：maps\\{map.FileName}";
            _mapStatusLabel.ForeColor = Theme.Danger;
        }
        else if (!map.HasAffine)
        {
            _mapStatusLabel.Text = "未校准：在浮窗或预览中输入已知坐标并点击地图对应位置，至少 2 个点";
            _mapStatusLabel.ForeColor = Theme.Warning;
        }
        else
        {
            string rmse = map.LastRmsError > 0 ? $" · RMSE {map.LastRmsError:F2}" : "";
            int pointCount = map.CalibrationPoints.Count;
            _mapStatusLabel.Text = $"已校准{rmse} · 保存的校准点 {pointCount} 个";
            _mapStatusLabel.ForeColor = Theme.Success;
        }
    }

    // ---------- 截图监控 ----------

    private void InitializeScreenshotWatcher()
    {
        if (string.IsNullOrEmpty(Config.ScreenshotPath)) return;
        _screenshotMonitor.ChangeDirectory(Config.ScreenshotPath);
        _screenshotMonitor.RefreshLatest();
    }

    private void OnSnapshotDetected(PlayerSnapshot snapshot)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(() => ApplySnapshot(snapshot))); }
            catch (InvalidOperationException) { }
        }
        else
        {
            ApplySnapshot(snapshot);
        }
    }

    private void ApplySnapshot(PlayerSnapshot snapshot)
    {
        if (_overlay == null || _overlay.IsDisposed) return;
        _overlay.UpdatePosition(snapshot.X, snapshot.Z, snapshot.Yaw);
    }

    private void ProcessLatestScreenshot()
    {
        _screenshotMonitor.RefreshLatest();
    }

    // ---------- 校准 ----------

    private void LoadDraftFromConfig()
    {
        _calibPoints.Clear();
        MapConfig? map = _store.FindMap(_selectedMap);
        if (map?.CalibrationPoints != null)
        {
            foreach (CalibrationPointRecord p in map.CalibrationPoints)
                _calibPoints.Add(p.Clone());
        }
    }

    private void PushPointsToViews()
    {
        if (_overlay != null && !_overlay.IsDisposed) _overlay.SetCalibrationPoints(_calibPoints);
        if (_preview != null && !_preview.IsDisposed) _preview.SetCalibrationPoints(_calibPoints);
    }

    private void UpdateCalibUi()
    {
        if (_updatingCalibUi) return;
        _updatingCalibUi = true;
        try
        {
            bool anyMapOpen = (_overlay != null && !_overlay.IsDisposed) ||
                              (_preview != null && !_preview.IsDisposed);
            _addPointButton.Enabled = anyMapOpen && !_waitingForCalibClick;
            _finishCalibButton.Enabled = anyMapOpen && _calibPoints.Count >= 2;

            int selectedIndex = _pointsList.SelectedIndex;
            MapConfig? map = _store.FindMap(_selectedMap);
            AffineTransform affine = map?.Affine ?? default;
            bool hasAffine = map != null && map.HasAffine;

            _pointsList.BeginUpdate();
            _pointsList.Items.Clear();
            for (int i = 0; i < _calibPoints.Count; i++)
            {
                CalibrationPointRecord pt = _calibPoints[i];
                string right = "未拟合";
                Color rightColor = Theme.TextDisabled;
                if (hasAffine)
                {
                    var (gx, gz) = affine.ToGame(pt.ImageX, pt.ImageY);
                    double error = Math.Sqrt((gx - pt.GameX) * (gx - pt.GameX) + (gz - pt.GameZ) * (gz - pt.GameZ));
                    right = $"残差 {error:F3}";
                    rightColor = error > 2.0 ? Theme.Warning : Theme.TextMuted;
                }
                _pointsList.Items.Add(new PointListItem
                {
                    Text = $"{i + 1}.  像素 ({pt.ImageX:F0}, {pt.ImageY:F0})   →   游戏 ({pt.GameX:F2}, {pt.GameZ:F2})",
                    RightText = right,
                    RightColor = rightColor,
                });
            }
            if (selectedIndex >= 0 && selectedIndex < _pointsList.Items.Count)
                _pointsList.SelectedIndex = selectedIndex;
            _pointsList.EndUpdate();

            _deletePointButton.Enabled = _calibPoints.Count > 0 && _pointsList.SelectedIndex >= 0;
            _clearCalibButton.Enabled = anyMapOpen && _calibPoints.Count > 0;

            _calibStatusLabel.Text = _calibPoints.Count == 0
                ? "未添加校准点"
                : $"已记录 {_calibPoints.Count} 个校准点（完成校准后保存）";

            bool hasPoints = _calibPoints.Count > 0;
            _pointsList.Visible = hasPoints;
            _emptyPointsLabel.Visible = !hasPoints;
            if (!hasPoints) _emptyPointsLabel.BringToFront();
        }
        finally
        {
            _updatingCalibUi = false;
        }
    }

    private void DeleteSelectedCalibrationPoint()
    {
        int index = _pointsList.SelectedIndex;
        if (index < 0 || index >= _calibPoints.Count) return;

        CalibrationPointRecord removed = _calibPoints[index];
        _calibPoints.RemoveAt(index);
        PushPointsToViews();
        UpdateCalibUi();
        SetStatus(
            $"已删除校准点（游戏 {removed.GameX:F2}, {removed.GameZ:F2}）；点击「完成校准」后才会保存生效",
            Theme.TextMuted, 4000);
    }

    private void PointsList_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode != Keys.Delete) return;
        DeleteSelectedCalibrationPoint();
        e.Handled = true;
    }

    private void AddCalibrationPoint()
    {
        Action<Action<PointF>>? enterCalib = null;
        Action? exitCalib = null;

        if (_overlay != null && !_overlay.IsDisposed)
        {
            MapOverlayForm target = _overlay;
            enterCalib = callback => target.EnterCalibrationMode(callback);
            exitCalib = () => target.ExitCalibrationMode();
        }
        else if (_preview != null && !_preview.IsDisposed)
        {
            MapPreviewForm target = _preview;
            enterCalib = callback => target.EnterCalibrationMode(callback);
            exitCalib = () => target.ExitCalibrationMode();
        }
        else
        {
            MessageBox.Show(this, "请先启动地图浮窗或打开预览地图。", "添加校准点");
            return;
        }

        using var input = new CoordinateInputForm();
        if (_screenshotMonitor.LatestSnapshot is PlayerSnapshot latest)
            input.SetInitialValues(latest.X, latest.Z);

        if (input.ShowDialog(this) != DialogResult.OK || !input.Confirmed) return;

        double gameX = input.X;
        double gameZ = input.Z;

        _waitingForCalibClick = true;
        _addPointButton.Enabled = false;
        enterCalib(pixel =>
        {
            exitCalib?.Invoke();
            _waitingForCalibClick = false;
            _calibPoints.Add(new CalibrationPointRecord
            {
                ImageX = pixel.X,
                ImageY = pixel.Y,
                GameX = gameX,
                GameZ = gameZ,
            });
            PushPointsToViews();
            UpdateCalibUi();
            SetStatus($"已添加校准点 ({gameX:F2}, {gameZ:F2}) · 共 {_calibPoints.Count} 个", Theme.Success, 3000);
        });
        SetStatus("请在地图上左键点击对应位置（Esc 取消）", Theme.Accent, 0);
    }

    private void OnCalibrationCancelled()
    {
        _waitingForCalibClick = false;
        UpdateCalibUi();
        SetStatus("已取消校准选点", Theme.TextMuted, 2000);
    }

    private void FinishCalibration()
    {
        if (_calibPoints.Count < 2)
        {
            MessageBox.Show(this, "至少需要 2 个校准点。", "完成校准");
            return;
        }

        if (!CalibrationSolver.TrySolve(_calibPoints, out CalibrationResult? result, out string? error) ||
            result == null)
        {
            MessageBox.Show(this, error ?? "校准失败。", "校准失败");
            return;
        }

        AffineTransform affine = result.Affine;
        if (!_store.UpdateCalibration(_selectedMap,
                affine.A, affine.B, affine.C,
                affine.D, affine.E, affine.F,
                result.RmsError, _calibPoints))
        {
            MessageBox.Show(this, "未找到当前地图的配置。", "校准失败");
            return;
        }

        PushPointsToViews();
        UpdateCalibUi();
        UpdateMapHeader();
        SyncMapList();

        string method = result.IsSimilarity ? "2 点相似变换" : $"{_calibPoints.Count} 点仿射拟合";
        SetStatus($"校准成功（{method}，RMSE {result.RmsError:F2}，最大误差 {result.MaxError:F2}）", Theme.Success, 5000);
        if (_store.LastSaveError != null)
            SetStatus("校准已生效，但保存配置失败：" + _store.LastSaveError, Theme.Danger, 8000);
    }

    private void ClearCalibrationPoints()
    {
        _waitingForCalibClick = false;
        _overlay?.ExitCalibrationMode();
        _preview?.ExitCalibrationMode();
        _calibPoints.Clear();
        PushPointsToViews();
        UpdateCalibUi();
        SetStatus("已清空校准点列表（尚未保存；点击「完成校准」前原校准结果仍然生效）", Theme.TextMuted, 4000);
    }

    // ---------- 预览窗 ----------

    private void TogglePreview()
    {
        if (_preview != null && !_preview.IsDisposed)
        {
            _preview.BringToFront();
            _preview.Activate();
            return;
        }

        _preview = new MapPreviewForm(_store, _imageCache, _selectedMap);
        _preview.SetCalibrationPoints(_calibPoints);
        _preview.CalibrationCancelled += OnCalibrationCancelled;
        _preview.FormClosed += (_, _) =>
        {
            _preview = null;
            UpdateCalibUi();
        };
        _preview.Show();
        UpdateCalibUi();
    }

    // ---------- 浮窗 ----------

    private void ToggleOverlay()
    {
        if (_overlay != null && !_overlay.IsDisposed)
        {
            if (_isUnlocked)
            {
                _isUnlocked = false;
                SaveOverlayPosition();
            }
            _overlay.Close();
            UnregisterHotKeysForOverlay();
            UpdateOverlayUi();
            UpdateCalibUi();
            return;
        }

        int x = Config.MapWindowX;
        int y = Config.MapWindowY;
        int w = Config.MapWindowWidth;
        int h = Config.MapWindowHeight;
        if (w < 120) w = 400;
        if (h < 120) h = 400;
        Rectangle workArea = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        if (x < 0 || x > workArea.Width - 100) x = 100;
        if (y < 0 || y > workArea.Height - 100) y = 100;

        _overlay = new MapOverlayForm(_store, _imageCache, _selectedMap);
        _overlay.FormClosed += OnOverlayClosed;
        _overlay.LockChanged += OnOverlayLockChanged;
        _overlay.CalibrationCancelled += OnCalibrationCancelled;
        _overlay.Location = new Point(x, y);
        _overlay.Size = new Size(w, h);
        _overlay.SetCalibrationPoints(_calibPoints);
        _overlay.Show();

        _isUnlocked = false;
        _overlay.SetLocked(true);
        UpdateOverlayUi();
        RegisterHotKeysForOverlay();

        if (_screenshotMonitor.LatestSnapshot is PlayerSnapshot snapshot)
            ApplySnapshot(snapshot);
        else if (!string.IsNullOrEmpty(Config.ScreenshotPath))
            ProcessLatestScreenshot();

        UpdateCalibUi();
        SetStatus("浮窗已启动并锁定位置；解锁后可拖动/缩放，右键菜单可锁定或关闭", Theme.TextMuted, 4000);
    }

    private void OnOverlayClosed(object? sender, FormClosedEventArgs e)
    {
        if (_isUnlocked)
        {
            _isUnlocked = false;
            SaveOverlayPosition();
        }
        _overlay = null;
        _waitingForCalibClick = false;
        UnregisterHotKeysForOverlay();
        UpdateOverlayUi();
        UpdateCalibUi();
    }

    private void OnOverlayLockChanged(bool locked)
    {
        if (_overlay == null || _overlay.IsDisposed) return;
        _isUnlocked = !locked;
        UpdateLockButton();
        if (locked)
        {
            SaveOverlayPosition();
            SetStatus("浮窗已锁定", Theme.TextMuted, 2000);
        }
        else
        {
            SetStatus("浮窗已解锁：拖动移动，右下角拖拽缩放，右键菜单可锁定", Theme.TextMuted, 4000);
        }
    }

    private void ToggleOverlayLock()
    {
        if (_overlay == null || _overlay.IsDisposed) return;
        _overlay.SetLocked(!_overlay.IsLocked);
    }

    private void UpdateLockButton()
    {
        _lockButton.Text = _isUnlocked ? "锁定" : "解锁";
    }

    private void UpdateOverlayUi()
    {
        bool open = _overlay != null && !_overlay.IsDisposed;
        _startOverlayButton.Text = open ? "关闭地图浮窗" : "启动地图浮窗";
        _startOverlayButton.Variant = open ? ButtonVariant.Danger : ButtonVariant.Primary;
        _lockButton.Enabled = open;
        UpdateLockButton();
    }

    private void SaveOverlayPosition()
    {
        if (_overlay == null || _overlay.IsDisposed) return;
        Config.MapWindowX = _overlay.Location.X;
        Config.MapWindowY = _overlay.Location.Y;
        Config.MapWindowWidth = _overlay.Size.Width;
        Config.MapWindowHeight = _overlay.Size.Height;
        _store.Save();
    }

    // ---------- 热键 ----------

    private void RegisterHotKeysForOverlay()
    {
        UnregisterHotKeysForOverlay();
        TryRegisterHotkey(Config.ScreenshotHotkey, HOTKEY_ID_SCREENSHOT);
        TryRegisterHotkey(Config.ZoomInHotkey, HOTKEY_ID_ZOOM_IN);
        TryRegisterHotkey(Config.ZoomOutHotkey, HOTKEY_ID_ZOOM_OUT);
    }

    private void UnregisterHotKeysForOverlay()
    {
        if (!IsHandleCreated) return;
        UnregisterHotKey(Handle, HOTKEY_ID_SCREENSHOT);
        UnregisterHotKey(Handle, HOTKEY_ID_ZOOM_IN);
        UnregisterHotKey(Handle, HOTKEY_ID_ZOOM_OUT);
    }

    private void TryRegisterHotkey(string hotkeyString, int id)
    {
        if (string.IsNullOrWhiteSpace(hotkeyString)) return;
        ParseHotkeyString(hotkeyString, out uint modifiers, out uint vk);
        if (vk != 0 && !RegisterHotKey(Handle, id, modifiers, vk))
            SetStatus($"热键“{hotkeyString}”注册失败，可能被其他程序占用", Theme.Warning, 6000);
    }

    private static void ParseHotkeyString(string hotkey, out uint modifiers, out uint key)
    {
        modifiers = 0;
        key = 0;
        foreach (string part in hotkey.Split('+'))
        {
            string token = part.Trim();
            if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) modifiers |= MOD_CONTROL;
            else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase)) modifiers |= MOD_SHIFT;
            else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase)) modifiers |= MOD_ALT;
            else if (Enum.TryParse(token, true, out Keys k)) key = (uint)k;
        }
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            switch (id)
            {
                case HOTKEY_ID_SCREENSHOT: ProcessLatestScreenshot(); break;
                case HOTKEY_ID_ZOOM_IN: _overlay?.ZoomIn(); break;
                case HOTKEY_ID_ZOOM_OUT: _overlay?.ZoomOut(); break;
            }
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        string combo = "";
        if (e.Control) combo += "Ctrl+";
        if (e.Shift) combo += "Shift+";
        if (e.Alt) combo += "Alt+";
        combo += e.KeyCode.ToString();

        if (combo == Config.ScreenshotHotkey) { ProcessLatestScreenshot(); e.Handled = true; return; }
        if (combo == Config.ZoomInHotkey) { _overlay?.ZoomIn(); e.Handled = true; return; }
        if (combo == Config.ZoomOutHotkey) { _overlay?.ZoomOut(); e.Handled = true; return; }

        if (e.KeyCode == Keys.F5)
        {
            ProcessLatestScreenshot();
            e.Handled = true;
        }
    }

    // ---------- 设置操作 ----------

    private void BrowseScreenshotFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择截图保存的文件夹",
            ShowNewFolderButton = false,
        };
        if (!string.IsNullOrEmpty(Config.ScreenshotPath) && Directory.Exists(Config.ScreenshotPath))
            dialog.InitialDirectory = Config.ScreenshotPath;

        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        string newPath = dialog.SelectedPath;
        Config.ScreenshotPath = newPath;
        _screenshotPathBox.Text = newPath;
        _store.Save();
        _screenshotMonitor.ChangeDirectory(newPath);
        _screenshotMonitor.RefreshLatest();

        if (_store.LastSaveError != null)
            SetStatus("截图目录已应用，但保存配置失败：" + _store.LastSaveError, Theme.Danger, 6000);
        else
            SetStatus("截图目录已更新", Theme.Success, 2500);
    }

    private void EditHotkey(string current, Action<string> apply)
    {
        using var capture = new HotkeyCaptureForm();
        if (!string.IsNullOrEmpty(current)) capture.FromHotkeyString(current);
        if (capture.ShowDialog(this) != DialogResult.OK) return;

        string hotkey = capture.ToHotkeyString();
        if (string.IsNullOrEmpty(hotkey)) return;

        apply(hotkey);
        _store.Save();
        if (_overlay != null && !_overlay.IsDisposed) RegisterHotKeysForOverlay();
        SetStatus($"快捷键已设置为 {hotkey}", Theme.Success, 2500);
    }

    private void OnMainFormClosed(object? sender, FormClosedEventArgs e)
    {
        _store.ConfigChanged -= OnStoreConfigChanged;
        _statusTimer.Dispose();
        UnregisterHotKeysForOverlay();

        if (_overlay != null && !_overlay.IsDisposed)
        {
            if (_isUnlocked) SaveOverlayPosition();
            _overlay.Close();
        }
        _preview?.Close();
        _screenshotMonitor.Dispose();
        _imageCache.Dispose();
    }
}
