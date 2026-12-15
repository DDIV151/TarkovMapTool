using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace TarkovMapTool.UI;

/// <summary>深色扁平主题：统一配色、字体与常用绘制辅助。</summary>
public static class Theme
{
    // 背景层级
    public static readonly Color Window = Color.FromArgb(17, 19, 24);        // 主背景
    public static readonly Color Sidebar = Color.FromArgb(21, 24, 30);       // 状态栏/侧边
    public static readonly Color Surface = Color.FromArgb(25, 28, 35);       // 卡片
    public static readonly Color SurfaceRaised = Color.FromArgb(32, 36, 45); // 按钮/浮起
    public static readonly Color SurfaceHover = Color.FromArgb(41, 46, 58);
    public static readonly Color InputBackground = Color.FromArgb(18, 21, 27);

    // 边框
    public static readonly Color Border = Color.FromArgb(45, 51, 63);
    public static readonly Color BorderStrong = Color.FromArgb(64, 72, 88);

    // 文字
    public static readonly Color Text = Color.FromArgb(232, 235, 242);
    public static readonly Color TextMuted = Color.FromArgb(148, 156, 172);
    public static readonly Color TextDisabled = Color.FromArgb(96, 104, 118);

    // 强调与语义色
    public static readonly Color Accent = Color.FromArgb(76, 141, 255);
    public static readonly Color AccentHover = Color.FromArgb(104, 160, 255);
    public static readonly Color AccentPressed = Color.FromArgb(60, 118, 224);
    public static readonly Color AccentText = Color.FromArgb(255, 255, 255);
    public static readonly Color Success = Color.FromArgb(74, 201, 128);
    public static readonly Color Warning = Color.FromArgb(230, 178, 70);
    public static readonly Color Danger = Color.FromArgb(240, 96, 96);
    public static readonly Color DangerHover = Color.FromArgb(255, 118, 118);
    public static readonly Color DangerPressed = Color.FromArgb(200, 76, 76);
    public static readonly Color Selected = Color.FromArgb(38, 58, 92);

    // 字体（按点数创建，随系统 DPI 自动缩放物理尺寸）
    public static readonly Font BaseFont = new("Microsoft YaHei UI", 9f);
    public static readonly Font SmallFont = new("Microsoft YaHei UI", 8.25f);
    public static readonly Font SectionFont = new("Microsoft YaHei UI", 10f, FontStyle.Bold);
    public static readonly Font TitleFont = new("Microsoft YaHei UI", 16f, FontStyle.Bold);
    public static readonly Font HintFont = new("Microsoft YaHei UI", 9f);

    public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int diameter = Math.Max(1, radius * 2);
        var path = new GraphicsPath();
        if (bounds.Width <= 0 || bounds.Height <= 0) return path;

        if (radius <= 0)
        {
            path.AddRectangle(bounds);
            return path;
        }

        var arc = new Rectangle(bounds.Location, new Size(diameter, diameter));
        path.AddArc(arc, 180, 90);
        arc.X = bounds.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = bounds.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = bounds.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>给窗体启用 Windows 深色标题栏（Win10 2004+ / Win11）。</summary>
    public static void EnableDarkTitleBar(Form form)
    {
        if (!form.IsHandleCreated) return;
        try
        {
            int enabled = 1;
            // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE（较新系统），19 为旧版本属性编号
            if (DwmSetWindowAttribute(form.Handle, 20, ref enabled, sizeof(int)) != 0)
                DwmSetWindowAttribute(form.Handle, 19, ref enabled, sizeof(int));
        }
        catch
        {
            // 旧系统不支持时忽略，保持默认标题栏
        }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>给右键菜单套用深色配色。</summary>
    public static void StyleContextMenu(ContextMenuStrip menu)
    {
        menu.Renderer = new ToolStripProfessionalRenderer(new DarkColorTable());
        menu.BackColor = SurfaceRaised;
        menu.ForeColor = Text;
    }
}

/// <summary>ToolStrip 深色配色表。</summary>
public sealed class DarkColorTable : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Theme.SurfaceRaised;
    public override Color ImageMarginGradientBegin => Theme.SurfaceRaised;
    public override Color ImageMarginGradientMiddle => Theme.SurfaceRaised;
    public override Color ImageMarginGradientEnd => Theme.SurfaceRaised;
    public override Color MenuBorder => Theme.BorderStrong;
    public override Color MenuItemBorder => Theme.Accent;
    public override Color MenuItemSelected => Theme.SurfaceHover;
    public override Color MenuItemSelectedGradientBegin => Theme.SurfaceHover;
    public override Color MenuItemSelectedGradientEnd => Theme.SurfaceHover;
    public override Color MenuItemPressedGradientBegin => Theme.SurfaceHover;
    public override Color MenuItemPressedGradientEnd => Theme.SurfaceHover;
    public override Color SeparatorDark => Theme.Border;
    public override Color SeparatorLight => Theme.Border;
    public override Color ToolStripBorder => Theme.BorderStrong;
}
