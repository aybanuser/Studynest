using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Controls;

/// <summary>One reminder in the right panel: its text and a small "x" that deletes it.</summary>
internal sealed class ReminderRow : Border
{
    public event EventHandler? DeleteClicked;

    public ReminderRow(string text)
    {
        Height = 36;
        CornerRadius = new CornerRadius(12);
        Background = Palette.White;
        Padding = new Thickness(12, 0, 6, 0);

        var textBlock = Ui.Label(text, 13);
        textBlock.TextTrimming = TextTrimming.CharacterEllipsis;

        var delete = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(13),
            Background = Palette.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = Icons.Create(Icons.Close, 12, Palette.Muted),
            VerticalAlignment = VerticalAlignment.Center
        };
        ToolTip.SetTip(delete, "Delete reminder");
        delete.PointerEntered += (_, _) => delete.Background = Palette.LavenderDeep;
        delete.PointerExited += (_, _) => delete.Background = Palette.Transparent;
        delete.Tapped += (_, e) =>
        {
            e.Handled = true;
            DeleteClicked?.Invoke(this, EventArgs.Empty);
        };
        Grid.SetColumn(delete, 1);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(textBlock);
        grid.Children.Add(delete);
        Child = grid;
    }
}
