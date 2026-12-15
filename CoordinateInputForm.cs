using System.Globalization;
using TarkovMapTool.UI;

namespace TarkovMapTool;

/// <summary>输入已知游戏坐标（X / Z），用于添加校准点。</summary>
public sealed class CoordinateInputForm : Form
{
    public float X { get; private set; }
    public float Z { get; private set; }
    public bool Confirmed { get; private set; }

    private readonly TextBox _txtX;
    private readonly TextBox _txtZ;

    /// <summary>预填游戏坐标（通常为最近一次截图解析出的位置）。</summary>
    public void SetInitialValues(double x, double z)
    {
        _txtX.Text = x.ToString("0.##", CultureInfo.InvariantCulture);
        _txtZ.Text = z.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private static bool TryParseCoordinate(string text, out float value)
    {
        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
               float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
    }

    public CoordinateInputForm()
    {
        Text = "输入游戏坐标";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(380, 190);
        BackColor = Theme.Window;
        ForeColor = Theme.Text;
        Font = Theme.BaseFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        Padding = new Padding(20, 16, 20, 16);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            BackColor = Theme.Window,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var hint = new Label
        {
            Text = "输入该地点在游戏内显示的坐标，点击「确定」后在地图上标记对应位置。",
            AutoSize = true,
            MaximumSize = new Size(330, 0),
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Window,
            Font = Theme.SmallFont,
            Margin = new Padding(0, 0, 0, 12),
        };
        layout.Controls.Add(hint, 0, 0);
        layout.SetColumnSpan(hint, 2);

        _txtX = CreateInputBox();
        _txtZ = CreateInputBox();
        layout.Controls.Add(MakeLabel("X 坐标"), 0, 1);
        layout.Controls.Add(_txtX, 1, 1);
        layout.Controls.Add(MakeLabel("Z 坐标"), 0, 2);
        layout.Controls.Add(_txtZ, 1, 2);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Window,
            Margin = new Padding(0, 14, 0, 0),
            Padding = Padding.Empty,
        };
        var btnCancel = new ThemedButton
        {
            Text = "取消",
            Width = 84,
            Height = 32,
            Variant = ButtonVariant.Secondary,
            Backdrop = Theme.Window,
            Margin = new Padding(8, 0, 0, 0),
            DialogResult = DialogResult.Cancel,
        };
        var btnOk = new ThemedButton
        {
            Text = "确定",
            Width = 84,
            Height = 32,
            Variant = ButtonVariant.Primary,
            Backdrop = Theme.Window,
            Margin = Padding.Empty,
        };
        btnOk.Click += OnOkClicked;
        btnCancel.Click += (_, _) =>
        {
            Confirmed = false;
            DialogResult = DialogResult.Cancel;
            Close();
        };
        buttons.Controls.Add(btnCancel);
        buttons.Controls.Add(btnOk);
        layout.Controls.Add(buttons, 0, 3);
        layout.SetColumnSpan(buttons, 2);

        Controls.Add(layout);
        AcceptButton = btnOk;
        CancelButton = btnCancel;

        Shown += (_, _) =>
        {
            _txtX.Focus();
            _txtX.SelectAll();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.EnableDarkTitleBar(this);
    }

    private static Label MakeLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Theme.TextMuted,
        BackColor = Theme.Window,
        Font = Theme.BaseFont,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 0, 8, 8),
    };

    private static TextBox CreateInputBox() => new()
    {
        BorderStyle = BorderStyle.FixedSingle,
        BackColor = Theme.InputBackground,
        ForeColor = Theme.Text,
        Font = Theme.BaseFont,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        Margin = new Padding(0, 2, 0, 10),
    };

    private void OnOkClicked(object? sender, EventArgs e)
    {
        if (TryParseCoordinate(_txtX.Text, out float x) && TryParseCoordinate(_txtZ.Text, out float z))
        {
            X = x;
            Z = z;
            Confirmed = true;
            DialogResult = DialogResult.OK;
            Close();
        }
        else
        {
            MessageBox.Show(this, "请输入有效的数字。", "输入错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _txtX.Focus();
        }
    }
}
