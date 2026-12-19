using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using StudyNest.Linux.Controls;
using StudyNest.Linux.Dialogs;
using StudyNest.Linux.Theme;
using StudyNest.ModernUI; // ReminderStore (shared with the Windows version)
using StudyNest.Models;

namespace StudyNest.Linux.Views;

/// <summary>The right panel: calendar, reminders of the picked day, and the study highlights.</summary>
internal sealed partial class MainWindow
{
    private Border sidePanel = null!;
    private MiniCalendar calendar = null!;
    private StackPanel reminderHost = null!;
    private TextBlock reminderDateLabel = null!;
    private StackPanel highlightHost = null!;

    private Border BuildSide()
    {
        calendar = new MiniCalendar { HasReminder = ReminderStore.Has };
        calendar.SelectedDateChanged += (_, _) => RefreshReminders();

        // ---- reminders heading + Add button
        var addReminder = new PillButton("Add", Icons.Add, PillStyle.Filled, 32);
        addReminder.Click += (_, _) => AddReminder();
        Grid.SetColumn(addReminder, 1);
        var remindersHeader = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(6, 14, 0, 0)
        };
        remindersHeader.Children.Add(Ui.Label("Reminders", 16, true, Palette.Primary));
        remindersHeader.Children.Add(addReminder);

        reminderDateLabel = Ui.Label("", 12, false, Palette.Muted);
        reminderDateLabel.Margin = new Thickness(6, 4, 0, 6);
        reminderHost = new StackPanel { Spacing = 4 };

        // ---- study highlights heading + "See all"
        var seeAll = Ui.Label("See all", 13, true, Palette.Primary);
        seeAll.Cursor = new Cursor(StandardCursorType.Hand);
        seeAll.Tapped += (_, e) =>
        {
            e.Handled = true;
            ShowStudyList();
        };
        Grid.SetColumn(seeAll, 1);
        var highlightsHeader = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(6, 12, 6, 8)
        };
        highlightsHeader.Children.Add(Ui.Label("Study highlights", 16, true, Palette.Primary));
        highlightsHeader.Children.Add(seeAll);

        highlightHost = new StackPanel { Spacing = 4 };
        var highlightScroll = new ScrollViewer { Content = highlightHost };

        // ---- put it together (the highlight list gets all the space that is left)
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,*") };
        AddRow(grid, calendar, 0);
        AddRow(grid, remindersHeader, 1);
        AddRow(grid, reminderDateLabel, 2);
        AddRow(grid, reminderHost, 3);
        AddRow(grid, highlightsHeader, 4);
        AddRow(grid, highlightScroll, 5);

        var panel = new Border
        {
            Width = SidePanelWidth,
            Background = Palette.Lavender,
            CornerRadius = new CornerRadius(24),
            Padding = new Thickness(18, 16, 18, 14),
            Margin = new Thickness(0, 16, 16, 16),
            Child = grid
        };

        RefreshReminders();
        return panel;
    }

    private static void AddRow(Grid grid, Control child, int row)
    {
        Grid.SetRow(child, row);
        grid.Children.Add(child);
    }

    // ---------------------------------------------------------------- reminders

    /// <summary>Asks for the text and saves a reminder on the date picked in the calendar.</summary>
    private async void AddReminder()
    {
        var date = calendar.SelectedDate;
        var text = await AppDialogs.PromptAsync(this, "New reminder",
            $"Reminder for {date.ToString("dddd, MMM d", CultureInfo.CurrentCulture)}:", "", "Add");
        if (string.IsNullOrWhiteSpace(text)) return;

        ReminderStore.Add(date, text.Trim());
        RefreshReminders();
    }

    /// <summary>Shows the reminders of the picked date under the calendar (and refreshes the dots on the calendar).</summary>
    private void RefreshReminders()
    {
        var date = calendar.SelectedDate;
        var items = ReminderStore.Get(date);
        reminderDateLabel.Text = date == DateTime.Today
            ? "Today"
            : date.ToString("dddd, MMM d", CultureInfo.CurrentCulture);

        reminderHost.Children.Clear();
        if (items.Count == 0)
        {
            var empty = Ui.Label("Nothing planned. Pick a date, then press Add.", 13, false, Palette.Muted);
            empty.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            empty.Margin = new Thickness(6, 2, 0, 0);
            reminderHost.Children.Add(empty);
        }
        else
        {
            var rows = items.Count > 3 ? 2 : items.Count; // with more than 3, show 2 and a "+N more" line
            for (var i = 0; i < rows; i++)
            {
                var index = i;
                var row = new ReminderRow(items[i]);
                row.DeleteClicked += (_, _) =>
                {
                    ReminderStore.Remove(date, index);
                    RefreshReminders();
                };
                reminderHost.Children.Add(row);
            }

            if (items.Count > rows)
            {
                var more = Ui.Label($"+{items.Count - rows} more on this day", 12, true, Palette.Muted);
                more.Margin = new Thickness(10, 4, 0, 0);
                reminderHost.Children.Add(more);
            }
        }

        calendar.Refresh(); // refresh the reminder dots
    }

    // ---------------------------------------------------------------- study highlights

    /// <summary>Refreshes the highlight list in the right panel.</summary>
    private void RefreshSide()
    {
        // Never show highlights from a trashed or locked notebook.
        var locked = selectedNotebook.Deleted || locks.IsLocked(selectedNotebook);
        var pages = locked
            ? new List<PageNote>()
            : service.GetHighlightedPages(selectedNotebook).Where(p => !locks.IsLocked(p)).ToList();

        highlightHost.Children.Clear();

        if (pages.Count == 0)
        {
            var message = selectedNotebook.Deleted ? "This notebook is in Trash."
                : locked ? "This notebook is locked."
                : "Highlight key text on a page and it will show up here.";
            var empty = Ui.Label(message, 13, false, Palette.Muted);
            empty.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            empty.Margin = new Thickness(8, 4, 0, 0);
            highlightHost.Children.Add(empty);
            return;
        }

        for (var i = 0; i < pages.Count; i++)
        {
            var page = pages[i];
            var row = new ListRow(FirstLetter(page.Title), page.Title, Snippet(page.HighlightedText), i);
            row.Click += (_, _) =>
            {
                selectedPage = page;
                ShowPage();
            };
            highlightHost.Children.Add(row);
        }
    }
}
