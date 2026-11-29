using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace StudyNest.ModernUI;

/// <summary>
/// A pastel gradient card for one page (like the course cards in the reference).
/// The selected card lifts up with a shadow. AddMode draws the dashed "+" card instead.
/// </summary>
internal sealed class PageCard : Control
{
    private bool hover;
    private bool selected;

    public PageCard()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Size = new Size(240, 118);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Preview { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Locked { get; set; }
    /// <summary>Picks the pastel color (0, 1, 2, then repeats).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int PaletteIndex { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AddMode { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected { get => selected; set { selected = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var inner = new RectangleF(4, 2, Width - 9, Height - 16);
        if (inner.Width < 10 || inner.Height < 10) return;

        if (AddMode)
        {
            using var addPath = ModernTheme.RoundedRect(inner, 20);
            using var addFill = new SolidBrush(hover ? ModernTheme.LavenderDeep : ModernTheme.Lavender);
            g.FillPath(addFill, addPath);
            using var dashed = new Pen(Color.FromArgb(130, ModernTheme.Primary), 1.5f) { DashStyle = DashStyle.Dash };
            g.DrawPath(dashed, addPath);
            ModernTheme.DrawText(g, Glyph.Add, ModernTheme.Icons(16), ModernTheme.Primary, inner, StringAlignment.Center, StringAlignment.Center);
            return;
        }

        var raised = selected || hover;
        if (raised) ModernTheme.DrawShadow(g, inner, 20, 9, 5, selected ? 80 : 50);

        var i = Math.Abs(PaletteIndex) % ModernTheme.CardTop.Length;
        using var path = ModernTheme.RoundedRect(inner, 20);
        using (var brush = new LinearGradientBrush(inner, ModernTheme.CardTop[i], ModernTheme.CardBottom[i], 35f))
            g.FillPath(brush, path);

        // A big faint circle in the corner adds depth, clipped to the card shape.
        g.SetClip(path);
        using (var circle = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
            g.FillEllipse(circle, inner.Right - 70, inner.Y - 40, 110, 110);
        g.ResetClip();

        if (selected)
        {
            using var pen = new Pen(Color.FromArgb(170, ModernTheme.CardAccents[i]), 1.5f);
            g.DrawPath(pen, path);
        }

        const int pad = 16;
        var titleRight = Locked ? 40 : pad;
        ModernTheme.DrawText(g, Title, ModernTheme.Ui(11, FontStyle.Bold), ModernTheme.Ink,
            new RectangleF(inner.X + pad, inner.Y + 10, inner.Width - pad - titleRight, 26));
        if (Locked)
            ModernTheme.DrawText(g, Glyph.Lock, ModernTheme.Icons(10), ModernTheme.Muted,
                new RectangleF(inner.Right - 38, inner.Y + 10, 22, 26), StringAlignment.Center, StringAlignment.Center);

        var preview = (Preview ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        ModernTheme.DrawText(g, preview, ModernTheme.Ui(9), ModernTheme.Muted,
            new RectangleF(inner.X + pad, inner.Y + 38, inner.Width - pad * 2 - 40, 40), StringAlignment.Near, StringAlignment.Near, wrap: true);

        var arrow = new RectangleF(inner.Right - 14 - 30, inner.Bottom - 12 - 30, 30, 30);
        using (var arrowBrush = new SolidBrush(ModernTheme.CardAccents[i]))
            g.FillEllipse(arrowBrush, arrow);
        ModernTheme.DrawText(g, Glyph.Right, ModernTheme.Icons(9), Color.White, arrow, StringAlignment.Center, StringAlignment.Center);
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
}
