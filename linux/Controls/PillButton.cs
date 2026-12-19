using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Controls;

/// <summary>
/// A rounded "pill" button with an optional icon. It is a Border that reacts to the mouse
/// (so every look is fully under our control instead of the default button template).
/// </summary>
internal sealed class PillButton : Border
{
    private readonly TextBlock label;
    private readonly Avalonia.Controls.Shapes.Path? icon;
    private PillStyle look;
    private bool hover;

    /// <summary>Raised when the button is clicked.</summary>
    public event EventHandler? Click;

    /// <param name="text">Button text. Empty text makes a round, icon-only button.</param>
    /// <param name="iconData">Path data from Icons (or null for no icon).</param>
    /// <param name="look">How the button looks.</param>
    /// <param name="height">Button height; the corners are rounded to half of it.</param>
    public PillButton(string text, string? iconData = null, PillStyle look = PillStyle.Soft, double height = 40)
    {
        this.look = look;
        Height = height;
        CornerRadius = new CornerRadius(height / 2);
        BorderThickness = new Thickness(1);
        Cursor = new Cursor(StandardCursorType.Hand);
        Background = Palette.Transparent;

        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (iconData is not null)
        {
            icon = Icons.Create(iconData, 16, Palette.Primary);
            row.Children.Add(icon);
        }

        label = new TextBlock { Text = text, FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        if (text.Length > 0) row.Children.Add(label);

        if (text.Length == 0) Width = height;            // icon-only: a circle
        else Padding = new Thickness(18, 0);

        Child = row;

        PointerEntered += (_, _) => { hover = true; Restyle(); };
        PointerExited += (_, _) => { hover = false; Restyle(); };
        Tapped += (_, e) =>
        {
            e.Handled = true; // don't let a click on the button also click the card behind it
            Click?.Invoke(this, EventArgs.Empty);
        };

        Restyle();
    }

    /// <summary>The button text.</summary>
    public string Text
    {
        get => label.Text ?? "";
        set => label.Text = value;
    }

    /// <summary>How the button looks. Changing it repaints the button (used to light up B / I / U).</summary>
    public PillStyle Look
    {
        get => look;
        set { look = value; Restyle(); }
    }

    /// <summary>Makes the text bold / italic / underlined (for the B, I and U toolbar buttons).</summary>
    public void SetLabelFont(FontWeight weight, FontStyle style, bool underline)
    {
        label.FontWeight = weight;
        label.FontStyle = style;
        label.TextDecorations = underline ? TextDecorations.Underline : null;
    }

    private void Restyle()
    {
        IBrush background;
        IBrush foreground;
        IBrush border = Palette.Transparent;

        switch (look)
        {
            case PillStyle.Filled:
                background = hover ? Palette.PrimaryHover : Palette.Primary;
                foreground = Palette.White;
                break;
            case PillStyle.Outline:
                background = hover ? Palette.Lavender : Palette.White;
                foreground = Palette.Primary;
                border = Palette.Line;
                break;
            case PillStyle.Glass:
                background = hover ? Palette.GlassHover : Palette.Glass;
                foreground = Palette.White;
                break;
            case PillStyle.Danger:
                background = hover ? Palette.DangerHover : Palette.Danger;
                foreground = Palette.White;
                break;
            default: // Soft
                background = hover ? Palette.LavenderPressed : Palette.LavenderDeep;
                foreground = Palette.Primary;
                break;
        }

        Background = background;
        BorderBrush = border;
        label.Foreground = foreground;
        if (icon is not null) icon.Fill = foreground;
    }
}
