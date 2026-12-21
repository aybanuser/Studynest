using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using StudyNest.Linux.Controls;
using StudyNest.Linux.Dialogs;
using StudyNest.Linux.Theme;
using StudyNest.Models;

namespace StudyNest.Linux.Views;

internal sealed partial class MainWindow
{
    private const int SlideMs = 380; // the slide always takes this long

    private readonly DispatcherTimer slideTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private bool sidebarOpen = true;
    private double slideFrom;
    private double slideTo;
    private long slideStart;

    private StackPanel notebookList = null!;
    private SidebarItem navNotes = null!;
    private SidebarItem navStudy = null!;
    private SidebarItem navTrash = null!;
        private Border sidebarHost = null!;

    // ---------------------------------------------------------------- building

    private Control BuildSidebar()
    {
        var grid = new Grid
        {
            Width = SidebarWidth, // fixed width: while the host shrinks, the sidebar is clipped instead of squeezed
            HorizontalAlignment = HorizontalAlignment.Left,
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto")
        };

        // ---- logo + name
        var letter = Ui.Label("S", 20, true, Palette.Primary);
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        var logo = Ui.Circle(40, Palette.White, letter);
        var name = Ui.Label("StudyNest", 22, true, Palette.White);
        name.Margin = new Thickness(12, 0, 0, 0);
        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(8, 14, 0, 26)
        };
        brand.Children.Add(logo);
        brand.Children.Add(name);
        grid.Children.Add(brand);

        // ---- menu
        var menuLabel = SectionLabel("MENU");
        Grid.SetRow(menuLabel, 1);
        grid.Children.Add(menuLabel);

        navNotes = NavItem("All notes", Icons.Home, () => { if (currentView != ViewKind.Notes) ShowPage(); });
        navStudy = NavItem("Study List", Icons.Star, () => { if (currentView != ViewKind.Study) ShowStudyList(); });
        navTrash = NavItem("Trash", Icons.Trash, () => { if (currentView != ViewKind.Trash) ShowTrash(); });
        var nav = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 14, 22) };
        nav.Children.Add(navNotes);
        nav.Children.Add(navStudy);
        nav.Children.Add(navTrash);
        Grid.SetRow(nav, 2);
        grid.Children.Add(nav);

        // ---- notebooks
        var notebooksLabel = SectionLabel("NOTEBOOKS");
        Grid.SetRow(notebooksLabel, 3);
        grid.Children.Add(notebooksLabel);

        notebookList = new StackPanel { Spacing = 2 };
        var scroll = new ScrollViewer { Content = notebookList, Margin = new Thickness(0, 0, 14, 0) };
        Grid.SetRow(scroll, 4);
        grid.Children.Add(scroll);

        var addNotebookButton = new PillButton("New notebook", Icons.Add, PillStyle.Glass, 42)
        {
            Margin = new Thickness(8, 12, 22, 10)
        };
        addNotebookButton.Click += (_, _) => AddNotebook();
        Grid.SetRow(addNotebookButton, 5);
        grid.Children.Add(addNotebookButton);

        return grid;
    }

    private static TextBlock SectionLabel(string text)
    {
        var label = Ui.Label(text, 11, true, Palette.SidebarText);
        label.Margin = new Thickness(20, 0, 0, 8);
        return label;
    }

    private static SidebarItem NavItem(string text, string icon, Action action)
    {
        var item = new SidebarItem(text) { IconData = icon };
        item.Click += (_, _) => action();
        return item;
    }

    // ---------------------------------------------------------------- state

    /// <summary>Lights up the menu item of the screen that is open.</summary>
    private void UpdateNav()
    {
        navNotes.Active = currentView == ViewKind.Notes;
        navStudy.Active = currentView == ViewKind.Study;
        navTrash.Active = currentView == ViewKind.Trash;
    }

    /// <summary>Rebuilds the notebook list in the sidebar.</summary>
    private void RefreshNotebooks()
    {
        notebookList.Children.Clear();

        foreach (var notebook in service.GetActiveNotebooks())
        {
            var item = new SidebarItem(notebook.Name)
            {
                Tag = notebook,
                Badge = notebook.Initials,
                Locked = locks.HasLock(notebook), // LOCK: a small lock icon for notebooks with a password
                Active = notebook == selectedNotebook
            };

            var captured = notebook;
            item.Click += (_, _) =>
            {
                OpenNotebook(captured);
            };

            var contextMenu = new ContextMenu();
            var open = new MenuItem { Header = "Open notebook" };
            open.Click += (_, _) => OpenNotebook(captured);
            contextMenu.Items.Add(open);
            contextMenu.Items.Add(new Separator());
            var rename = new MenuItem { Header = "Rename notebook..." };
            rename.Click += async (_, _) => await RenameNotebookAsync(captured);
            contextMenu.Items.Add(rename);
            contextMenu.Items.Add(new Separator());
            lockUi.AddMenuItems(contextMenu, "this notebook", captured, RefreshCurrentView);
            contextMenu.Items.Add(new Separator());
            var moveToTrash = new MenuItem { Header = "Move to Trash" };
            moveToTrash.Click += (_, _) => MoveNotebookToTrash(captured);
            contextMenu.Items.Add(moveToTrash);
            item.ContextMenu = contextMenu;

            notebookList.Children.Add(item);
        }
    }

    private void OpenNotebook(Notebook notebook)
    {
        selectedNotebook = notebook;
        selectedPage = service.GetFirstActivePage(notebook);
        RefreshNotebooks();
        ShowPage();
    }

    private async Task RenameNotebookAsync(Notebook notebook)
    {
        var name = await AppDialogs.PromptAsync(this, "Rename notebook", "Enter a new notebook name:",
            notebook.Name, "Save");
        if (string.IsNullOrWhiteSpace(name)) return;

        service.RenameNotebook(notebook, name);
        RefreshNotebooks();
        if (notebook == selectedNotebook) RefreshCurrentView();
    }

    // LOCK: redraw the sidebar (lock icons) AND the page. Used after any lock change or unlock.
    private void RefreshAll()
    {
        RefreshNotebooks();
        ShowPage();
    }

    private async void AddNotebook()
    {
        var name = await AppDialogs.PromptAsync(this, "New notebook", "Name your subject notebook:", "New Subject", "Create");
        if (string.IsNullOrWhiteSpace(name)) return;

        selectedNotebook = service.AddNotebook(name.Trim());
        selectedPage = service.GetFirstActivePage(selectedNotebook); // skip pages that are in Trash
        RefreshNotebooks();
        ShowPage();
    }

    // ---------------------------------------------------------------- slide animation

    /// <summary>The menu button: slides the sidebar in or out.</summary>
    private void ToggleSidebar()
    {
        sidebarOpen = !sidebarOpen;
        slideFrom = sidebarHost.Width;
        slideTo = sidebarOpen ? SidebarWidth : 0;
        slideStart = Stopwatch.GetTimestamp();
        slideTimer.Start();
    }

    private void SlideStep()
    {
        var progress = Math.Min(1.0, Stopwatch.GetElapsedTime(slideStart).TotalMilliseconds / SlideMs);
        var eased = 1 - Math.Pow(1 - progress, 3); // fast at first, gentle at the end
        sidebarHost.Width = slideFrom + (slideTo - slideFrom) * eased;
        UpdateSideVisibility();
        if (progress >= 1.0) slideTimer.Stop();
    }
}
