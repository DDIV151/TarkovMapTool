using TarkovMapTool.Core;

namespace TarkovMapTool.UI;

public sealed partial class MainForm
{
    private sealed class MapListItem
    {
        public string MapName { get; init; } = "";
        public string StatusText { get; init; } = "";
        public Color StatusColor { get; init; }
        public override string ToString() => MapName;
    }

    private sealed class PointListItem
    {
        public string Text { get; init; } = "";
        public string RightText { get; init; } = "";
        public Color RightColor { get; init; } = Theme.TextMuted;
        public override string ToString() => Text;
    }

    // ---------- 控件 ----------
    private Panel _statusBarPanel = null!;
    private Label _statusBarLabel = null!;
    private DarkListBox _mapList = null!;
    private DarkListBox _pointsList = null!;
    private Label _mapTitleLabel = null!;
    private Label _mapStatusLabel = null!;
    private Label _calibStatusLabel = null!;
    private Label _emptyPointsLabel = null!;
    private TextBox _screenshotPathBox = null!;
    private TextBox _screenshotHotkeyBox = null!;
    private TextBox _zoomInHotkeyBox = null!;
    private TextBox _zoomOutHotkeyBox = null!;
    private ThemedButton _browseButton = null!;
    private ThemedButton _screenshotHotkeyButton = null!;
    private ThemedButton _zoomInHotkeyButton = null!;
    private ThemedButton _zoomOutHotkeyButton = null!;
    private ThemedButton _addPointButton = null!;
    private ThemedButton _finishCalibButton = null!;
    private ThemedButton _deletePointButton = null!;
    private ThemedButton _clearCalibButton = null!;
    private ThemedButton _startOverlayButton = null!;
    private ThemedButton _lockButton = null!;
    private ThemedButton _previewButton = null!;

    private void InitializeComponent()
    {
        SuspendLayout();

        Text = "塔科夫地图助手";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1000, 820);
        MinimumSize = new Size(900, 700);
        BackColor = Theme.Window;
        ForeColor = Theme.Text;
        Font = Theme.BaseFont;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);

        // ---------- 状态栏 ----------
        _statusBarPanel = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Theme.Sidebar };
        _statusBarPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, 0, _statusBarPanel.Width, 0);
        };
        _statusBarLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(16, 0, 8, 0),
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Sidebar,
            Font = Theme.SmallFont,
            AutoEllipsis = true,
            Text = "就绪",
        };
        var versionLabel = new Label
        {
            Dock = DockStyle.Right,
            Width = 70,
            Text = "v2.0.0",
            TextAlign = ContentAlignment.MiddleRight,
            Padding = new Padding(0, 0, 16, 0),
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Sidebar,
            Font = Theme.SmallFont,
        };
        _statusBarPanel.Controls.Add(_statusBarLabel);
        _statusBarPanel.Controls.Add(versionLabel);

        // ---------- 根布局 ----------
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Window,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 256));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // ---------- 左侧：地图列表 ----------
        var sidebar = new CardPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(14, 14, 7, 14),
            Padding = new Padding(12, 14, 12, 12),
            Backdrop = Theme.Window,
            Fill = Theme.Surface,
            BorderColor = Theme.Border,
        };
        var sidebarLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        sidebarLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sidebarLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebarLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebarLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var sidebarTitle = new Label
        {
            Text = "地图",
            Font = Theme.SectionFont,
            ForeColor = Theme.Text,
            BackColor = Theme.Surface,
            AutoSize = true,
            Margin = new Padding(4, 0, 0, 8),
        };
        _mapList = new DarkListBox
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            ItemHeight = Math.Max(44, (int)(Theme.BaseFont.Height * 2.5)),
            PrimaryText = item => ((MapListItem)item).MapName,
            SecondaryText = item => ((MapListItem)item).StatusText,
            SecondaryColor = item => ((MapListItem)item).StatusColor,
        };
        _mapList.SelectedIndexChanged += MapList_SelectedIndexChanged;

        var legend = new Label
        {
            Text = "绿色为已校准，可直接定位；黄色未校准；红色缺少图片。",
            Font = Theme.SmallFont,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Surface,
            AutoSize = true,
            MaximumSize = new Size(208, 0),
            Margin = new Padding(4, 8, 0, 0),
        };

        sidebarLayout.Controls.Add(sidebarTitle, 0, 0);
        sidebarLayout.Controls.Add(_mapList, 0, 1);
        sidebarLayout.Controls.Add(legend, 0, 2);
        sidebar.Controls.Add(sidebarLayout);
        root.Controls.Add(sidebar, 0, 0);

        // ---------- 右侧内容 ----------
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(7, 14, 14, 14),
            BackColor = Theme.Window,
            Margin = Padding.Empty,
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 标题
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 截图与热键
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // 地图校准（占剩余空间）
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // 地图浮窗
        root.Controls.Add(content, 1, 0);

        // 标题区
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Window,
            Margin = new Padding(2, 0, 2, 10),
            Padding = Padding.Empty,
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _mapTitleLabel = new Label
        {
            AutoSize = true,
            Font = Theme.TitleFont,
            ForeColor = Theme.Text,
            BackColor = Theme.Window,
            Margin = Padding.Empty,
            Text = "地图",
        };
        _mapStatusLabel = new Label
        {
            AutoSize = true,
            Font = Theme.BaseFont,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Window,
            Margin = new Padding(1, 4, 0, 0),
            Text = "",
        };
        header.Controls.Add(_mapTitleLabel, 0, 0);
        header.Controls.Add(_mapStatusLabel, 0, 1);
        content.Controls.Add(header, 0, 0);

        // 截图与热键卡片
        var hotkeyCard = CreateCard();
        var hotkeyLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        hotkeyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        hotkeyLayout.Controls.Add(MakeSectionTitle("截图与热键"), 0, 0);

        // 所有输入行共用一个 3 列网格，保证标签列宽度一致且随 DPI 自动适配
        var inputGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 4,
            BackColor = Theme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        inputGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        inputGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        inputGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i = 0; i < 4; i++) inputGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _screenshotPathBox = CreateValueTextBox();
        _browseButton = MakeButton("浏览...", 88);
        _browseButton.Click += (_, _) => BrowseScreenshotFolder();
        AddInputRow(inputGrid, 0, "截图目录", _screenshotPathBox, _browseButton);

        _screenshotHotkeyBox = CreateValueTextBox();
        _screenshotHotkeyButton = MakeButton("设置", 88);
        _screenshotHotkeyButton.Click += (_, _) => EditHotkey(
            Config.ScreenshotHotkey,
            value => { Config.ScreenshotHotkey = value; _screenshotHotkeyBox.Text = value; });
        AddInputRow(inputGrid, 1, "截图刷新快捷键", _screenshotHotkeyBox, _screenshotHotkeyButton);

        _zoomInHotkeyBox = CreateValueTextBox();
        _zoomInHotkeyButton = MakeButton("设置", 88);
        _zoomInHotkeyButton.Click += (_, _) => EditHotkey(
            Config.ZoomInHotkey,
            value => { Config.ZoomInHotkey = value; _zoomInHotkeyBox.Text = value; });
        AddInputRow(inputGrid, 2, "放大浮窗快捷键", _zoomInHotkeyBox, _zoomInHotkeyButton);

        _zoomOutHotkeyBox = CreateValueTextBox();
        _zoomOutHotkeyButton = MakeButton("设置", 88);
        _zoomOutHotkeyButton.Click += (_, _) => EditHotkey(
            Config.ZoomOutHotkey,
            value => { Config.ZoomOutHotkey = value; _zoomOutHotkeyBox.Text = value; });
        AddInputRow(inputGrid, 3, "缩小浮窗快捷键", _zoomOutHotkeyBox, _zoomOutHotkeyButton);

        hotkeyLayout.Controls.Add(inputGrid, 0, 1);
        hotkeyCard.Controls.Add(hotkeyLayout);
        content.Controls.Add(hotkeyCard, 0, 1);

        // 地图校准卡片
        var calibCard = CreateCard();
        calibCard.AutoSize = false;
        var calibLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        calibLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        calibLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        calibLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        calibLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var calibHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 0, 0, 6),
            Padding = Padding.Empty,
        };
        calibHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        calibHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        calibHeader.Controls.Add(MakeSectionTitle("地图校准"), 0, 0);
        _calibStatusLabel = new Label
        {
            AutoSize = true,
            Font = Theme.SmallFont,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Surface,
            TextAlign = ContentAlignment.MiddleRight,
            Anchor = AnchorStyles.Right,
            Margin = new Padding(0, 2, 0, 0),
            Text = "",
        };
        calibHeader.Controls.Add(_calibStatusLabel, 1, 0);

        var calibButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 0, 0, 8),
            Padding = Padding.Empty,
        };
        _addPointButton = MakeButton("添加校准点", 112);
        _finishCalibButton = MakeButton("完成校准", 96);
        _deletePointButton = MakeButton("删除所选", 96);
        _deletePointButton.Enabled = false;
        _clearCalibButton = MakeButton("清空列表", 96);
        _addPointButton.Click += (_, _) => AddCalibrationPoint();
        _finishCalibButton.Click += (_, _) => FinishCalibration();
        _deletePointButton.Click += (_, _) => DeleteSelectedCalibrationPoint();
        _clearCalibButton.Click += (_, _) => ClearCalibrationPoints();
        calibButtons.Controls.Add(_addPointButton);
        calibButtons.Controls.Add(_finishCalibButton);
        calibButtons.Controls.Add(_deletePointButton);
        calibButtons.Controls.Add(_clearCalibButton);

        var pointsHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.InputBackground,
            Padding = new Padding(1),
            Margin = new Padding(0, 2, 0, 0),
        };
        _pointsList = new DarkListBox
        {
            Dock = DockStyle.Fill,
            ItemHeight = Math.Max(30, (int)(Theme.BaseFont.Height * 1.95)),
            PaddingLeft = 12,
            PrimaryText = item => ((PointListItem)item).Text,
            RightText = item => ((PointListItem)item).RightText,
            RightColor = item => ((PointListItem)item).RightColor,
        };
        _pointsList.SelectedIndexChanged += (_, _) => UpdateCalibUi();
        _pointsList.KeyDown += PointsList_KeyDown;
        _emptyPointsLabel = new Label
        {
            Dock = DockStyle.Fill,
            Text = "尚未添加校准点\r\n启动浮窗或打开预览后，点击「添加校准点」并在地图上标记对应位置",
            TextAlign = ContentAlignment.MiddleCenter,
            Font = Theme.SmallFont,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.InputBackground,
        };
        pointsHost.Controls.Add(_pointsList);
        pointsHost.Controls.Add(_emptyPointsLabel);
        _emptyPointsLabel.BringToFront();

        calibLayout.Controls.Add(calibHeader, 0, 0);
        calibLayout.Controls.Add(calibButtons, 0, 1);
        calibLayout.Controls.Add(pointsHost, 0, 2);
        calibCard.Controls.Add(calibLayout);
        content.Controls.Add(calibCard, 0, 2);

        // 地图浮窗卡片
        var overlayCard = CreateCard();
        overlayCard.Margin = new Padding(0);
        var overlayLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Theme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        overlayLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        overlayLayout.Controls.Add(MakeSectionTitle("地图浮窗"), 0, 0);

        var overlayButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = Theme.Surface,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        _startOverlayButton = MakeButton("启动地图浮窗", 152);
        _startOverlayButton.Height = 38;
        _startOverlayButton.Variant = ButtonVariant.Primary;
        _lockButton = MakeButton("解锁", 88);
        _lockButton.Enabled = false;
        _previewButton = MakeButton("预览地图", 108);
        _startOverlayButton.Click += (_, _) => ToggleOverlay();
        _lockButton.Click += (_, _) => ToggleOverlayLock();
        _previewButton.Click += (_, _) => TogglePreview();
        overlayButtons.Controls.Add(_startOverlayButton);
        overlayButtons.Controls.Add(_lockButton);
        overlayButtons.Controls.Add(_previewButton);
        overlayLayout.Controls.Add(overlayButtons, 0, 1);
        overlayCard.Controls.Add(overlayLayout);
        content.Controls.Add(overlayCard, 0, 3);

        Controls.Add(root);
        Controls.Add(_statusBarPanel);

        ResumeLayout(false);
        PerformLayout();
    }

    private static CardPanel CreateCard()
    {
        return new CardPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 0, 0, 12),
            Padding = new Padding(16, 12, 16, 14),
            Backdrop = Theme.Window,
            Fill = Theme.Surface,
            BorderColor = Theme.Border,
        };
    }

    private static Label MakeSectionTitle(string text)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            Font = Theme.SectionFont,
            ForeColor = Theme.Text,
            BackColor = Theme.Surface,
            Margin = new Padding(0, 0, 0, 8),
        };
    }

    private static TextBox CreateValueTextBox()
    {
        return new TextBox
        {
            ReadOnly = true,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Theme.InputBackground,
            ForeColor = Theme.Text,
            Font = Theme.BaseFont,
            Margin = new Padding(0, 6, 8, 0),
        };
    }

    private static ThemedButton MakeButton(string text, int width)
    {
        return new ThemedButton
        {
            Text = text,
            Width = width,
            Height = 32,
            Backdrop = Theme.Surface,
            Margin = new Padding(0, 0, 8, 0),
            Font = Theme.BaseFont,
        };
    }

    private static void AddInputRow(TableLayoutPanel grid, int row, string labelText, Control input, Control button)
    {
        var label = new Label
        {
            Text = labelText,
            AutoSize = true,
            Font = Theme.BaseFont,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Surface,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 0, 14, 0),
        };
        input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        input.Margin = new Padding(0, 6, 10, 6);
        button.Anchor = AnchorStyles.Right;
        button.Margin = new Padding(0, 3, 0, 3);

        grid.Controls.Add(label, 0, row);
        grid.Controls.Add(input, 1, row);
        grid.Controls.Add(button, 2, row);
    }
}
