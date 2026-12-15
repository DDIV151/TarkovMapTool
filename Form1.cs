using System.Runtime.InteropServices;
using TarkovMapTool.Core;

namespace TarkovMapTool;

public partial class Form1 : Form
{
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const int WM_HOTKEY = 0x0312;
    private const int MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_SHIFT = 0x0004;
    private const int HOTKEY_ID_SCREENSHOT = 1, HOTKEY_ID_ZOOM_IN = 2, HOTKEY_ID_ZOOM_OUT = 3;

    private readonly ConfigStore store;
    private readonly MapImageCache imageCache;
    private readonly ScreenshotMonitor screenshotMonitor;
    private AppConfig Cfg => store.Config;

    private string selectedMap = "海关";
    private MapOverlayForm? overlayForm;
    private MapPreviewForm? previewForm;
    private bool isUnlocked;

    // 当前地图的校准点草稿（完成校准后写入配置）
    private readonly List<CalibrationPointRecord> calibPoints = new();
    private bool waitingForCalibClick;
    private Label? persistentHintLabel;

    public Form1(ConfigStore store)
    {
        this.store = store;
        InitializeComponent();

        imageCache = new MapImageCache();
        screenshotMonitor = new ScreenshotMonitor();
        screenshotMonitor.SnapshotDetected += OnSnapshotDetected;

        LoadSettings();
        LoadDraftFromConfig();
        BindEvents();
        UpdateCalibButtonStates();
        InitializeScreenshotWatcher();

        KeyPreview = true;
        FormClosed += Form1_FormClosed;
    }

    private void BindEvents()
    {
        buttonBrowse.Click += ButtonBrowse_Click;
        buttonSetHotkey.Click += ButtonSetHotkey_Click;
        buttonSetZoomInHotkey.Click += ButtonSetZoomInHotkey_Click;
        buttonSetZoomOutHotkey.Click += ButtonSetZoomOutHotkey_Click;
        buttonLock.Click += ButtonLock_Click;
        buttonStart.Click += ButtonStart_Click;
        buttonAddCalibPoint.Click += ButtonAddCalibPoint_Click;
        buttonFinishCalib.Click += ButtonFinishCalib_Click;
        buttonResetCalib.Click += ButtonResetCalib_Click;
        buttonPreviewMap.Click += ButtonPreviewMap_Click;
        foreach (Button btn in mapButtons) btn.Click += MapButton_Click;
        HighlightMapButton(selectedMap);
        UpdateStartButtonText();
    }

    private void LoadSettings()
    {
        selectedMap = !string.IsNullOrWhiteSpace(Cfg.SelectedMap) && store.FindMap(Cfg.SelectedMap) != null
            ? Cfg.SelectedMap
            : "海关";

        textBoxScreenshotDir.Text = string.IsNullOrEmpty(Cfg.ScreenshotPath) ? "（未设置）" : Cfg.ScreenshotPath;
        textBoxHotkey.Text = string.IsNullOrEmpty(Cfg.ScreenshotHotkey) ? "（未设置）" : Cfg.ScreenshotHotkey;
        textBoxZoomInHotkey.Text = string.IsNullOrEmpty(Cfg.ZoomInHotkey) ? "（未设置）" : Cfg.ZoomInHotkey;
        textBoxZoomOutHotkey.Text = string.IsNullOrEmpty(Cfg.ZoomOutHotkey) ? "（未设置）" : Cfg.ZoomOutHotkey;
    }

    // ---------- 全局热键 ----------

    private void RegisterHotKeysForOverlay()
    {
        UnregisterHotKeysForOverlay();
        TryRegisterHotkey(Cfg.ScreenshotHotkey, HOTKEY_ID_SCREENSHOT);
        TryRegisterHotkey(Cfg.ZoomInHotkey, HOTKEY_ID_ZOOM_IN);
        TryRegisterHotkey(Cfg.ZoomOutHotkey, HOTKEY_ID_ZOOM_OUT);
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
            MessageBox.Show($"热键“{hotkeyString}”注册失败，可能被其他程序占用。", "热键冲突");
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
                case HOTKEY_ID_ZOOM_IN: overlayForm?.ZoomIn(); break;
                case HOTKEY_ID_ZOOM_OUT: overlayForm?.ZoomOut(); break;
            }
        }
    }

    private void Form1_FormClosed(object? sender, FormClosedEventArgs e)
    {
        UnregisterHotKeysForOverlay();
        if (overlayForm != null && !overlayForm.IsDisposed)
        {
            if (isUnlocked) SaveOverlayPosition();
            overlayForm.Close();
        }
        previewForm?.Close();
        screenshotMonitor.Dispose();
        imageCache.Dispose();
    }

    // ---------- 截图监控 ----------

    private void InitializeScreenshotWatcher()
    {
        if (string.IsNullOrEmpty(Cfg.ScreenshotPath)) return;
        screenshotMonitor.ChangeDirectory(Cfg.ScreenshotPath);
        screenshotMonitor.RefreshLatest();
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
        if (overlayForm == null || overlayForm.IsDisposed) return;
        overlayForm.UpdatePosition(snapshot.X, snapshot.Z, snapshot.Yaw);
    }

    private void ProcessLatestScreenshot()
    {
        screenshotMonitor.RefreshLatest();
    }

    // ---------- 校准 ----------

    private void UpdateCalibButtonStates()
    {
        bool anyMapOpen = (overlayForm != null && !overlayForm.IsDisposed) ||
                          (previewForm != null && !previewForm.IsDisposed);
        buttonAddCalibPoint.Enabled = anyMapOpen && !waitingForCalibClick;
        buttonFinishCalib.Enabled = anyMapOpen && calibPoints.Count >= 2;
        buttonResetCalib.Enabled = anyMapOpen && calibPoints.Count > 0;
        labelCalibStatus.Text = calibPoints.Count > 0 ? $"已记录 {calibPoints.Count} 个校准点" : "";
        RefreshCalibListBox();
    }

    private void RefreshCalibListBox()
    {
        listBoxCalibPoints.Items.Clear();
        for (int i = 0; i < calibPoints.Count; i++)
        {
            CalibrationPointRecord pt = calibPoints[i];
            listBoxCalibPoints.Items.Add(
                $"{i + 1}. 像素({pt.ImageX:F0},{pt.ImageY:F0}) → 游戏({pt.GameX:F2}, {pt.GameZ:F2})");
        }
    }

    private void LoadDraftFromConfig()
    {
        calibPoints.Clear();
        MapConfig? map = store.FindMap(selectedMap);
        if (map?.CalibrationPoints != null)
        {
            foreach (CalibrationPointRecord p in map.CalibrationPoints)
                calibPoints.Add(p.Clone());
        }
    }

    private void PushPointsToViews()
    {
        if (overlayForm != null && !overlayForm.IsDisposed) overlayForm.SetCalibrationPoints(calibPoints);
        if (previewForm != null && !previewForm.IsDisposed) previewForm.SetCalibrationPoints(calibPoints);
    }

    private void ButtonAddCalibPoint_Click(object? sender, EventArgs e)
    {
        Action<Action<PointF>>? enterCalib = null;
        Action? exitCalib = null;

        if (overlayForm != null && !overlayForm.IsDisposed)
        {
            MapOverlayForm target = overlayForm;
            enterCalib = callback => target.EnterCalibrationMode(callback);
            exitCalib = () => target.ExitCalibrationMode();
        }
        else if (previewForm != null && !previewForm.IsDisposed)
        {
            MapPreviewForm target = previewForm;
            enterCalib = callback => target.EnterCalibrationMode(callback);
            exitCalib = () => target.ExitCalibrationMode();
        }
        else
        {
            MessageBox.Show("请先启动地图浮窗或打开预览地图。");
            return;
        }

        using var input = new CoordinateInputForm();
        if (screenshotMonitor.LatestSnapshot is PlayerSnapshot latest)
            input.SetInitialValues(latest.X, latest.Z);

        if (input.ShowDialog(this) != DialogResult.OK || !input.Confirmed) return;

        float gameX = input.X;
        float gameZ = input.Z;

        waitingForCalibClick = true;
        buttonAddCalibPoint.Enabled = false;
        enterCalib(pixel =>
        {
            exitCalib?.Invoke();
            waitingForCalibClick = false;
            persistentHintLabel?.Dispose();
            persistentHintLabel = null;
            calibPoints.Add(new CalibrationPointRecord
            {
                ImageX = pixel.X,
                ImageY = pixel.Y,
                GameX = gameX,
                GameZ = gameZ,
            });
            PushPointsToViews();
            UpdateCalibButtonStates();
            ShowTemporaryMessage($"已添加点 ({gameX:F2}, {gameZ:F2})", Color.LimeGreen);
        });
        ShowTemporaryMessage("请在地图上左键点击对应位置（Esc 取消）", Color.Cyan, 0);
    }

    private void OnCalibrationCancelled()
    {
        waitingForCalibClick = false;
        persistentHintLabel?.Dispose();
        persistentHintLabel = null;
        UpdateCalibButtonStates();
        ShowTemporaryMessage("已取消校准选点", Color.White);
    }

    private void ButtonFinishCalib_Click(object? sender, EventArgs e)
    {
        if (calibPoints.Count < 2)
        {
            MessageBox.Show("至少需要 2 个校准点。");
            return;
        }

        if (!CalibrationSolver.TrySolve(calibPoints, out CalibrationResult? result, out string? error) ||
            result == null)
        {
            MessageBox.Show(error ?? "校准失败。", "校准失败");
            return;
        }

        AffineTransform affine = result.Affine;
        if (!store.UpdateCalibration(selectedMap,
                affine.A, affine.B, affine.C,
                affine.D, affine.E, affine.F,
                result.RmsError, calibPoints))
        {
            MessageBox.Show("未找到当前地图的配置。");
            return;
        }

        PushPointsToViews();
        UpdateCalibButtonStates();

        string method = result.IsSimilarity ? "2 点相似变换" : $"{calibPoints.Count} 点仿射拟合";
        ShowTemporaryMessage($"校准成功（{method}，RMSE {result.RmsError:F2}）", Color.LimeGreen, 3000);
    }

    private void ButtonResetCalib_Click(object? sender, EventArgs e)
    {
        persistentHintLabel?.Dispose();
        persistentHintLabel = null;
        calibPoints.Clear();
        PushPointsToViews();
        UpdateCalibButtonStates();
        ShowTemporaryMessage("校准点已清空", Color.White);
    }

    private void ButtonPreviewMap_Click(object? sender, EventArgs e)
    {
        if (previewForm != null && !previewForm.IsDisposed)
        {
            previewForm.BringToFront();
            return;
        }
        previewForm = new MapPreviewForm(store, imageCache, selectedMap);
        previewForm.SetCalibrationPoints(calibPoints);
        previewForm.CalibrationCancelled += OnCalibrationCancelled;
        previewForm.FormClosed += (s, ev) =>
        {
            previewForm = null;
            UpdateCalibButtonStates();
        };
        previewForm.Show();
        UpdateCalibButtonStates();
    }

    private void ShowTemporaryMessage(string text, Color color, int durationMs = 2000)
    {
        Label lbl = new()
        {
            Text = text,
            ForeColor = color,
            Font = new Font("微软雅黑", 10, FontStyle.Bold),
            AutoSize = true,
            BackColor = Color.Transparent,
            Parent = this,
            Location = new Point(15, 180),
        };
        lbl.BringToFront();

        if (durationMs > 0)
        {
            System.Windows.Forms.Timer timer = new() { Interval = durationMs };
            timer.Tick += (s, ev) =>
            {
                timer.Stop();
                timer.Dispose();
                lbl.Dispose();
            };
            timer.Start();
        }
        else
        {
            persistentHintLabel?.Dispose();
            persistentHintLabel = lbl;
        }
    }

    // ---------- 锁定/解锁 ----------

    private void ButtonLock_Click(object? sender, EventArgs e)
    {
        if (overlayForm == null || overlayForm.IsDisposed) return;
        overlayForm.SetLocked(!overlayForm.IsLocked);
    }

    private void OnOverlayLockChanged(bool locked)
    {
        if (overlayForm == null || overlayForm.IsDisposed) return;
        isUnlocked = !locked;
        buttonLock.Text = isUnlocked ? "锁定" : "解锁";
        if (locked) SaveOverlayPosition();
    }

    private void SaveOverlayPosition()
    {
        if (overlayForm == null || overlayForm.IsDisposed) return;
        Cfg.MapWindowX = overlayForm.Location.X;
        Cfg.MapWindowY = overlayForm.Location.Y;
        Cfg.MapWindowWidth = overlayForm.Size.Width;
        Cfg.MapWindowHeight = overlayForm.Size.Height;
        store.Save();
    }

    // ---------- 启动/关闭浮窗 ----------

    private void ButtonStart_Click(object? sender, EventArgs e)
    {
        if (overlayForm != null && !overlayForm.IsDisposed)
        {
            if (isUnlocked)
            {
                isUnlocked = false;
                SaveOverlayPosition();
            }
            overlayForm.Close();
            UnregisterHotKeysForOverlay();
            buttonLock.Enabled = false;
            UpdateCalibButtonStates();
            return;
        }

        int x = Cfg.MapWindowX;
        int y = Cfg.MapWindowY;
        int w = Cfg.MapWindowWidth;
        int h = Cfg.MapWindowHeight;
        if (w < 120) w = 400;
        if (h < 120) h = 400;
        if (x < 0 || x > Screen.PrimaryScreen!.Bounds.Width - 100) x = 100;
        if (y < 0 || y > Screen.PrimaryScreen!.Bounds.Height - 100) y = 100;

        overlayForm = new MapOverlayForm(store, imageCache, selectedMap);
        overlayForm.FormClosed += OverlayForm_FormClosed;
        overlayForm.LockChanged += OnOverlayLockChanged;
        overlayForm.CalibrationCancelled += OnCalibrationCancelled;
        overlayForm.Location = new Point(x, y);
        overlayForm.Size = new Size(w, h);
        overlayForm.SetCalibrationPoints(calibPoints);
        overlayForm.Show();

        isUnlocked = false;
        overlayForm.SetLocked(true);
        buttonLock.Enabled = true;
        buttonLock.Text = "解锁";
        RegisterHotKeysForOverlay();

        if (screenshotMonitor.LatestSnapshot is PlayerSnapshot snapshot)
            ApplySnapshot(snapshot);
        else if (!string.IsNullOrEmpty(Cfg.ScreenshotPath))
            ProcessLatestScreenshot();

        UpdateStartButtonText();
        UpdateCalibButtonStates();
    }

    private void OverlayForm_FormClosed(object? sender, FormClosedEventArgs e)
    {
        persistentHintLabel?.Dispose();
        persistentHintLabel = null;
        if (isUnlocked)
        {
            isUnlocked = false;
            SaveOverlayPosition();
        }
        overlayForm = null;
        buttonLock.Enabled = false;
        UnregisterHotKeysForOverlay();
        UpdateStartButtonText();
        waitingForCalibClick = false;
        UpdateCalibButtonStates();
    }

    private void UpdateStartButtonText()
    {
        bool open = overlayForm != null && !overlayForm.IsDisposed;
        buttonStart.Text = open ? "关闭地图浮窗" : "启动地图浮窗";
        buttonStart.BackColor = open ? Color.LightCoral : Color.LightGreen;
    }

    // ---------- 地图切换 ----------

    private void MapButton_Click(object? sender, EventArgs e)
    {
        if (sender is not Button clicked) return;
        if (clicked.Tag is not string mapName || mapName == selectedMap) return;

        selectedMap = mapName;
        HighlightMapButton(mapName);

        overlayForm?.ExitCalibrationMode();
        previewForm?.ExitCalibrationMode();
        waitingForCalibClick = false;
        persistentHintLabel?.Dispose();
        persistentHintLabel = null;

        overlayForm?.SetMap(mapName);
        previewForm?.SetMap(mapName);

        LoadDraftFromConfig();
        PushPointsToViews();
        UpdateCalibButtonStates();

        Cfg.SelectedMap = mapName;
        store.Save();
    }

    private void HighlightMapButton(string mapName)
    {
        foreach (Button btn in mapButtons)
            btn.BackColor = (string?)btn.Tag == mapName ? Color.LightBlue : SystemColors.Control;
    }

    // ---------- 本地按键 ----------

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        string combo = "";
        if (e.Control) combo += "Ctrl+";
        if (e.Shift) combo += "Shift+";
        if (e.Alt) combo += "Alt+";
        combo += e.KeyCode.ToString();

        if (combo == Cfg.ScreenshotHotkey) { ProcessLatestScreenshot(); e.Handled = true; return; }
        if (combo == Cfg.ZoomInHotkey) { overlayForm?.ZoomIn(); e.Handled = true; return; }
        if (combo == Cfg.ZoomOutHotkey) { overlayForm?.ZoomOut(); e.Handled = true; return; }
    }

    // ---------- 设置 ----------

    private void ButtonBrowse_Click(object? sender, EventArgs e)
    {
        using FolderBrowserDialog dialog = new()
        {
            Description = "选择截图保存的文件夹",
            ShowNewFolderButton = false,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        string newPath = dialog.SelectedPath;
        textBoxScreenshotDir.Text = newPath;
        Cfg.ScreenshotPath = newPath;
        store.Save();
        screenshotMonitor.ChangeDirectory(newPath);
        screenshotMonitor.RefreshLatest();
    }

    private void ButtonSetHotkey_Click(object? sender, EventArgs e) => EditHotkey(
        Cfg.ScreenshotHotkey,
        value => { Cfg.ScreenshotHotkey = value; textBoxHotkey.Text = value; });

    private void ButtonSetZoomInHotkey_Click(object? sender, EventArgs e) => EditHotkey(
        Cfg.ZoomInHotkey,
        value => { Cfg.ZoomInHotkey = value; textBoxZoomInHotkey.Text = value; });

    private void ButtonSetZoomOutHotkey_Click(object? sender, EventArgs e) => EditHotkey(
        Cfg.ZoomOutHotkey,
        value => { Cfg.ZoomOutHotkey = value; textBoxZoomOutHotkey.Text = value; });

    private void EditHotkey(string current, Action<string> apply)
    {
        using var capture = new HotkeyCaptureForm();
        if (!string.IsNullOrEmpty(current)) capture.FromHotkeyString(current);
        if (capture.ShowDialog(this) != DialogResult.OK) return;

        string hotkey = capture.ToHotkeyString();
        if (string.IsNullOrEmpty(hotkey)) return;

        apply(hotkey);
        store.Save();
        if (overlayForm != null && !overlayForm.IsDisposed) RegisterHotKeysForOverlay();
    }
}
