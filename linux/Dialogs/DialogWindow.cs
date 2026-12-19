using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Dialogs;

/// <summary>
/// The shared frame of every small popup: a heading, an optional message, room for content and a row of
/// buttons. Enter runs EnterAction, Escape closes the popup (the result is then "cancelled").
/// </summary>
internal class DialogWindow : Window
{
    /// <summary>Add your own content (text boxes, lists, buttons) here.</summary>
    public StackPanel Body { get; }

    /// <summary>What the Enter key does (usually the same as the main button).</summary>
    public Action? EnterAction { get; set; }

    public DialogWindow(string title, double width, string? message = null)
    {
        Title = "StudyNest";
        Width = width;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Palette.White;

        Body = new StackPanel { Spacing = 14 };
        Body.Children.Add(Ui.Label(title, 20, true));

        if (message is not null)
        {
            var text = Ui.Label(message, 14, false, Palette.Muted);
            text.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            Body.Children.Add(text);
        }

        Content = new Border { Padding = new Thickness(28), Child = Body };
        KeyDown += OnDialogKeyDown;
    }

    /// <summary>A row of buttons, aligned to the right.</summary>
    public static Control ButtonRow(params Control[] buttons)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };
        foreach (var button in buttons) row.Children.Add(button);
        return row;
    }

    /// <summary>A rounded single-line text box in the app's style.</summary>
    public static TextBox InputBox(string text = "", bool password = false, string? placeholder = null)
    {
        var box = new TextBox
        {
            Text = text,
            Height = 42,
            Padding = new Thickness(16, 0),
            CornerRadius = new CornerRadius(21),
            VerticalContentAlignment = VerticalAlignment.Center,
            Watermark = placeholder
        };
        if (password) box.PasswordChar = '•';
        return box;
    }

    private void OnDialogKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.Enter && EnterAction is not null)
        {
            e.Handled = true;
            EnterAction();
        }
    }
}
