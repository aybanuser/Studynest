using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux;

/// <summary>Small helpers that build the labels and cards used all over the app.</summary>
internal static class Ui
{
    /// <summary>A text label. size is in pixels.</summary>
    public static TextBlock Label(string text, double size = 14, bool bold = false, IBrush? color = null) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = bold ? FontWeight.Bold : FontWeight.Normal,
        Foreground = color ?? Palette.Ink,
        VerticalAlignment = VerticalAlignment.Center
    };

    /// <summary>A round shape (avatar background, badge) with an optional child.</summary>
    public static Border Circle(double size, IBrush? fill, Control? child = null) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 2),
        Background = fill,
        Child = child
    };

    /// <summary>A soft lavender card with a short centered message, for screens that have nothing to show.</summary>
    public static Control EmptyState(string message) => new Border
    {
        Background = Palette.Lavender,
        CornerRadius = new CornerRadius(20),
        Padding = new Thickness(28, 26),
        MaxWidth = 560,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, 18, 0, 0),
        Child = new TextBlock
        {
            Text = message,
            FontSize = 14,
            Foreground = Palette.Muted,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center
        }
    };
}
