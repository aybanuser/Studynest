using System.Drawing.Drawing2D;
using System.Globalization;

namespace StudyNest.ModernUI;

/// <summary>A small month calendar. Today is a purple circle; the arrows change the month.</summary>
internal sealed class MiniCalendar : Control
{
    private static readonly string[] Weekdays = ["Mo", "Tu", "We", "Th", "Fr", "Sa", "Su"];
    private const int RowHeight = 31;
    private const int GridTop = 72;

    private DateTime shown = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    public MiniCalendar()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
        Size = new Size(268, GridTop + RowHeight * 6 + 4);
    }

    private Rectangle PrevRect => new(Width - 76, 4, 34, 34);
    private Rectangle NextRect => new(Width - 40, 4, 34, 34);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = PrevRect.Contains(e.Location) || NextRect.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (PrevRect.Contains(e.Location)) { shown = shown.AddMonths(-1); Invalidate(); }
        else if (NextRect.Contains(e.Location)) { shown = shown.AddMonths(1); Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        ModernTheme.DrawText(g, shown.ToString("MMM yyyy", CultureInfo.CurrentCulture), ModernTheme.Ui(12.5f, FontStyle.Bold),
            ModernTheme.Primary, new RectangleF(4, 4, Width - 84, 34));
        ModernTheme.DrawText(g, Glyph.Left, ModernTheme.Icons(10), ModernTheme.Primary, PrevRect, StringAlignment.Center, StringAlignment.Center);
        ModernTheme.DrawText(g, Glyph.Right, ModernTheme.Icons(10), ModernTheme.Primary, NextRect, StringAlignment.Center, StringAlignment.Center);

        var colWidth = Width / 7f;
        for (var i = 0; i < 7; i++)
            ModernTheme.DrawText(g, Weekdays[i], ModernTheme.Ui(8.5f, FontStyle.Bold), ModernTheme.Muted,
                new RectangleF(i * colWidth, 44, colWidth, 22), StringAlignment.Center, StringAlignment.Center);

        // Monday is the first column, so Sunday (0) becomes 6.
        var offset = ((int)shown.DayOfWeek + 6) % 7;
        var days = DateTime.DaysInMonth(shown.Year, shown.Month);
        var today = DateTime.Today;
        for (var day = 1; day <= days; day++)
        {
            var index = offset + day - 1;
            var cell = new RectangleF(index % 7 * colWidth, GridTop + index / 7 * RowHeight, colWidth, RowHeight);
            var isToday = shown.Year == today.Year && shown.Month == today.Month && day == today.Day;
            if (isToday)
            {
                var circle = new RectangleF(cell.X + (cell.Width - 28) / 2, cell.Y + (cell.Height - 28) / 2, 28, 28);
                using var brush = new SolidBrush(ModernTheme.Primary);
                g.FillEllipse(brush, circle);
            }
            ModernTheme.DrawText(g, day.ToString(CultureInfo.InvariantCulture), ModernTheme.Ui(9.5f, isToday ? FontStyle.Bold : FontStyle.Regular),
                isToday ? Color.White : ModernTheme.Ink, cell, StringAlignment.Center, StringAlignment.Center);
        }
    }
}
