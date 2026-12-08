using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace StudyNest.ModernUI;

internal enum PillStyle
{
    /// <summary>Solid purple, white text. For the main action.</summary>
    Filled,
    /// <summary>Soft lavender with purple text. For toolbar buttons.</summary>
    Soft,
    /// <summary>White with a thin border.</summary>
    Outline,
    /// <summary>Translucent white. For buttons on the purple sidebar.</summary>
    Glass,
    /// <summary>No background until hovered.</summary>
    Ghost,
    /// <summary>Solid red, white text. Only for actions that destroy data and can't be undone.</summary>
    Danger
}

/// <summary>A rounded, pill-shaped button with an optional icon. Works like a normal Button (Click event).</summary>
internal sealed class PillButton : Control
{
    private bool hover;
    private bool pressed;
    private bool autoFit = true;
    private int minWidth;
    private string iconText = "";
    private PillStyle style;

    public PillButton(string text, string iconText = "", PillStyle style = PillStyle.Soft)
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        Font = ModernTheme.Ui(10);
        Size = new Size(80, 36);
        AccessibleRole = AccessibleRole.PushButton;
        this.iconText = iconText;
        this.style = style;
        Text = text;
        Fit();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public PillStyle Style { get => style; set { style = value; Invalidate(); } }

    /// <summary>An icon (use a Glyph.* value) drawn before the text.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string IconText { get => iconText; set { iconText = value; Fit(); Invalidate(); } }

    /// <summary>The button never gets narrower than this.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int MinWidth { get => minWidth; set { minWidth = value; Fit(); } }

    /// <summary>true = width follows the text. Set false when you give the button a fixed Size.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AutoFit { get => autoFit; set { autoFit = value; Fit(); } }

    public void PerformClick() => OnClick(EventArgs.Empty);

    private void Fit()
    {
        if (!autoFit) return;
        var hasText = !string.IsNullOrEmpty(Text);
        var textWidth = hasText
            ? TextRenderer.MeasureText(Text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width + 6
            : 0;
        int width;
        if (iconText.Length > 0) width = hasText ? 14 + 20 + 2 + textWidth + 14 : 40;
        else width = textWidth + 36;
        Width = Math.Max(Math.Max(minWidth, 36), width);
    }

    private (Color fill, Color border, Color fore) Palette() => style switch
    {
        PillStyle.Filled => (pressed ? ModernTheme.PrimaryDeep : hover ? ModernTheme.PrimaryHover : ModernTheme.Primary, Color.Empty, Color.White),
        PillStyle.Soft => (hover ? ModernTheme.LavenderDeep : ModernTheme.Lavender, Color.Empty, ModernTheme.Primary),
        PillStyle.Outline => (hover ? ModernTheme.Lavender : Color.White, ModernTheme.Line, ModernTheme.Ink),
        // Red that darkens on hover and darkens more while pressed (same idea as Filled).
        PillStyle.Danger => (pressed ? Color.FromArgb(156, 44, 72) : hover ? Color.FromArgb(178, 56, 86) : ModernTheme.Danger, Color.Empty, Color.White),
        PillStyle.Glass => (Color.FromArgb(hover ? 70 : 40, 255, 255, 255), Color.Empty, Color.White),
        _ => (hover ? ModernTheme.Lavender : Color.Transparent, Color.Empty, ModernTheme.Ink)
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        var (fill, border, fore) = Palette();

        using (var path = ModernTheme.RoundedRect(rect, Height / 2f))
        {
            using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
            if (border != Color.Empty)
            {
                using var pen = new Pen(border);
                g.DrawPath(pen, path);
            }
            if (Focused && ShowFocusCues)
            {
                using var ring = new Pen(Color.FromArgb(140, ModernTheme.Primary), 2f);
                g.DrawPath(ring, path);
            }
        }

        var hasText = !string.IsNullOrEmpty(Text);
        if (iconText.Length > 0)
        {
            var iconRect = hasText ? new RectangleF(14, 0, 20, Height) : new RectangleF(0, 0, Width, Height);
            ModernTheme.DrawText(g, iconText, ModernTheme.Icons(10.5f), fore, iconRect, StringAlignment.Center, StringAlignment.Center);
        }
        if (hasText)
        {
            var left = iconText.Length > 0 ? 36 : 0;
            var right = iconText.Length > 0 ? 12 : 0;
            ModernTheme.DrawText(g, Text, Font, fore, new RectangleF(left, 0, Width - left - right, Height), StringAlignment.Center, StringAlignment.Center);
        }
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); Invalidate(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Fit(); Invalidate(); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode != Keys.Space) return;
        e.Handled = true;
        PerformClick();
    }
}