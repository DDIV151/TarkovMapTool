using System.Drawing.Drawing2D;

namespace TarkovMapTool.UI;

public enum ButtonVariant
{
    Primary,
    Secondary,
    Danger,
}

/// <summary>圆角深色按钮，支持主色 / 次要 / 危险三种样式。</summary>
public sealed class ThemedButton : Button
{
    private ButtonVariant _variant = ButtonVariant.Secondary;
    private bool _hover;
    private bool _pressed;
    private Color _backdrop = Theme.Surface;

    public ButtonVariant Variant
    {
        get => _variant;
        set
        {
            if (_variant == value) return;
            _variant = value;
            Invalidate();
        }
    }

    /// <summary>按钮圆角外侧露出的背景色（所在容器背景）。</summary>
    public Color Backdrop
    {
        get => _backdrop;
        set
        {
            if (_backdrop == value) return;
            _backdrop = value;
            Invalidate();
        }
    }

    public ThemedButton()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);

        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Font = Theme.BaseFont;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
        Height = 32;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        _pressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _pressed = false;
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        _hover = false;
        _pressed = false;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(_backdrop);

        Color background;
        Color foreground;
        Color border;

        if (!Enabled)
        {
            background = Theme.SurfaceRaised;
            foreground = Theme.TextDisabled;
            border = Theme.Border;
        }
        else
        {
            switch (_variant)
            {
                case ButtonVariant.Primary:
                    background = _pressed ? Theme.AccentPressed : _hover ? Theme.AccentHover : Theme.Accent;
                    foreground = Theme.AccentText;
                    border = background;
                    break;
                case ButtonVariant.Danger:
                    background = _pressed ? Theme.DangerPressed : _hover ? Theme.DangerHover : Theme.Danger;
                    foreground = Color.White;
                    border = background;
                    break;
                default:
                    background = _pressed ? Theme.SurfaceRaised : _hover ? Theme.SurfaceHover : Theme.SurfaceRaised;
                    foreground = Theme.Text;
                    border = _hover ? Theme.BorderStrong : Theme.Border;
                    break;
            }
        }

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using GraphicsPath path = Theme.RoundedRect(rect, 6);
        using (var brush = new SolidBrush(background))
            g.FillPath(brush, path);
        using (var pen = new Pen(border, 1f))
            g.DrawPath(pen, path);

        if (Focused && ShowFocusCues && Enabled)
        {
            var focusRect = Rectangle.Inflate(rect, -2, -2);
            using GraphicsPath focusPath = Theme.RoundedRect(focusRect, 5);
            using var focusPen = new Pen(Theme.Accent, 1.5f);
            g.DrawPath(focusPen, focusPath);
        }

        TextRenderer.DrawText(
            g, Text, Font, ClientRectangle, foreground,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>圆角卡片容器。</summary>
public sealed class CardPanel : Panel
{
    public Color Fill { get; set; } = Theme.Surface;
    public Color BorderColor { get; set; } = Theme.Border;
    public Color Backdrop { get; set; } = Theme.Window;
    public int CornerRadius { get; set; } = 12;

    public CardPanel()
    {
        SetStyle(ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Backdrop);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        if (rect.Width <= 0 || rect.Height <= 0) return;

        using GraphicsPath path = Theme.RoundedRect(rect, CornerRadius);
        using (var fill = new SolidBrush(Fill))
            g.FillPath(fill, path);
        using (var pen = new Pen(BorderColor, 1f))
            g.DrawPath(pen, path);
    }
}

/// <summary>自绘深色列表：支持主文字 + 第二行状态文字 + 状态颜色。</summary>
public sealed class DarkListBox : ListBox
{
    public Func<object, string>? PrimaryText { get; set; }
    public Func<object, string>? SecondaryText { get; set; }
    public Func<object, Color>? SecondaryColor { get; set; }
    public Func<object, string>? RightText { get; set; }
    public Func<object, Color>? RightColor { get; set; }
    public int PaddingLeft { get; set; } = 14;

    public DarkListBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        BackColor = Theme.InputBackground;
        ForeColor = Theme.Text;
        IntegralHeight = false;
        ItemHeight = Math.Max(40, (int)(Font.Height * 2.8));
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;

        Graphics g = e.Graphics;
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Rectangle bounds = e.Bounds;

        using (var background = new SolidBrush(selected ? Theme.Selected : BackColor))
            g.FillRectangle(background, bounds);

        object? item = Items[e.Index];
        if (item == null) return;
        string primary = PrimaryText != null ? PrimaryText(item) : item.ToString() ?? "";
        string? secondary = SecondaryText?.Invoke(item);

        if (secondary == null)
        {
            int rightWidth = 0;
            string? right = RightText?.Invoke(item);
            int rightPadding = 14;
            if (!string.IsNullOrEmpty(right))
            {
                Size rightSize = TextRenderer.MeasureText(right, Font);
                rightWidth = rightSize.Width;
                var rightRect = new Rectangle(bounds.Right - rightPadding - rightWidth, bounds.Y, rightWidth, bounds.Height);
                TextRenderer.DrawText(
                    g, right, Font, rightRect,
                    RightColor?.Invoke(item) ?? Theme.TextMuted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPrefix);
            }

            var textRect = new Rectangle(
                bounds.X + PaddingLeft, bounds.Y,
                Math.Max(10, bounds.Width - PaddingLeft - 10 - (rightWidth > 0 ? rightWidth + 12 : 0)),
                bounds.Height);
            TextRenderer.DrawText(
                g, primary, Font, textRect,
                selected ? Color.White : ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        else
        {
            int textHeight = Font.Height;
            int primaryTop = bounds.Y + Math.Max(4, (bounds.Height - textHeight * 2 - 4) / 2);
            var primaryRect = new Rectangle(bounds.X + PaddingLeft, primaryTop, bounds.Width - PaddingLeft - 10, textHeight + 2);
            TextRenderer.DrawText(
                g, primary, Font, primaryRect,
                selected ? Color.White : ForeColor,
                TextFormatFlags.Left | TextFormatFlags.Top |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            var secondaryRect = new Rectangle(bounds.X + PaddingLeft, primaryRect.Bottom + 1, bounds.Width - PaddingLeft - 10, Theme.SmallFont.Height + 2);
            TextRenderer.DrawText(
                g, secondary, Theme.SmallFont, secondaryRect,
                SecondaryColor?.Invoke(item) ?? Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.Top |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
