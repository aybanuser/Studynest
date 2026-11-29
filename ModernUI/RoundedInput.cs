using System.Drawing.Drawing2D;
using System.ComponentModel;

namespace StudyNest.ModernUI;

/// <summary>
/// A pill-shaped single-line text box with an optional icon on the left.
/// It wraps a normal TextBox (available as Box) so typing, selection and passwords work as usual.
/// </summary>
internal sealed class RoundedInput : Control
{
    private readonly TextBox box;
    private readonly string iconText;
    private Color fill = ModernTheme.Lavender;
    private bool focused;

    public RoundedInput(string iconText = "")
    {
        this.iconText = iconText;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;

        // The box must exist before Size is set, because setting Size triggers OnResize -> LayoutBox.
        box = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Font = ModernTheme.Ui(11),
            ForeColor = ModernTheme.Ink,
            BackColor = fill
        };
        box.Enter += (_, _) => { focused = true; Invalidate(); };
        box.Leave += (_, _) => { focused = false; Invalidate(); };
        Controls.Add(box);
        Size = new Size(260, 42);
        LayoutBox();
    }

    public TextBox Box => box;

    /// <summary>The text in the box.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Value { get => box.Text; set => box.Text = value; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string PlaceholderText { get => box.PlaceholderText; set => box.PlaceholderText = value; }

    /// <summary>true = show dots instead of the letters.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Password { get => box.UseSystemPasswordChar; set => box.UseSystemPasswordChar = value; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color Fill { get => fill; set { fill = value; box.BackColor = value; Invalidate(); } }

    /// <summary>Raised whenever the text changes.</summary>
    public event EventHandler? ValueChanged
    {
        add => box.TextChanged += value;
        remove => box.TextChanged -= value;
    }

    /// <summary>Raised when a key is pressed inside the box (used for the Enter key).</summary>
    public new event KeyEventHandler? KeyDown
    {
        add => box.KeyDown += value;
        remove => box.KeyDown -= value;
    }

    private void LayoutBox()
    {
        var left = iconText.Length > 0 ? 44 : 18;
        box.Width = Math.Max(10, Width - left - 16);
        box.Location = new Point(left, Math.Max(0, (Height - box.Height) / 2));
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutBox();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        box.Focus();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = ModernTheme.RoundedRect(rect, Height / 2f);
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
        using var pen = new Pen(focused ? ModernTheme.Primary : ModernTheme.Line, focused ? 1.5f : 1f);
        g.DrawPath(pen, path);

        if (iconText.Length > 0)
            ModernTheme.DrawText(g, iconText, ModernTheme.Icons(11), ModernTheme.Muted, new RectangleF(14, 0, 24, Height), StringAlignment.Center, StringAlignment.Center);
    }
}
