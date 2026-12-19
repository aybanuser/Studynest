using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Controls;

/// <summary>
/// A pastel card for one page (title + short preview). The row of cards works like tabs.
/// Use ForPage(...) for a page and ForAdd() for the "+" card at the end of the row.
/// </summary>
internal sealed class PageCard : Border
{
    public event EventHandler? Click;

    private PageCard()
    {
        CornerRadius = new CornerRadius(20);
        BorderThickness = new Thickness(2);
        Cursor = new Cursor(StandardCursorType.Hand);
        ClipToBounds = true;
        Tapped += (_, e) =>
        {
            e.Handled = true;
            Click?.Invoke(this, EventArgs.Empty);
        };
    }

    public static PageCard ForPage(string title, string preview, bool locked, bool selected, int paletteIndex)
    {
        var palette = paletteIndex % Palette.CardTopColors.Length;
        var accent = Palette.CardAccents[palette];

        var card = new PageCard
        {
            Width = 172,
            Height = 118,
            Background = Palette.Gradient(Palette.CardTopColors[palette], Palette.CardBottomColors[palette]),
            BorderBrush = selected ? accent : Palette.Transparent,
            Padding = new Thickness(16, 12)
        };

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var titleText = Ui.Label(title, 14, true);
        titleText.TextTrimming = TextTrimming.CharacterEllipsis;
        header.Children.Add(titleText);
        if (locked)
        {
            var padlock = Icons.Create(Icons.Lock, 14, Palette.Primary);
            Grid.SetColumn(padlock, 1);
            header.Children.Add(padlock);
        }

        var previewText = new TextBlock
        {
            Text = preview,
            FontSize = 12,
            Foreground = Palette.Muted,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 3,
            Margin = new Thickness(0, 6, 0, 0)
        };
        Grid.SetRow(previewText, 1);

        var bar = new Border
        {
            Width = 30,
            Height = 4,
            CornerRadius = new CornerRadius(2),
            Background = accent,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        Grid.SetRow(bar, 2);

        grid.Children.Add(header);
        grid.Children.Add(previewText);
        grid.Children.Add(bar);
        card.Child = grid;
        return card;
    }

    /// <summary>The "+" card that adds a new page.</summary>
    public static PageCard ForAdd()
    {
        var card = new PageCard
        {
            Width = 96,
            Height = 118,
            Background = Palette.Lavender,
            BorderBrush = Palette.Line
        };
        card.Child = Icons.Create(Icons.Add, 28, Palette.Primary);
        return card;
    }
}
