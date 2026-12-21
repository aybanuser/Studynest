using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace StudyNest.ModernUI;

/// <summary>Icon characters from the "Segoe MDL2 Assets" font that ships with Windows 10 and 11.</summary>
internal static class Glyph
{
    public const string Home = "\uE80F", Search = "\uE721", Add = "\uE710", Lock = "\uE72E", Unlock = "\uE785";
    public const string Trash = "\uE74D", Edit = "\uE70F", View = "\uE890", Star = "\uE734", Menu = "\uE700";
    public const string Left = "\uE76B", Right = "\uE76C", Undo = "\uE7A7";
}

/// <summary>Colors, fonts and small drawing helpers shared by every ModernUI control.</summary>
internal static class ModernTheme
{
    // ---- Colors (same purple family as your old Theme.cs, softened) ----
    public static readonly Color Ink = Color.FromArgb(46, 42, 82);
    public static readonly Color Muted = Color.FromArgb(128, 124, 156);
    public static readonly Color Primary = Color.FromArgb(94, 81, 183);
    public static readonly Color PrimaryHover = Color.FromArgb(112, 99, 200);
    public static readonly Color PrimaryDeep = Color.FromArgb(76, 64, 160);
    public static readonly Color ShellPurple = Color.FromArgb(91, 78, 177);
    public static readonly Color Lavender = Color.FromArgb(245, 242, 255);
    public static readonly Color LavenderDeep = Color.FromArgb(236, 231, 252);
    public static readonly Color Line = Color.FromArgb(232, 227, 246);
    public static readonly Color SidebarText = Color.FromArgb(214, 210, 240);
    public static readonly Color Danger = Color.FromArgb(200, 70, 100);
    public static readonly Color MenuHover = Color.FromArgb(236, 231, 252);

    // Pastel page cards cycle through lavender -> violet -> pink (like the reference).
    public static readonly Color[] CardTop = [Color.FromArgb(241, 238, 255), Color.FromArgb(247, 236, 255), Color.FromArgb(255, 239, 244)];
    public static readonly Color[] CardBottom = [Color.FromArgb(229, 225, 252), Color.FromArgb(236, 223, 252), Color.FromArgb(251, 224, 235)];
    public static readonly Color[] CardAccents = [Color.FromArgb(94, 81, 183), Color.FromArgb(171, 104, 214), Color.FromArgb(232, 96, 134)];

    // ---- Fonts (cached so we never create the same font twice) ----
    private static readonly Dictionary<(string, float, FontStyle), Font> FontCache = new();

    private static Font GetFont(string family, float size, FontStyle style)
    {
        var key = (family, size, style);
        if (!FontCache.TryGetValue(key, out var font))
            FontCache[key] = font = new Font(family, size, style);
        return font;
    }

    /// <summary>The normal UI font.</summary>
    public static Font Ui(float size, FontStyle style = FontStyle.Regular) => GetFont("Segoe UI", size, style);

    /// <summary>The icon font. Draw a Glyph.* string with it.</summary>
    public static Font Icons(float size) => GetFont("Segoe MDL2 Assets", size, FontStyle.Regular);

    // ---- Drawing helpers ----

    public static void StyleContextMenu(ContextMenuStrip menu)
    {
        menu.Font = Ui(10);
        menu.BackColor = Color.White;
        menu.ForeColor = Ink;
        menu.Padding = new Padding(4);
        menu.RenderMode = ToolStripRenderMode.Professional;
        menu.Renderer = new AccentMenuRenderer();
        foreach (ToolStripItem item in menu.Items)
        {
            item.BackColor = Color.White;
            item.ForeColor = Ink;
        }
    }

    private sealed class AccentMenuRenderer : ToolStripProfessionalRenderer
    {
        public AccentMenuRenderer() : base(new AccentMenuColors()) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected ? Primary : Ink;
            base.OnRenderItemText(e);
        }
    }

    private sealed class AccentMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Color.White;
        public override Color MenuItemSelected => MenuHover;
        public override Color MenuItemSelectedGradientBegin => MenuHover;
        public override Color MenuItemSelectedGradientEnd => MenuHover;
        public override Color MenuItemBorder => Line;
        public override Color MenuItemPressedGradientBegin => Primary;
        public override Color MenuItemPressedGradientMiddle => Primary;
        public override Color MenuItemPressedGradientEnd => PrimaryHover;
        public override Color ImageMarginGradientBegin => Color.White;
        public override Color ImageMarginGradientMiddle => Color.White;
        public override Color ImageMarginGradientEnd => Color.White;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Color.White;
    }

    /// <summary>A rectangle with round corners as a path you can fill or outline.</summary>
    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>A soft purple drop shadow made of stacked, nearly-transparent rounded rectangles.</summary>
    public static void DrawShadow(Graphics g, RectangleF rect, float radius, int spread, float offsetY, int strength)
    {
        if (spread < 1) return;
        var alpha = Math.Max(1, strength / spread);
        for (var i = spread; i >= 1; i--)
        {
            var r = new RectangleF(rect.X - i, rect.Y - i + offsetY, rect.Width + i * 2, rect.Height + i * 2);
            using var path = RoundedRect(r, radius + i);
            using var brush = new SolidBrush(Color.FromArgb(alpha, 70, 52, 150));
            g.FillPath(brush, path);
        }
    }

    /// <summary>Draws one line of text (or an icon glyph) inside a rectangle.</summary>
    public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect,
        StringAlignment horizontal = StringAlignment.Near, StringAlignment vertical = StringAlignment.Center, bool wrap = false)
    {
        if (string.IsNullOrEmpty(text) || rect.Width <= 0 || rect.Height <= 0) return;
        using var brush = new SolidBrush(color);
        using var format = new StringFormat
        {
            Alignment = horizontal,
            LineAlignment = vertical,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = wrap ? StringFormatFlags.LineLimit : StringFormatFlags.NoWrap
        };
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.DrawString(text, font, brush, rect, format);
    }

    /// <summary>Mixes a color toward white. amount 0 = same color, 1 = white.</summary>
    public static Color Lighten(Color c, float amount) => Color.FromArgb(
        c.A,
        (int)(c.R + (255 - c.R) * amount),
        (int)(c.G + (255 - c.G) * amount),
        (int)(c.B + (255 - c.B) * amount));
}
