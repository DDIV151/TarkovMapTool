using TarkovMapTool.UI;

namespace TarkovMapTool;

/// <summary>按下组合键以设置全局快捷键。</summary>
public sealed class HotkeyCaptureForm : Form
{
    private readonly Label _lblCurrentKey;

    public Keys KeyCode { get; private set; }
    public bool Control { get; private set; }
    public bool Shift { get; private set; }
    public bool Alt { get; private set; }

    public HotkeyCaptureForm()
    {
        Text = "设置快捷键";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(380, 200);
        BackColor = Theme.Window;
        ForeColor = Theme.Text;
        Font = Theme.BaseFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.Window,
            Padding = new Padding(20, 16, 20, 16),
            Margin = Padding.Empty,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblPrompt = new Label
        {
            Text = "请按下键盘上的组合键（可包含 Ctrl / Shift / Alt），Esc 取消",
            AutoSize = true,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Window,
            Font = Theme.SmallFont,
            Margin = new Padding(0, 0, 0, 10),
        };
        _lblCurrentKey = new Label
        {
            Text = "当前：未按下",
            AutoSize = true,
            ForeColor = Theme.Accent,
            BackColor = Theme.Window,
            Font = Theme.SectionFont,
            Margin = new Padding(0, 4, 0, 0),
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Theme.Window,
            Margin = Padding.Empty,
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
            DialogResult = DialogResult.OK,
        };

        buttons.Controls.Add(btnCancel);
        buttons.Controls.Add(btnOk);
        layout.Controls.Add(lblPrompt, 0, 0);
        layout.Controls.Add(_lblCurrentKey, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);
        CancelButton = btnCancel;

        KeyDown += HotkeyCaptureForm_KeyDown;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.EnableDarkTitleBar(this);
    }

    private void HotkeyCaptureForm_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape && !e.Control && !e.Shift && !e.Alt)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }

        if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
            return;

        Control = e.Control;
        Shift = e.Shift;
        Alt = e.Alt;
        KeyCode = e.KeyCode;

        string hotkeyText = "";
        if (Control) hotkeyText += "Ctrl + ";
        if (Shift) hotkeyText += "Shift + ";
        if (Alt) hotkeyText += "Alt + ";
        hotkeyText += KeyCode.ToString();

        _lblCurrentKey.Text = "当前：" + hotkeyText;
        e.SuppressKeyPress = true;
        e.Handled = true;
    }

    public string ToHotkeyString()
    {
        if (KeyCode == Keys.None) return "";
        string result = "";
        if (Control) result += "Ctrl+";
        if (Shift) result += "Shift+";
        if (Alt) result += "Alt+";
        result += KeyCode.ToString();
        return result;
    }

    public void FromHotkeyString(string hotkeyStr)
    {
        Control = Shift = Alt = false;
        KeyCode = Keys.None;
        if (string.IsNullOrWhiteSpace(hotkeyStr)) return;

        string[] parts = hotkeyStr.Split('+');
        foreach (string part in parts)
        {
            string trim = part.Trim();
            if (trim.Equals("Ctrl", StringComparison.OrdinalIgnoreCase))
                Control = true;
            else if (trim.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                Shift = true;
            else if (trim.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                Alt = true;
            else if (Enum.TryParse(trim, true, out Keys key))
                KeyCode = key;
        }

        if (KeyCode != Keys.None)
        {
            string text = "";
            if (Control) text += "Ctrl + ";
            if (Shift) text += "Shift + ";
            if (Alt) text += "Alt + ";
            text += KeyCode.ToString();
            _lblCurrentKey.Text = "当前：" + text;
        }
    }
}
