using System.Drawing.Drawing2D;
using System.Globalization;

namespace StudyNest.ModernUI;

/// <summary>
/// A small month calendar. Today is a purple circle, the picked date has a purple ring,
/// and a small pink dot under a day means it has a reminder. The arrows change the month.
/// </summary>
internal sealed class MiniCalendar : Control
{
    private static readonly string[] Weekdays = ["Mo", "Tu", "We", "Th", "Fr", "Sa", "Su"];
    private const int RowHeight = 31;
    private const int GridTop = 72;

    private DateTime shown = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime selectedDate = DateTime.Today;

    public MiniCalendar()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
        Size = new Size(268, GridTop + RowHeight * 6 + 4);
    }

    /// <summary>The date the user clicked (today until they click another one).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public DateTime SelectedDate
    {
        get => selectedDate;
        set { selectedDate = value.Date; Invalidate(); }
    }

    /// <summary>Tells the calendar which days get a reminder dot.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Func<DateTime, bool>? HasReminder { get; set; }

    public event EventHandler? SelectedDateChanged;

    private Rectangle PrevRect => new(Width - 76, 4, 34, 34);
    private Rectangle NextRect => new(Width - 40, 4, 34, 34);

    /// <summary>The date under a mouse position, or null if it is not on a day of the shown month.</summary>
    private DateTime? DayAt(Point p)
    {
        if (p.Y < GridTop) return null;
        var col = (int)(p.X / (Width / 7f));
        var row = (p.Y - GridTop) / RowHeight;
        if (col is < 0 or > 6 || row is < 0 or > 5) return null;
        var day = row * 7 + col - ((int)shown.DayOfWeek + 6) % 7 + 1;
        return day >= 1 && day <= DateTime.DaysInMonth(shown.Year, shown.Month)
            ? new DateTime(shown.Year, shown.Month, day)
            : null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = PrevRect.Contains(e.Location) || NextRect.Contains(e.Location) || DayAt(e.Location) is not null
            ? Cursors.Hand
            : Cursors.Default;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        if (PrevRect.Contains(e.Location)) { shown = shown.AddMonths(-1); Invalidate(); return; }
        if (NextRect.Contains(e.Location)) { shown = shown.AddMonths(1); Invalidate(); return; }

        if (DayAt(e.Location) is not { } picked || picked == selectedDate) return;
        selectedDate = picked;
        Invalidate();
        SelectedDateChanged?.Invoke(this, EventArgs.Empty);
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
            var date = new DateTime(shown.Year, shown.Month, day);
            var index = offset + day - 1;
            var cell = new RectangleF(index % 7 * colWidth, GridTop + index / 7 * RowHeight, colWidth, RowHeight);
            var circle = new RectangleF(cell.X + (cell.Width - 28) / 2, cell.Y + (cell.Height - 28) / 2, 28, 28);
            var isToday = date == today;
            var isSelected = date == selectedDate;

            if (isToday)
            {
                using var brush = new SolidBrush(ModernTheme.Primary);
                g.FillEllipse(brush, circle);
            }
            else if (isSelected)
            {
                using var ring = new Pen(ModernTheme.Primary, 1.6f);
                g.DrawEllipse(ring, circle);
            }

            ModernTheme.DrawText(g, day.ToString(CultureInfo.InvariantCulture), ModernTheme.Ui(9.5f, isToday || isSelected ? FontStyle.Bold : FontStyle.Regular),
                isToday ? Color.White : ModernTheme.Ink, cell, StringAlignment.Center, StringAlignment.Center);

            if (HasReminder?.Invoke(date) == true)
            {
                using var dot = new SolidBrush(isToday ? Color.White : ModernTheme.CardAccents[2]);
                g.FillEllipse(dot, cell.X + cell.Width / 2 - 2, circle.Bottom - 5, 4, 4);
            }
        }
    }
}
