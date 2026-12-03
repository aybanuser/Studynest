using System.Drawing.Drawing2D;

namespace StudyNest.ModernUI;

/// <summary>A small white pill showing one reminder, with an "x" on the right to delete it.</summary>
internal sealed class ReminderRow : Control
{
    private bool hoverDelete;

    public ReminderRow(string text)
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = ModernTheme.Lavender; // solid, same as the right panel, so it never needs a parent repaint
        Size = new Size(280, 36);
        Text = text;
    }

    /// <summary>Raised when the "x" is clicked.</summary>
    public event EventHandler? DeleteClicked;

    private Rectangle DeleteRect => new(Width - 36, 0, 36, Height);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = ModernTheme.RoundedRect(rect, Height / 2f))
        {
            g.FillPath(Brushes.White, path);
            using var pen = new Pen(ModernTheme.Line);
            g.DrawPath(pen, path);
        }

        using (var dot = new SolidBrush(ModernTheme.CardAccents[2]))
            g.FillEllipse(dot, 14, Height / 2f - 4, 8, 8);

        ModernTheme.DrawText(g, Text, ModernTheme.Ui(9.5f), ModernTheme.Ink, new RectangleF(32, 0, Width - 32 - 38, Height));
        ModernTheme.DrawText(g, "\uE711", ModernTheme.Icons(8.5f), hoverDelete ? ModernTheme.Danger : ModernTheme.Muted,
            DeleteRect, StringAlignment.Center, StringAlignment.Center);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var over = DeleteRect.Contains(e.Location);
        if (over == hoverDelete) return;
        hoverDelete = over;
        Cursor = over ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hoverDelete = false;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && DeleteRect.Contains(e.Location))
            DeleteClicked?.Invoke(this, EventArgs.Empty);
    }
}
