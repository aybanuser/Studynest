using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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

        var pages = selectedNotebook.Pages.Where(p => !p.Deleted).ToList();

        // The screen is a stack of rows: top row, page cards, title, toolbar, editor (takes the rest), drawings, tip.
        var screen = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,*,Auto,Auto") };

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

        var page0 = selectedPage;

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
        var tools = new WrapPanel();

        PillButton AddTool(string text, string? icon, Action action)
        {
            var button = new PillButton(text, icon, PillStyle.Soft, 38) { Margin = new Thickness(0, 0, 8, 6) };
            button.Click += (_, _) => action();
            tools.Children.Add(button);
            return button;
        }

        // FORMATTING: each button switches its style on/off for the selected text (real formatting, no symbols).
        var formatButtons = new Dictionary<MarkType, PillButton>
        {
            [MarkType.Bold] = AddTool("B", null, () => ApplyFormat(editor, MarkType.Bold)),
            [MarkType.Italic] = AddTool("I", null, () => ApplyFormat(editor, MarkType.Italic)),
            [MarkType.Highlight] = AddTool("Highlight", null, () => ApplyFormat(editor, MarkType.Highlight)),
            [MarkType.Underline] = AddTool("U", null, () => ApplyFormat(editor, MarkType.Underline)),
        };
        formatButtons[MarkType.Bold].SetLabelFont(FontWeight.Bold, FontStyle.Normal, false);
        formatButtons[MarkType.Italic].SetLabelFont(FontWeight.Normal, FontStyle.Italic, false);
        formatButtons[MarkType.Underline].SetLabelFont(FontWeight.Normal, FontStyle.Normal, true);
        ToolTip.SetTip(formatButtons[MarkType.Bold], "Bold (Ctrl+B)");
        ToolTip.SetTip(formatButtons[MarkType.Italic], "Italic (Ctrl+I)");
        ToolTip.SetTip(formatButtons[MarkType.Highlight], "Highlight (Ctrl+H)");
        ToolTip.SetTip(formatButtons[MarkType.Underline], "Underline (Ctrl+U)");

        // Light up B / I / U / Highlight when the text under the cursor has that style
        // (HCI: "visibility of system status", the user can see what is applied).
        editor.StateChanged += () =>
        {
            foreach (var (type, button) in formatButtons)
                button.Look = editor.IsOn(type) ? PillStyle.Filled : PillStyle.Soft;
        };

        AddTool("Draw", Icons.Edit, AddDrawing);
        AddTool("Move to trash", Icons.Trash, () =>
        {
            // No "Are you sure?" box: the page only goes to Trash, and the toast offers Undo.
            var trashedPage = selectedPage;
            var owner = selectedNotebook;
            service.MoveToTrash(trashedPage);
            selectedPage = service.GetFirstActivePage(owner);
            ShowPage();
            ShowToast("Page moved to Trash", () =>
            {
                service.Restore(trashedPage);
                if (owner.Deleted)
                {
                    ShowToast("Page restored (its notebook is in Trash)");
                    return;
                }
                selectedNotebook = owner;
                selectedPage = trashedPage;
                RefreshNotebooks();
                ShowPage();
            });
        });

        // LOCK: menu button (Set password / Lock now / Remove lock) for this page, at the end of the toolbar.
        var pageLock = lockUi.CreateMenuButton("Page lock", "this page", page0, RefreshAll);
        pageLock.Margin = new Thickness(0, 0, 8, 6);
        tools.Children.Add(pageLock);

        AddRow(screen, tools, 3);
        AddRow(screen, editor, 4);

        // ---- row 5: saved drawings, small previews below the editor. Click one to edit it.
        var blocks = page0.Drawings;
        if (blocks.Count > 0)
        {
            var drawings = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 8) };
            drawings.Children.Add(Ui.Label(
                $"Saved drawings ({blocks.Count}/{PageNote.MaxDrawings})  ·  click one to edit", 12, true, Palette.Muted));

            // Always 3 equal slots, filled from the left, so the previews keep the same size as you add more.
            var slots = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), Height = 120 };
            for (var i = 0; i < blocks.Count && i < PageNote.MaxDrawings; i++)
            {
                var block = blocks[i];
                var preview = new DrawingPreview(block.Strokes)
                {
                    Margin = new Thickness(0, 0, i < PageNote.MaxDrawings - 1 ? 12 : 0, 0)
                };
                preview.Click += (_, _) => EditDrawing(block);
                Grid.SetColumn(preview, i);
                slots.Children.Add(preview);
            }
            drawings.Children.Add(slots);
            AddRow(screen, drawings, 5);
        }

        // ---- row 6: tip
        var tip = Ui.Label(
            "Tip: select text, then press B, I, U or Highlight (Ctrl+B / I / U / H). Highlights appear in the Study List. Press Draw to sketch.",
            12, false, Palette.Muted);
        tip.TextWrapping = TextWrapping.Wrap;
        AddRow(screen, tip, 6);

        return screen;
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

    // ---------------------------------------------------------------- drawings

    /// <summary>"Draw" button: opens the drawing window for a NEW drawing (at most PageNote.MaxDrawings per page).</summary>
    private void AddDrawing()
    {
        if (selectedPage.Drawings.Count >= PageNote.MaxDrawings)
        {
            ShowToast($"Maximum of {PageNote.MaxDrawings} drawings per page");
            return;
        }
        EditDrawing(null);
    }

    /// <summary>
    /// Opens the drawing window. block = null makes a new drawing; otherwise that drawing is edited.
    /// Save puts it below the editor. Saving an empty drawing removes it.
    /// </summary>
    private async void EditDrawing(DrawingBlock? block)
    {
        var page = selectedPage;
        var blocks = page.Drawings;

        var dialog = new DrawingDialog(block?.Strokes ?? new List<List<System.Drawing.Point>>());
        var saved = await dialog.ShowDialog<bool>(this);
        if (!saved) return;

        if (block is null)
        {
            if (dialog.Strokes.Count == 0) return; // nothing drawn, nothing to add
            blocks.Add(new DrawingBlock { Strokes = dialog.Strokes });
        }
        else if (dialog.Strokes.Count == 0)
        {
            blocks.Remove(block); // the user cleared it and saved
        }
        else
        {
            block.Strokes = dialog.Strokes;
        }

        MarkChanged(); // the page's drawings changed, so save
        if (selectedPage == page && currentView == ViewKind.Notes)
            ShowPage(); // rebuild so the previews below the editor are up to date
    }
}
