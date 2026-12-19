using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Controls;

/// <summary>
/// One row in the purple sidebar: either a menu item with an icon ("All notes") or a notebook
/// with a round badge showing its initials. A small lock shows when the notebook has a password.
/// </summary>
internal sealed class SidebarItem : Border
{
    private readonly TextBlock label;
    private readonly Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
    private string? iconData;
    private string? badge;
    private bool locked;
    private bool active;
    private bool hover;

    public event EventHandler? Click;

    public SidebarItem(string text)
    {
        Height = 44;
        CornerRadius = new CornerRadius(14);
        Cursor = new Cursor(StandardCursorType.Hand);
        Background = Palette.Transparent;

        label = new TextBlock
        {
            Text = text,
            FontSize = 15,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(label, 1);
        Child = grid;

        PointerEntered += (_, _) => { hover = true; Refresh(); };
        PointerExited += (_, _) => { hover = false; Refresh(); };
        Tapped += (_, e) =>
        {
            e.Handled = true;
            Click?.Invoke(this, EventArgs.Empty);
        };

        Refresh();
    }

    public string Text
    {
        get => label.Text ?? "";
        set => label.Text = value;
    }

    /// <summary>Icon for menu items (path data from Icons).</summary>
    public string? IconData
    {
        get => iconData;
        set { iconData = value; Refresh(); }
    }

    /// <summary>Initials shown in a round badge (notebooks).</summary>
    public string? Badge
    {
        get => badge;
        set { badge = value; Refresh(); }
    }

    /// <summary>Shows a small lock (the notebook has a password).</summary>
    public bool Locked
    {
        get => locked;
        set { locked = value; Refresh(); }
    }

    /// <summary>Is this the screen / notebook that is open right now?</summary>
    public bool Active
    {
        get => active;
        set { active = value; Refresh(); }
    }

    private void Refresh()
    {
        Background = active ? Palette.SidebarActive : hover ? Palette.SidebarHover : Palette.Transparent;
        label.Foreground = active ? Palette.White : Palette.SidebarText;
        label.FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal;

        grid.Children.Clear();

        Control? lead = null;
        if (badge is not null)
        {
            var initials = Ui.Label(badge, 11, true, Palette.White);
            initials.HorizontalAlignment = HorizontalAlignment.Center;
            lead = Ui.Circle(30, Palette.Glass, initials);
        }
        else if (iconData is not null)
        {
            lead = Icons.Create(iconData, 20, active ? Palette.White : Palette.SidebarText);
        }

        if (lead is not null)
        {
            lead.Margin = new Thickness(12, 0, 12, 0);
            lead.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(lead, 0);
            grid.Children.Add(lead);
            label.Margin = new Thickness(0);
        }
        else
        {
            label.Margin = new Thickness(14, 0, 0, 0);
        }

        grid.Children.Add(label);

        if (locked)
        {
            var padlock = Icons.Create(Icons.Lock, 14, Palette.SidebarText);
            padlock.Margin = new Thickness(0, 0, 14, 0);
            Grid.SetColumn(padlock, 2);
            grid.Children.Add(padlock);
        }
    }
}
