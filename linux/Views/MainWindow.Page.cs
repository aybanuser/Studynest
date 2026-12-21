using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using StudyNest.Linux.Controls;
using StudyNest.Linux.Dialogs;
using StudyNest.Linux.Editor;
using StudyNest.Linux.Theme;
using StudyNest.Models;

namespace StudyNest.Linux.Views;

/// <summary>The page screen: page cards, title, formatting toolbar, editor and saved drawings.</summary>
internal sealed partial class MainWindow
{
    private void ShowPage() => SwapBody(BuildPageScreen);

    private Control BuildPageScreen()
    {
        currentView = ViewKind.Notes;
        UpdateNav();
        SetTitle(selectedNotebook.Deleted ? "All notes" : selectedNotebook.Name);

        // The selected page may have gone to Trash in the meantime: open the first page that is still there.
        if (!selectedNotebook.Deleted && (selectedPage.Deleted || !selectedNotebook.Pages.Contains(selectedPage)))
            selectedPage = service.GetFirstActivePage(selectedNotebook);

        RefreshSide();

        if (selectedNotebook.Deleted)
            return Ui.EmptyState("All notebooks are in Trash. Restore a notebook or create a new one.");

        var moveNotebook = new PillButton("Move notebook to Trash", Icons.Trash, PillStyle.Outline);
        moveNotebook.Click += (_, _) => MoveNotebookToTrash();

        // LOCK: locked notebook -> show only the unlock card and stop. No page info is drawn, so nothing leaks.
        if (locks.IsLocked(selectedNotebook))
        {
            var notebookCard = lockUi.CreateLockedCard("notebook", selectedNotebook.Name, selectedNotebook, RefreshAll);
            notebookCard.HorizontalAlignment = HorizontalAlignment.Left;
            moveNotebook.HorizontalAlignment = HorizontalAlignment.Right;

            var lockedScreen = new StackPanel { Spacing = 18 };
            lockedScreen.Children.Add(moveNotebook);
            lockedScreen.Children.Add(notebookCard);
            return lockedScreen;
        }

        var page0 = selectedPage;
        if (focusMode) return BuildFocusScreen(page0);

        var pages = selectedNotebook.Pages.Where(p => !p.Deleted).ToList();

        // The screen is a stack of rows: page actions, page cards, title, toolbar, editor and tip.
        var screen = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto") };

        // ---- row 0: "Pages" label, notebook buttons
        var addPage = new PillButton("New page", Icons.Add, PillStyle.Filled);
        addPage.Click += (_, _) =>
        {
            selectedPage = service.AddPage(selectedNotebook);
            ShowPage();
        };
        // LOCK: menu button (Set password / Lock now / Remove lock) for the whole notebook.
        var notebookLock = lockUi.CreateMenuButton("Notebook lock", "this notebook", selectedNotebook, RefreshAll);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        actions.Children.Add(moveNotebook);
        actions.Children.Add(notebookLock);
        actions.Children.Add(addPage);
        Grid.SetColumn(actions, 1);

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 10) };
        top.Children.Add(Ui.Label($"Pages  ·  {pages.Count}", 16, true));
        top.Children.Add(actions);
        AddRow(screen, top, 0);

        // ---- row 1: the row of pastel page cards (works like tabs)
        var cards = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        PageCard? selectedCard = null;
        var index = 0;
        foreach (var page in pages)
        {
            var captured = page;
            var isLocked = locks.IsLocked(page); // LOCK: a locked page shows "Locked" instead of its text preview
            var card = PageCard.ForPage(
                page.Title,
                isLocked ? "Locked. Enter the password to open." : page.Preview,
                isLocked,
                page == selectedPage,
                index++);
            if (page == selectedPage) selectedCard = card;
            card.Click += (_, _) =>
            {
                if (captured == selectedPage) return;
                selectedPage = captured;
                ShowPage();
            };

            var contextMenu = new ContextMenu();
            var openPage = new MenuItem { Header = "Open page" };
            openPage.Click += (_, _) =>
            {
                selectedPage = captured;
                ShowPage();
            };
            contextMenu.Items.Add(openPage);
            contextMenu.Items.Add(new Separator());
            var renamePage = new MenuItem { Header = "Rename page..." };
            renamePage.Click += async (_, _) => await RenamePageAsync(captured);
            contextMenu.Items.Add(renamePage);
            contextMenu.Items.Add(new Separator());
            lockUi.AddMenuItems(contextMenu, "this page", captured, RefreshAll);
            contextMenu.Items.Add(new Separator());
            var moveToTrash = new MenuItem { Header = "Move to Trash" };
            moveToTrash.Click += (_, _) => MovePageToTrash(captured);
            contextMenu.Items.Add(moveToTrash);
            card.ContextMenu = contextMenu;

            cards.Children.Add(card);
        }

        var addCard = PageCard.ForAdd();
        addCard.Click += (_, _) =>
        {
            selectedPage = service.AddPage(selectedNotebook);
            ShowPage();
        };
        cards.Children.Add(addCard);

        var cardScroll = new ScrollViewer
        {
            Content = cards,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 0, 0, 8)
        };
        AddRow(screen, cardScroll, 1);

        // Scroll the card row so the selected card is visible (after the screen has been laid out).
        if (selectedCard is not null)
        {
            var visibleCard = selectedCard;
            Dispatcher.UIThread.Post(() => visibleCard.BringIntoView(), DispatcherPriority.Loaded);
        }

        // LOCK: locked page -> show only the unlock card (below the cards) and stop. Title, editor and drawings stay hidden.
        if (locks.IsLocked(selectedPage))
        {
            var pageCard = lockUi.CreateLockedCard("page", selectedPage.Title, selectedPage, RefreshAll);
            pageCard.HorizontalAlignment = HorizontalAlignment.Left;
            pageCard.Margin = new Thickness(0, 12, 0, 0);
            AddRow(screen, pageCard, 2);
            return screen;
        }

        // ---- row 2: page title
        var title = Ui.Label(page0.Title, 30, true);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        title.Margin = new Thickness(0, 4, 0, 8);
        AddRow(screen, title, 2);

        // ---- row 4 (made first, because the toolbar buttons talk to it): the editor
        var editor = new PageEditor(page0) { Margin = new Thickness(0, 2, 0, 12) };
        editor.Changed += MarkChanged;                 // text or formatting changed: schedule a save
        editor.FormattingChanged += RefreshSide;       // the Study highlights panel shows highlights right away

        // ---- row 3: formatting toolbar
        var tools = BuildFormattingTools(editor);

        PillButton AddTool(string text, string? icon, Action action)
        {
            var button = new PillButton(text, icon, PillStyle.Soft, 38) { Margin = new Thickness(0, 0, 8, 6) };
            button.Click += (_, _) => action();
            tools.Children.Add(button);
            return button;
        }

        AddTool("Move to trash", Icons.Trash, () => MovePageToTrash(selectedPage));
        var focusModeButton = AddTool("Focus mode", Icons.View, ToggleFocusMode);
        ToolTip.SetTip(focusModeButton, "Focus mode (F11; Esc to exit)");

        // LOCK: menu button (Set password / Lock now / Remove lock) for this page, at the end of the toolbar.
        var pageLock = lockUi.CreateMenuButton("Page lock", "this page", page0, RefreshAll);
        pageLock.Margin = new Thickness(0, 0, 8, 6);
        tools.Children.Add(pageLock);

        AddRow(screen, tools, 3);
        AddRow(screen, editor, 4);

        // ---- row 5: tip
        var tip = Ui.Label(
            "Shortcuts: Ctrl+B / I / U / H format text · Ctrl+S save · Ctrl+Z undo · Ctrl+N new page · Ctrl+F search · F11 focus mode.",
            12, false, Palette.Muted);
        tip.TextWrapping = TextWrapping.Wrap;
        AddRow(screen, tip, 5);

        return screen;
    }

    private Control BuildFocusScreen(PageNote page)
    {
        var editor = new PageEditor(page) { Margin = new Thickness(20, 8, 20, 20) };
        editor.Changed += MarkChanged;
        editor.FormattingChanged += RefreshSide;

        var heading = Ui.Label($"{selectedNotebook.Name}  ·  {page.Title}", 15, true, Palette.Muted);
        heading.TextTrimming = TextTrimming.CharacterEllipsis;
        heading.VerticalAlignment = VerticalAlignment.Center;

        var exit = new PillButton("Exit focus mode (Esc)", Icons.Close, PillStyle.Soft, 40);
        exit.Click += (_, _) => ToggleFocusMode();
        Grid.SetColumn(exit, 1);
        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(20, 14, 20, 6)
        };
        header.Children.Add(heading);
        header.Children.Add(exit);

        var instructions = Ui.Label(
            "Ctrl+B bold  ·  Ctrl+I italic  ·  Ctrl+U underline  ·  Ctrl+H highlight  ·  Ctrl+S save  ·  Ctrl+F search",
            12, false, Palette.Muted);
        instructions.Margin = new Thickness(20, 2, 20, 4);

        var screen = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*") };
        AddRow(screen, header, 0);
        AddRow(screen, instructions, 1);
        var tools = BuildFormattingTools(editor);
        AddRow(screen, tools, 2);
        AddRow(screen, editor, 3);
        return screen;
    }

    private WrapPanel BuildFormattingTools(PageEditor editor)
    {
        var tools = new WrapPanel();
        PillButton AddTool(string text, MarkType type)
        {
            var button = new PillButton(text, null, PillStyle.Soft, 38) { Margin = new Thickness(0, 0, 8, 6) };
            button.Click += (_, _) => ApplyFormat(editor, type);
            tools.Children.Add(button);
            return button;
        }

        var boldButton = AddTool("B", MarkType.Bold);
        var italicButton = AddTool("I", MarkType.Italic);
        var highlightButton = AddTool("Highlight", MarkType.Highlight);
        var highlightPalette = CreateColorSelector("Highlight color",
            [
                ("Yellow", unchecked((int)0xFFFFEC99)),
                ("Green", unchecked((int)0xFFB7E4C7)),
                ("Blue", unchecked((int)0xFFBDE0FE)),
                ("Pink", unchecked((int)0xFFFFC8DD)),
                ("Purple", unchecked((int)0xFFDCC6F2)),
                ("Orange", unchecked((int)0xFFFFD6A5))
            ],
            colorArgb =>
            {
                editor.SetHighlightColor(colorArgb);
                editor.FocusEditor();
            });
        highlightPalette.Button.IsVisible = false;
        tools.Children.Add(highlightPalette.Button);
        tools.Children.Add(highlightPalette.Popup);
        var underlineButton = AddTool("U", MarkType.Underline);
        var formatButtons = new Dictionary<MarkType, PillButton>
        {
            [MarkType.Bold] = boldButton,
            [MarkType.Italic] = italicButton,
            [MarkType.Highlight] = highlightButton,
            [MarkType.Underline] = underlineButton
        };
        formatButtons[MarkType.Bold].SetLabelFont(FontWeight.Bold, FontStyle.Normal, false);
        formatButtons[MarkType.Italic].SetLabelFont(FontWeight.Normal, FontStyle.Italic, false);
        formatButtons[MarkType.Underline].SetLabelFont(FontWeight.Normal, FontStyle.Normal, true);
        ToolTip.SetTip(formatButtons[MarkType.Bold], "Bold (Ctrl+B)");
        ToolTip.SetTip(formatButtons[MarkType.Italic], "Italic (Ctrl+I)");
        ToolTip.SetTip(formatButtons[MarkType.Highlight], "Highlight (Ctrl+H)");
        ToolTip.SetTip(formatButtons[MarkType.Underline], "Underline (Ctrl+U)");

        var drawButton = new PillButton("Draw", Icons.Edit, PillStyle.Soft, 38)
        {
            Margin = new Thickness(0, 0, 8, 6)
        };
        drawButton.Click += (_, _) => editor.BeginDrawing();
        tools.Children.Add(drawButton);

        var drawingTools = new List<Control>();
        void AddDrawingTool(Control control)
        {
            control.Margin = new Thickness(0, 0, 8, 6);
            control.IsVisible = false;
            tools.Children.Add(control);
            drawingTools.Add(control);
        }

        PillButton DrawingAction(string text, Action action, PillStyle style = PillStyle.Soft)
        {
            var button = new PillButton(text, null, style, 38);
            button.Click += (_, _) => action();
            return button;
        }

        AddDrawingTool(DrawingAction("Save", editor.FinishDrawing, PillStyle.Filled));
        AddDrawingTool(DrawingAction("Undo line", editor.UndoDrawingLine));
        AddDrawingTool(DrawingAction("Clear drawing", editor.ClearDrawing));
        AddDrawingTool(DrawingAction("Save as PNG", editor.ExportDrawing));
        AddDrawingTool(DrawingAction("Cancel", editor.CancelDrawing, PillStyle.Outline));

        var penType = new ComboBox
        {
            ItemsSource = new[] { DrawingToolType.Pen, DrawingToolType.Marker, DrawingToolType.Highlighter },
            SelectedItem = DrawingToolType.Pen,
            Width = 125,
            Height = 38
        };
        ToolTip.SetTip(penType, "Pen type");
        penType.SelectionChanged += (_, _) =>
        {
            if (penType.SelectedItem is DrawingToolType type) editor.SetDrawingTool(type);
        };
        AddDrawingTool(penType);

        var thickness = new ComboBox
        {
            ItemsSource = new[] { 1, 2, 3, 5, 8, 12, 16, 24 },
            SelectedItem = 3,
            Width = 78,
            Height = 38
        };
        ToolTip.SetTip(thickness, "Pen thickness");
        thickness.SelectionChanged += (_, _) =>
        {
            if (thickness.SelectedItem is int size) editor.SetPenThickness(size);
        };
        AddDrawingTool(thickness);

        var penPalette = CreateColorSelector("Pen color",
            [
                ("Black", unchecked((int)0xFF242424)),
                ("Red", unchecked((int)0xFFE53935)),
                ("Blue", unchecked((int)0xFF1976D2)),
                ("Green", unchecked((int)0xFF2E7D32)),
                ("Purple", unchecked((int)0xFF5E51B7)),
                ("Orange", unchecked((int)0xFFEF6C00))
            ],
            editor.SetPenColor);
        AddDrawingTool(penPalette.Button);
        tools.Children.Add(penPalette.Popup);

        var eraserButton = DrawingAction("Eraser", () =>
            editor.SetDrawingTool(editor.ActiveDrawingTool == DrawingToolType.Eraser
                ? DrawingToolType.Pen
                : DrawingToolType.Eraser));
        AddDrawingTool(eraserButton);

        editor.DrawingToolChanged += tool =>
        {
            eraserButton.Look = tool == DrawingToolType.Eraser ? PillStyle.Filled : PillStyle.Soft;
            if (tool != DrawingToolType.Eraser) penType.SelectedItem = tool;
        };
        editor.DrawingModeChanged += active =>
        {
            drawButton.Look = active ? PillStyle.Filled : PillStyle.Soft;
            foreach (var button in drawingTools)
                button.IsVisible = active;
            if (!active) penPalette.Popup.IsOpen = false;
        };

        void RefreshFormattingTools()
        {
            foreach (var (type, button) in formatButtons)
                button.Look = editor.IsOn(type) ? PillStyle.Filled : PillStyle.Soft;
            var highlightActive = editor.IsOn(MarkType.Highlight);
            highlightPalette.Button.IsVisible = highlightActive;
            if (!highlightActive) highlightPalette.Popup.IsOpen = false;
        }
        editor.StateChanged += RefreshFormattingTools;
        RefreshFormattingTools();
        return tools;
    }

    private static (PillButton Button, Popup Popup) CreateColorSelector(
        string label,
        (string Name, int Argb)[] colors,
        Action<int> selected)
    {
        var button = new PillButton(label, null, PillStyle.Soft, 38)
        {
            Margin = new Thickness(0, 0, 8, 6)
        };
        var swatches = new WrapPanel();
        Popup? popup = null;
        foreach (var option in colors)
        {
            var swatch = new Border
            {
                Width = 26,
                Height = 26,
                Margin = new Thickness(2),
                CornerRadius = new CornerRadius(13),
                BorderThickness = new Thickness(1),
                BorderBrush = Palette.Line,
                Background = new SolidColorBrush(Avalonia.Media.Color.FromUInt32(unchecked((uint)option.Argb))),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            ToolTip.SetTip(swatch, option.Name);
            swatch.Tapped += (_, e) =>
            {
                e.Handled = true;
                selected(option.Argb);
                if (popup is not null) popup.IsOpen = false;
            };
            swatches.Children.Add(swatch);
        }

        popup = new Popup
        {
            PlacementTarget = button,
            Placement = PlacementMode.Bottom,
            VerticalOffset = 6,
            IsLightDismissEnabled = true,
            Child = new Border
            {
                Background = Palette.White,
                BorderBrush = Palette.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(8),
                Child = swatches
            }
        };
        button.Click += (_, _) => popup.IsOpen = !popup.IsOpen;
        return (button, popup);
    }

    private async Task RenamePageAsync(PageNote page)
    {
        var title = await AppDialogs.PromptAsync(this, "Rename page", "Enter a new page name:",
            page.Title, "Save");
        if (string.IsNullOrWhiteSpace(title)) return;

        service.RenamePage(page, title);
        if (page == selectedPage) RefreshCurrentView();
        else ShowPage();
    }

    private void MovePageToTrash(PageNote page)
    {
        var owner = selectedNotebook;
        var wasSelected = page == selectedPage;
        service.MoveToTrash(page);
        if (wasSelected) selectedPage = service.GetFirstActivePage(owner);
        ShowPage();
        ShowToast("Page moved to Trash", () =>
        {
            service.Restore(page);
            if (owner.Deleted)
            {
                ShowToast("Page restored (its notebook is in Trash)");
                return;
            }
            if (wasSelected)
            {
                selectedNotebook = owner;
                selectedPage = page;
            }
            RefreshNotebooks();
            ShowPage();
        });
    }

    /// <summary>B / I / U / Highlight (button): switch the style for the selected text, then give the cursor back to the editor.</summary>
    private static void ApplyFormat(PageEditor editor, MarkType type)
    {
        editor.Toggle(type);
        editor.FocusEditor(); // clicking the button took the focus away; give it back so typing continues
    }

    /// <summary>"Move notebook to Trash": no confirmation, because the toast offers Undo.</summary>
    private void MoveNotebookToTrash() => MoveNotebookToTrash(selectedNotebook);

    private void MoveNotebookToTrash(Notebook notebook)
    {
        var wasSelected = notebook == selectedNotebook;
        service.MoveToTrash(notebook);

        if (wasSelected)
        {
            var nextNotebook = service.GetActiveNotebooks().FirstOrDefault();
            if (nextNotebook is not null)
            {
                selectedNotebook = nextNotebook;
                selectedPage = service.GetFirstActivePage(nextNotebook);
            }
        }

        RefreshCurrentView();

        ShowToast("Notebook moved to Trash", () =>
        {
            service.Restore(notebook);
            selectedNotebook = notebook;
            selectedPage = service.GetFirstActivePage(notebook);
            RefreshNotebooks();
            ShowPage();
        });
    }

}
