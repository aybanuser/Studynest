using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace StudyNest.ModernUI;

/// <summary>
/// A panel with rounded corners, an optional gradient, border and soft shadow.
/// Its background is transparent, so the corners show whatever is behind it.
/// ShadowSize reserves that much empty space around the card for the shadow.
/// </summary>
internal class RoundedPanel : Panel
{
    public RoundedPanel()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        BackColor = Color.Transparent;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Radius { get; set; } = 22;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Fill { get; set; } = Color.White;
    /// <summary>When set, the card fades from Fill to this color (diagonal gradient).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? FillEnd { get; set; }
    /// <summary>Color.Empty means no border.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color BorderColor { get; set; } = Color.Empty;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int ShadowSize { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var inset = ShadowSize;
        var rect = new RectangleF(inset, inset, Width - inset * 2 - 1, Height - inset * 2 - 1);
        if (rect.Width < 2 || rect.Height < 2) return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (inset > 0) ModernTheme.DrawShadow(g, rect, Radius, (int)(inset * 0.66), inset / 3f, 90);

        using var path = ModernTheme.RoundedRect(rect, Radius);
        if (FillEnd is { } end)
        {
            using var gradient = new LinearGradientBrush(rect, Fill, end, 60f);
            g.FillPath(gradient, path);
        }
        else
        {
            using var solid = new SolidBrush(Fill);
            g.FillPath(solid, path);
        }

        if (BorderColor != Color.Empty)
        {
            using var pen = new Pen(BorderColor);
            g.DrawPath(pen, path);
        }
    }
}

/// <summary>A FlowLayoutPanel whose background can be transparent (used for the sidebar notebook list).</summary>
internal sealed class TransparentFlow : FlowLayoutPanel
{
    public TransparentFlow()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }
}
