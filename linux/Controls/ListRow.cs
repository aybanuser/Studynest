using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Controls;

/// <summary>
/// A clickable row with a round letter, a title and a small line of text under it.
/// Used for the "Study highlights" list and for picking a page inside a dialog.
/// </summary>
internal sealed class ListRow : Border
{
    public event EventHandler? Click;

    public ListRow(string letter, string title, string subtitle, int accentIndex)
    {
        var palette = accentIndex % Palette.CardAccents.Length;

        Height = 52;
        CornerRadius = new CornerRadius(16);
        Background = Palette.White;
        Cursor = new Cursor(StandardCursorType.Hand);
        Padding = new Thickness(10, 0);

        var avatarLetter = Ui.Label(letter, 14, true, Palette.CardAccents[palette]);
        avatarLetter.HorizontalAlignment = HorizontalAlignment.Center;
        var avatar = Ui.Circle(34, Palette.CardSoft[palette], avatarLetter);
        avatar.VerticalAlignment = VerticalAlignment.Center;

        var titleText = Ui.Label(title, 13, true);
        titleText.TextTrimming = TextTrimming.CharacterEllipsis;
        var subtitleText = Ui.Label(subtitle, 11, false, Palette.Muted);
        subtitleText.TextTrimming = TextTrimming.CharacterEllipsis;

        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        texts.Children.Add(titleText);
        if (subtitle.Length > 0) texts.Children.Add(subtitleText);
        Grid.SetColumn(texts, 1);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        grid.Children.Add(avatar);
        grid.Children.Add(texts);
        Child = grid;

        PointerEntered += (_, _) => Background = Palette.LavenderDeep;
        PointerExited += (_, _) => Background = Palette.White;
        Tapped += (_, e) =>
        {
            e.Handled = true;
            Click?.Invoke(this, EventArgs.Empty);
        };
    }
}
