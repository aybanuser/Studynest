using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace StudyNest.ModernUI;

/// <summary>
/// One row in the purple sidebar. Set IconText for menu rows, or Badge (initials) for notebook rows.
/// The active row gets a soft white plate and, for menu rows, a small white bar on the left edge.
/// </summary>
internal sealed class SidebarItem : Control
{
    private bool hover;
    private bool active;
    private bool locked;

    public SidebarItem(string text)
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        // Solid (not transparent) so it can move with the sidebar without asking its parents to repaint behind it.
        BackColor = ModernTheme.ShellPurple;
        Cursor = Cursors.Hand;
        Size = new Size(220, 44);
        Text = text;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconText { get; set; } = "";
    /// <summary>Notebook initials, drawn in a small rounded square.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Badge { get; set; } = "";
    /// <summary>Show the white bar on the left edge when active.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Indicator { get; set; } = true;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Active { get => active; set { if (active == value) return; active = value; Invalidate(); } }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Locked { get => locked; set { if (locked == value) return; locked = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var plate = new RectangleF(10, 2, Width - 12, Height - 4);
        if (active || hover)
        {
            using var path = ModernTheme.RoundedRect(plate, 15);
            using var brush = new SolidBrush(Color.FromArgb(active ? 42 : 22, 255, 255, 255));
            g.FillPath(brush, path);
        }
        if (active && Indicator)
        {
            using var bar = ModernTheme.RoundedRect(new RectangleF(-6, (Height - 24) / 2f, 10, 24), 5);
            g.FillPath(Brushes.White, bar);
        }

        var fore = active ? Color.White : ModernTheme.SidebarText;
        if (Badge.Length > 0)
        {
            var badge = new RectangleF(20, (Height - 28) / 2f, 28, 28);
            using var path = ModernTheme.RoundedRect(badge, 9);
            using var brush = new SolidBrush(Color.FromArgb(active ? 80 : 44, 255, 255, 255));
            g.FillPath(brush, path);
            ModernTheme.DrawText(g, Badge, ModernTheme.Ui(8.5f, FontStyle.Bold), Color.White, badge, StringAlignment.Center, StringAlignment.Center);
        }
        else if (IconText.Length > 0)
        {
            ModernTheme.DrawText(g, IconText, ModernTheme.Icons(12), fore, new RectangleF(20, 0, 28, Height), StringAlignment.Center, StringAlignment.Center);
        }

        var textRight = locked ? 40 : 16;
        ModernTheme.DrawText(g, Text, ModernTheme.Ui(10.5f, active ? FontStyle.Bold : FontStyle.Regular), fore,
            new RectangleF(60, 0, Width - 60 - textRight, Height));
        if (locked)
            ModernTheme.DrawText(g, Glyph.Lock, ModernTheme.Icons(10), fore, new RectangleF(Width - 40, 0, 24, Height), StringAlignment.Center, StringAlignment.Center);
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
}
