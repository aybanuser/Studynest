using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using StudyNest.Linux.Controls;
using StudyNest.Linux.Theme;
using StudyNest.Models;
using StudyNest.Services;

namespace StudyNest.Linux.Views;

/// <summary>
/// The main window: purple shell, rounded white workspace, pastel page cards and a right-hand panel with a
/// calendar and study highlights. It uses the same services and lock rules as the Windows version.
///
/// The window is split over several files (one per screen):
///   MainWindow.cs          shell, header, toast, saving, keyboard   (this file)
///   MainWindow.Sidebar.cs  sidebar and its slide animation
///   MainWindow.Side.cs     right panel: calendar, reminders, highlights
///   MainWindow.Page.cs     the page screen (cards, toolbar, editor, drawings)
///   MainWindow.Study.cs    the Study List screen
///   MainWindow.Trash.cs    the Trash screen
/// </summary>
internal sealed partial class MainWindow : Window
{
    private enum ViewKind { Notes, Study, Trash }

    private const int SidebarWidth = 236;
    private const int SidePanelWidth = 304;
    private const int UndoSeconds = 8; // how long Undo stays available after moving something to Trash

    private readonly NotebookService service = new();
    private readonly LockService locks = new();
    private readonly LockUi lockUi;
    private WindowState windowStateBeforeFocusMode;
    private bool focusMode;

    // AUTO-SAVE: after a change we wait 1.5 seconds, then save once.
    // If the user keeps typing, the wait restarts, so we save once after they pause.
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    private readonly DispatcherTimer toastTimer = new();
    private bool hasUnsavedChanges;

    private Notebook selectedNotebook;
    private PageNote selectedPage;
    private ViewKind currentView = ViewKind.Notes;
    private Action? pendingUndo; // what clicking "Undo" (or Ctrl+Z) does; null when there is nothing to undo

     private Border bodyHost = null!;      // the screen in the middle; replaced when you switch screens
     private Border shellContainer = null!;
     private Border shellFrame = null!;
     private Grid workspaceHeader = null!;
     private Grid leftWorkspace = null!;

    private TextBlock titleLabel = null!;
    private TextBox searchBox = null!;
    private Popup searchPopup = null!;
    private StackPanel searchSuggestions = null!;
    private Border toast = null!;
    private TextBlock toastLabel = null!;
    private TextBlock toastUndo = null!;

    public MainWindow()
    {
        Title = "StudyNest";
        Width = 1320;
        Height = 820;
        MinWidth = 1000;
        MinHeight = 700;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        // Open the first notebook that isn't in Trash (fall back to any notebook if all are trashed).
        selectedNotebook = service.GetActiveNotebooks().FirstOrDefault() ?? service.Notebooks[0];
        selectedPage = service.GetFirstActivePage(selectedNotebook);

        lockUi = new LockUi(locks, this); // must exist before the screens are built
        service.Changed += MarkChanged;   // new page, trash, restore, new notebook
        locks.Changed += MarkChanged;     // password set or removed

        saveTimer.Tick += (_, _) => SaveNow();
        toastTimer.Tick += (_, _) => HideToast();
        slideTimer.Tick += (_, _) => SlideStep();

        // Tunnel = this window sees the key BEFORE the editor (like KeyPreview in Windows Forms).
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        Closing += (_, _) =>
        {
            if (hasUnsavedChanges) SaveNow(); // save any last changes so nothing is lost
        };

        Content = BuildShell();
        PropertyChanged += OnWindowPropertyChanged;

        RefreshNotebooks();
        ShowPage();
    }

    // ---------------------------------------------------------------- keyboard

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11 && e.KeyModifiers == KeyModifiers.None)
        {
            if (currentView == ViewKind.Notes && !selectedNotebook.Deleted &&
                !locks.IsLocked(selectedNotebook) && !locks.IsLocked(selectedPage))
            {
                ToggleFocusMode();
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Escape && focusMode)
        {
            ToggleFocusMode();
            e.Handled = true;
            return;
        }

        // Ctrl+S: save right away instead of waiting for auto-save.
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.S)
        {
            SaveNow();
            ShowToast("Saved");
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.N &&
            currentView == ViewKind.Notes && !selectedNotebook.Deleted && !locks.IsLocked(selectedNotebook))
        {
            selectedPage = service.AddPage(selectedNotebook);
            ShowPage();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.F)
        {
            if (focusMode) ToggleFocusMode();
            Dispatcher.UIThread.Post(() =>
            {
                searchBox.Focus();
                searchBox.SelectAll();
            }, DispatcherPriority.Loaded);
            e.Handled = true;
            return;
        }

        // Ctrl+Z right after "Move to Trash" brings the page/notebook back (same as clicking Undo on the toast).
        // Only while the toast is showing; after that, Ctrl+Z goes back to undoing typing in the editor.
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.Z && pendingUndo is not null)
        {
            var undo = pendingUndo;
            HideToast(); // clears pendingUndo, so it can't run twice
            undo();
            e.Handled = true; // don't let the editor ALSO undo typing
        }
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == BoundsProperty) UpdateSideVisibility();
    }

    // ---------------------------------------------------------------- saving

    /// <summary>Call after any change. It (re)starts the 1.5-second wait before auto-saving.</summary>
    private void MarkChanged()
    {
        hasUnsavedChanges = true;
        saveTimer.Stop();  // restart the wait...
        saveTimer.Start(); // ...so typing doesn't trigger a save on every key
    }

    /// <summary>Writes everything to the database now.</summary>
    private void SaveNow()
    {
        saveTimer.Stop();
        try
        {
            service.Save(); // page text and formatting are already up to date (the editor keeps them in sync)
            hasUnsavedChanges = false;
        }
        catch (Exception ex)
        {
            // Never crash because of a save problem. Keep the changes in memory and tell the user.
            // hasUnsavedChanges stays true, so the next change or closing the window tries again.
            ShowToast("Couldn't save: " + ex.Message);
        }
    }

    // ---------------------------------------------------------------- building the shell

    private Control BuildShell()
    {
        // Purple rounded frame with a soft shadow. Margin leaves room for the shadow.
        shellFrame = new Border
        {
            Background = Palette.Shell,
            CornerRadius = new CornerRadius(32),
            Margin = new Thickness(24),
            Padding = new Thickness(14),
            BoxShadow = Palette.ShellShadow
        };

        sidebarHost = new Border { Width = SidebarWidth, ClipToBounds = true, Child = BuildSidebar() };

        var workspace = BuildWorkspace();
        Grid.SetColumn(workspace, 1);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        grid.Children.Add(sidebarHost);
        grid.Children.Add(workspace);
        shellFrame.Child = grid;

        shellContainer = new Border { Background = Palette.WindowBackground(), Child = shellFrame };
        return shellContainer;
    }

    /// <summary>The white rounded area: header (menu button, title, search), the screen, the right panel and the toast.</summary>
    private Control BuildWorkspace()
    {
        var toggle = new PillButton("", Icons.Menu, PillStyle.Soft, 42);
        toggle.Click += (_, _) => ToggleSidebar();
        ToolTip.SetTip(toggle, "Show or hide the sidebar");

        titleLabel = Ui.Label("", 28, true, Palette.Primary);
        titleLabel.TextTrimming = TextTrimming.CharacterEllipsis;
        titleLabel.Margin = new Thickness(14, 0, 14, 0);
        Grid.SetColumn(titleLabel, 1);

        searchBox = new TextBox
        {
            Watermark = "Search notebooks and pages...",
            Width = 290,
            Height = 42,
            CornerRadius = new CornerRadius(21),
            Padding = new Thickness(0, 0, 16, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = Palette.Lavender,
            BorderBrush = Palette.Line,
            InnerLeftContent = new Border
            {
                Padding = new Thickness(16, 0, 6, 0),
                Child = Icons.Create(Icons.Search, 16, Palette.Muted)
            }
        };
        searchBox.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBox.TextProperty) return;
            UpdateSearchSuggestions();
        };
        searchBox.GotFocus += (_, _) => UpdateSearchSuggestions();
        searchBox.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            Search(searchBox.Text ?? "");
            searchPopup.IsOpen = false;
            e.Handled = true;
        };
        Grid.SetColumn(searchBox, 2);

        searchSuggestions = new StackPanel();
        searchPopup = new Popup
        {
            PlacementTarget = searchBox,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 6,
            IsLightDismissEnabled = true,
            Child = new Border
            {
                Background = Palette.White,
                BorderBrush = Palette.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                BoxShadow = Palette.ShellShadow,
                MaxHeight = 340,
                Width = 380,
                Child = new ScrollViewer
                {
                    MaxHeight = 340,
                    Content = searchSuggestions
                }
            }
        };

        workspaceHeader = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            Margin = new Thickness(0, 22, 0, 22)
        };
        workspaceHeader.Children.Add(toggle);
        workspaceHeader.Children.Add(titleLabel);
        workspaceHeader.Children.Add(searchBox);
        workspaceHeader.Children.Add(searchPopup);

        bodyHost = new Border { Background = Palette.White };
        Grid.SetRow(bodyHost, 1);

        leftWorkspace = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*"),
            Margin = new Thickness(32, 0, 32, 18)
        };
        leftWorkspace.Children.Add(workspaceHeader);
        leftWorkspace.Children.Add(bodyHost);

        sidePanel = BuildSide();
        Grid.SetColumn(sidePanel, 1);

        var main = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        main.Children.Add(leftWorkspace);
        main.Children.Add(sidePanel);

        // The toast floats over the bottom of the workspace.
        toastLabel = Ui.Label("", 14, true, Palette.White);
        toastUndo = new TextBlock
        {
            Text = "Undo (Ctrl+Z)", // shows the shortcut, so users learn it exists
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            Foreground = Palette.ToastLink, // light lavender, so it reads as a link on the dark toast
            TextDecorations = TextDecorations.Underline,
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 0, 0),
            IsVisible = false
        };
        // UNDO: a clickable word on the toast. Undo is friendlier than an "Are you sure?" box:
        // the user isn't interrupted, and a mistake can still be fixed.
        toastUndo.Tapped += (_, e) =>
        {
            e.Handled = true;
            var undo = pendingUndo;
            HideToast(); // also clears pendingUndo, so Undo can't run twice
            undo?.Invoke();
        };

        var toastRow = new StackPanel { Orientation = Orientation.Horizontal };
        toastRow.Children.Add(toastLabel);
        toastRow.Children.Add(toastUndo);

        toast = new Border
        {
            Background = Palette.Ink,
            CornerRadius = new CornerRadius(20),
            Height = 40,
            Padding = new Thickness(28, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 28),
            IsVisible = false,
            Child = toastRow
        };

        var overlay = new Grid();
        overlay.Children.Add(main);
        overlay.Children.Add(toast);

        return new Border
        {
            Background = Palette.White,
            CornerRadius = new CornerRadius(28),
            ClipToBounds = true,
            Child = overlay
        };
    }

    private void SetTitle(string text) => titleLabel.Text = text;

    private void ToggleFocusMode()
    {
        focusMode = !focusMode;
        if (focusMode)
        {
            windowStateBeforeFocusMode = WindowState;
            shellContainer.Margin = new Thickness(0);
            shellFrame.Margin = new Thickness(0);
            shellFrame.Padding = new Thickness(0);
            shellFrame.CornerRadius = new CornerRadius(0);
            sidebarHost.IsVisible = false;
            workspaceHeader.IsVisible = false;
            sidePanel.IsVisible = false;
            leftWorkspace.Margin = new Thickness(0);
            WindowState = WindowState.FullScreen;
        }
        else
        {
            shellContainer.ClearValue(MarginProperty);
            shellFrame.Margin = new Thickness(24);
            shellFrame.Padding = new Thickness(14);
            shellFrame.CornerRadius = new CornerRadius(32);
            sidebarHost.IsVisible = true;
            workspaceHeader.IsVisible = true;
            leftWorkspace.Margin = new Thickness(32, 0, 32, 18);
            WindowState = windowStateBeforeFocusMode;
            UpdateSideVisibility();
        }

        searchPopup.IsOpen = false;
        ShowPage();
    }

    /// <summary>The right panel hides itself when the window gets too narrow.</summary>
    private void UpdateSideVisibility()
    {
        const double shellSpace = 76; // window margin + shell padding on both sides
        var workspaceWidth = Bounds.Width - shellSpace - sidebarHost.Width;
        sidePanel.IsVisible = !focusMode && workspaceWidth >= 880;
    }

    // ---------------------------------------------------------------- toast

    /// <summary>
    /// Shows a short message at the bottom of the workspace.
    /// With an undo action it also shows an "Undo" link and stays longer, so there is time to click it or press Ctrl+Z.
    /// </summary>
    private void ShowToast(string text, Action? undo = null)
    {
        pendingUndo = undo;
        toastLabel.Text = text;
        toastUndo.IsVisible = undo is not null;
        toast.IsVisible = true;

        toastTimer.Stop();
        toastTimer.Interval = TimeSpan.FromSeconds(undo is null ? 1.8 : UndoSeconds);
        toastTimer.Start();
    }

    private void HideToast()
    {
        toastTimer.Stop();
        toast.IsVisible = false;
        pendingUndo = null; // after the toast is gone, there is nothing left to undo
    }

    // ---------------------------------------------------------------- actions shared by the screens

    private void Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return;

        try
        {
            SearchHistoryStore.Add(query);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast("Couldn't save search history: " + ex.Message);
        }

        // LOCK: locks.IsHidden makes search skip locked pages, so their text can't be found.
        var result = service.FindFirstMatch(query, locks.IsHidden);
        if (result is null)
        {
            ShowToast("No matching pages");
            return;
        }
        if (result.Notebook == selectedNotebook && result.Page == selectedPage && currentView == ViewKind.Notes) return;

        OpenSearchResult(result);
    }

    private void OpenSearchResult(SearchResult result)
    {
        selectedNotebook = result.Notebook;
        selectedPage = result.Page;
        RefreshNotebooks(); // keeps the sidebar highlight in sync with the match
        ShowPage();
    }

    private void UpdateSearchSuggestions()
    {
        searchSuggestions.Children.Clear();
        var query = (searchBox.Text ?? "").Trim();
        if (query.Length == 0)
        {
            AddSuggestionHeading("Recent searches");
            IReadOnlyList<string> history;
            try
            {
                history = SearchHistoryStore.GetRecent();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AddSuggestionHeading("Search history unavailable");
                ShowToast(ex.Message);
                searchPopup.IsOpen = true;
                return;
            }

            foreach (var item in history)
            {
                var captured = item;
                AddSuggestion(captured, "Search again", () =>
                {
                    searchBox.Text = captured;
                    searchPopup.IsOpen = false;
                    Search(captured);
                });
            }
        }
        else
        {
            AddSuggestionHeading("Suggested pages");
            var matches = service.GetActiveNotebooks()
                .SelectMany(notebook => notebook.Pages
                    .Where(page => !page.Deleted &&
                        !locks.IsHidden(notebook, page) &&
                        (page.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                         page.Content.Contains(query, StringComparison.OrdinalIgnoreCase)))
                    .Select(page => new SearchResult(notebook, page)))
                .OrderByDescending(result => result.Page.Title.StartsWith(query, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(result => result.Page.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
                .Take(8)
                .ToList();

            foreach (var result in matches)
            {
                var captured = result;
                var detail = $"{result.Notebook.Name}  ·  {Snippet(result.Page.Preview)}";
                AddSuggestion(result.Page.Title, detail, () =>
                {
                    try
                    {
                        SearchHistoryStore.Add(query);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        ShowToast("Couldn't save search history: " + ex.Message);
                    }
                    searchPopup.IsOpen = false;
                    OpenSearchResult(captured);
                });
            }

            if (matches.Count == 0) AddSuggestionHeading("No matching pages");
        }

        searchPopup.IsOpen = true;
    }

    private void AddSuggestionHeading(string text)
    {
        searchSuggestions.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            Foreground = Palette.Muted,
            Margin = new Thickness(14, 12, 14, 6)
        });
    }

    private void AddSuggestion(string title, string detail, Action select)
    {
        var content = new StackPanel { Spacing = 3 };
        content.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = FontWeight.SemiBold,
            Foreground = Palette.Ink,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        content.Children.Add(new TextBlock
        {
            Text = detail,
            FontSize = 12,
            Foreground = Palette.Muted,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        var button = new Button
        {
            Content = content,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(14, 8),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        button.Click += (_, _) => select();
        searchSuggestions.Children.Add(button);
    }

    /// <summary>Shows a new screen in the middle of the window (the old one is thrown away).</summary>
    private void SwapBody(Func<Control> build) => bodyHost.Child = build();

    private void RefreshCurrentView()
    {
        RefreshNotebooks();
        switch (currentView)
        {
            case ViewKind.Notes:
                ShowPage();
                break;
            case ViewKind.Study:
                ShowStudyList();
                break;
            case ViewKind.Trash:
                ShowTrash(currentTrashKind);
                break;
        }
    }

    private static string FirstLetter(string? text) =>
        string.IsNullOrWhiteSpace(text) ? "•" : char.ToUpperInvariant(text.Trim()[0]).ToString();

    private static string Snippet(string? text)
    {
        var clean = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length <= 38 ? clean : clean[..38] + "…";
    }
}
