using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Controls;

/// <summary>
/// A small month calendar. Today is a purple circle, the picked date has a purple ring, and a small
/// pink dot under a day means it has a reminder. The arrows change the month. Monday is the first column.
/// </summary>
internal sealed class MiniCalendar : Border
{
    private static readonly string[] Weekdays = ["Mo", "Tu", "We", "Th", "Fr", "Sa", "Su"];
    private const int RowHeight = 31;

    private DateTime shown = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime selectedDate = DateTime.Today;

    /// <summary>Tells the calendar which days get a reminder dot.</summary>
    public Func<DateTime, bool>? HasReminder { get; set; }

    public event EventHandler? SelectedDateChanged;

    public MiniCalendar()
    {
        Width = 268;
        Rebuild();
    }

    /// <summary>The date the user clicked (today until they click another one).</summary>
    public DateTime SelectedDate
    {
        get => selectedDate;
        set { selectedDate = value.Date; Rebuild(); }
    }

    /// <summary>Redraws the calendar (e.g. after a reminder was added, so the dots update).</summary>
    public void Refresh() => Rebuild();

    private void Rebuild()
    {
        var root = new StackPanel { Spacing = 4 };

        // ---- header: "Dec 2026"  <  >
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Height = 34 };
        header.Children.Add(Ui.Label(shown.ToString("MMM yyyy", CultureInfo.CurrentCulture), 17, true, Palette.Primary));
        var previous = ArrowButton(Icons.Left, () => { shown = shown.AddMonths(-1); Rebuild(); });
        var next = ArrowButton(Icons.Right, () => { shown = shown.AddMonths(1); Rebuild(); });
        Grid.SetColumn(previous, 1);
        Grid.SetColumn(next, 2);
        header.Children.Add(previous);
        header.Children.Add(next);
        root.Children.Add(header);

        // ---- weekday names
        var names = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*,*,*"), Height = 22 };
        for (var i = 0; i < 7; i++)
        {
            var name = Ui.Label(Weekdays[i], 11, true, Palette.Muted);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(name, i);
            names.Children.Add(name);
        }
        root.Children.Add(names);

        // ---- the days
        var days = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*,*,*"),
            RowDefinitions = new RowDefinitions($"{RowHeight},{RowHeight},{RowHeight},{RowHeight},{RowHeight},{RowHeight}")
        };

        var offset = ((int)shown.DayOfWeek + 6) % 7; // Monday = 0 ... Sunday = 6
        var count = DateTime.DaysInMonth(shown.Year, shown.Month);
        for (var day = 1; day <= count; day++)
        {
            var date = new DateTime(shown.Year, shown.Month, day);
            var index = offset + day - 1;
            var cell = BuildDay(date);
            Grid.SetRow(cell, index / 7);
            Grid.SetColumn(cell, index % 7);
            days.Children.Add(cell);
        }
        root.Children.Add(days);

        Child = root;
    }

    private Control BuildDay(DateTime date)
    {
        var isToday = date == DateTime.Today;
        var isSelected = date == selectedDate;

        var number = Ui.Label(date.Day.ToString(CultureInfo.InvariantCulture), 13,
            isToday || isSelected, isToday ? Palette.White : Palette.Ink);
        number.HorizontalAlignment = HorizontalAlignment.Center;

        var circle = Ui.Circle(28, isToday ? Palette.Primary : Palette.Transparent, number);
        circle.HorizontalAlignment = HorizontalAlignment.Center;
        circle.VerticalAlignment = VerticalAlignment.Center;
        if (isSelected && !isToday)
        {
            circle.BorderBrush = Palette.Primary;
            circle.BorderThickness = new Thickness(1.6);
        }

        var cell = new Grid { Background = Palette.Transparent, Cursor = new Cursor(StandardCursorType.Hand) };
        cell.Children.Add(circle);

        if (HasReminder?.Invoke(date) == true)
        {
            cell.Children.Add(new Border
            {
                Width = 4,
                Height = 4,
                CornerRadius = new CornerRadius(2),
                Background = isToday ? Palette.White : Palette.CardAccents[2],
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 1),
                IsHitTestVisible = false
            });
        }

        cell.Tapped += (_, e) =>
        {
            e.Handled = true;
            if (date == selectedDate) return;
            selectedDate = date;
            Rebuild();
            SelectedDateChanged?.Invoke(this, EventArgs.Empty);
        };
        return cell;
    }

    private static Border ArrowButton(string iconData, Action action)
    {
        var button = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(17),
            Background = Palette.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = Icons.Create(iconData, 18, Palette.Primary)
        };
        button.PointerEntered += (_, _) => button.Background = Palette.LavenderDeep;
        button.PointerExited += (_, _) => button.Background = Palette.Transparent;
        button.Tapped += (_, e) =>
        {
            e.Handled = true;
            action();
        };
        return button;
    }
}
