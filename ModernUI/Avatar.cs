using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace StudyNest.ModernUI;

/// <summary>A gradient circle with a letter (or an icon) in the middle.</summary>
internal sealed class Avatar : Control
{
    public Avatar(int diameter = 40)
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
        Size = new Size(diameter, diameter);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Letter { get; set; } = "";
    /// <summary>If set, this icon (a Glyph.* value) is drawn instead of the letter.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconText { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Fill { get; set; } = ModernTheme.Primary;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Fore { get; set; } = Color.White;

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (rect.Width < 2 || rect.Height < 2) return;
        using (var brush = new LinearGradientBrush(rect, ModernTheme.Lighten(Fill, 0.18f), Fill, 45f))
            g.FillEllipse(brush, rect);

        if (IconText.Length > 0)
            ModernTheme.DrawText(g, IconText, ModernTheme.Icons(Width * 0.34f), Fore, rect, StringAlignment.Center, StringAlignment.Center);
        else
            ModernTheme.DrawText(g, Letter, ModernTheme.Ui(Width * 0.30f, FontStyle.Bold), Fore, rect, StringAlignment.Center, StringAlignment.Center);
    }
}

/// <summary>A row with a colored letter circle, a title and a small subtitle. Used in the right-hand panel.</summary>
internal sealed class ListRow : Control
{
    private bool hover;
    private bool hoverable = true;

    public ListRow()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Size = new Size(268, 52);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Letter { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Title { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Subtitle { get; set; } = "";
    /// <summary>Picks the circle color (0, 1, 2, then repeats).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int AccentIndex { get; set; }

    /// <summary>false = no hover highlight and no hand cursor (used for the profile row).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Hoverable
    {
        get => hoverable;
        set { hoverable = value; Cursor = value ? Cursors.Hand : Cursors.Default; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (hoverable && hover)
        {
            using var plate = ModernTheme.RoundedRect(new RectangleF(0, 0, Width - 1, Height - 1), 16);
            g.FillPath(Brushes.White, plate);
        }

        var accent = ModernTheme.CardAccents[Math.Abs(AccentIndex) % ModernTheme.CardAccents.Length];
        var circle = new RectangleF(6, (Height - 40) / 2f, 40, 40);
        using (var brush = new LinearGradientBrush(circle, ModernTheme.Lighten(accent, 0.2f), accent, 45f))
            g.FillEllipse(brush, circle);
        ModernTheme.DrawText(g, Letter, ModernTheme.Ui(11, FontStyle.Bold), Color.White, circle, StringAlignment.Center, StringAlignment.Center);

        ModernTheme.DrawText(g, Title, ModernTheme.Ui(10, FontStyle.Bold), ModernTheme.Ink, new RectangleF(56, 7, Width - 62, 20));
        ModernTheme.DrawText(g, Subtitle, ModernTheme.Ui(8.5f), ModernTheme.Muted, new RectangleF(56, 27, Width - 62, 18));
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
}
