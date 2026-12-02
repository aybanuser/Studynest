using System.Drawing.Drawing2D;
using StudyNest.Models;
using StudyNest.Services;
using StudyNest.Views; // DrawingDialog, DrawingRenderer, CanvasPanel (reused as they are)

namespace StudyNest.ModernUI;

/// <summary>
/// The redesigned main window: purple shell, rounded white workspace, pastel page cards and a right-hand
/// panel with a calendar and study highlights. It uses the same services and lock rules as StudyNestForm.
/// </summary>
internal sealed class ModernStudyNestForm : Form
{
    private enum ViewKind { Notes, Study, Trash }

    // The name shown in the profile row of the right panel. Change it if you like.
    private const string UserName = "User";

    private const int SidebarWidth = 236;
    private const int SidePanelWidth = 304;
    private const int ShellInset = 24;
    private const int HighlightTop = 398;

    private readonly NotebookService service = new();
    private readonly LockService locks = new();
    private readonly ModernLockUi lockUi;

    private Notebook selectedNotebook;
    private PageNote selectedPage;
    private ViewKind currentView = ViewKind.Notes;
    private int sidebarShown = SidebarWidth;   // how much of the sidebar is visible right now (0 .. SidebarWidth)
    private bool workspaceOpen = true;          // true = the workspace is laid out to the right of the sidebar
    private string lastSideSignature = "";      // lets RefreshSide skip rebuilding when nothing changed
    private bool sidebarOpen = true;
    private int animFrom, animTo;      // sidebar width at the start / end of the slide
    private long animStart;            // when the slide started (milliseconds)
    private const int AnimMs = 380;    // the slide always takes this long, however slow a frame is
    private Action? layoutBody; // re-positions the controls inside "body" when the window is resized

    private RoundedPanel shell = null!;
    private RoundedPanel sidebarHost = null!; // clips the sidebar while it slides
    private RoundedPanel sidebar = null!;
    private RoundedPanel workspace = null!;
    private RoundedPanel side = null!;
    private RoundedPanel highlightHost = null!;
    private RoundedPanel toast = null!;
    private Panel body = null!;
    private TransparentFlow notebookList = null!;
    private SidebarItem navNotes = null!;
    private SidebarItem navStudy = null!;
    private SidebarItem navTrash = null!;
    private PillButton toggle = null!;
    private PillButton addNotebookButton = null!;
    private Label titleLabel = null!;
    private Label toastLabel = null!;
    private RoundedInput search = null!;
    private ListRow profile = null!;
    private TextBox pageEditor = null!;
    private System.Windows.Forms.Timer sidebarTimer = null!;
    private System.Windows.Forms.Timer toastTimer = null!;
    private System.Windows.Forms.Timer searchTimer = null!;

    public ModernStudyNestForm()
    {
        selectedNotebook = service.Notebooks[0];
        selectedPage = selectedNotebook.Pages[0];
        Text = "StudyNest";
        Font = ModernTheme.Ui(10);
        BackColor = ModernTheme.Lavender;
        MinimumSize = new Size(1100, 760);
        Size = new Size(1320, 820);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        KeyPreview = true; // lets the form see Ctrl+S before any control does
        KeyDown += StudyNestForm_KeyDown;
        lockUi = new ModernLockUi(locks, this); // must be created before BuildShell/ShowPage use it
        BuildShell();
        RefreshNotebooks();
        ShowPage();
    }

    // ---------------------------------------------------------------- window background

    /// <summary>Paints the soft lavender-to-pink gradient behind the purple shell.</summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var rect = ClientRectangle;
        if (rect.Width < 2 || rect.Height < 2) return;
        var g = e.Graphics;
        using (var brush = new LinearGradientBrush(rect, Color.White, Color.White, 55f))
        {
            brush.InterpolationColors = new ColorBlend
            {
                Positions = [0f, 0.55f, 1f],
                Colors = [Color.FromArgb(236, 231, 255), Color.FromArgb(226, 214, 250), Color.FromArgb(246, 222, 243)]
            };
            g.FillRectangle(brush, rect);
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var ring = new Pen(Color.FromArgb(150, 255, 255, 255), 1.5f);
        g.DrawEllipse(ring, 54, 3, 20, 20);
        g.DrawEllipse(ring, rect.Right - 46, rect.Bottom - 24, 20, 20);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        sidebarTimer.Dispose();
        toastTimer.Dispose();
        searchTimer.Dispose();
        base.OnFormClosed(e);
    }

    // ---------------------------------------------------------------- keyboard

    private void StudyNestForm_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.S)
        {
            SaveCurrentPage();
            e.Handled = true;
        }
    }

    private void SaveCurrentPage()
    {
        // Data is bound to selectedPage.Content (set on TextChanged), so no explicit service call is needed.
        ShowToast("Page saved");
    }

    // ---------------------------------------------------------------- building the shell

    private void BuildShell()
    {
        // shell = the purple rounded frame. Its ShadowSize leaves a margin around it for the soft shadow.
        shell = new RoundedPanel { Fill = ModernTheme.ShellPurple, Radius = 32, ShadowSize = ShellInset };
        sidebar = new RoundedPanel { Fill = Color.Transparent };
        workspace = new RoundedPanel { Fill = Color.White, Radius = 26 };
        Controls.Add(shell);
        sidebarHost = new RoundedPanel { Fill = Color.Transparent };
        shell.Controls.Add(sidebarHost);
        sidebarHost.Controls.Add(sidebar);
        shell.Controls.Add(workspace);

        sidebarTimer = new System.Windows.Forms.Timer { Interval = 8 };
        sidebarTimer.Tick += (_, _) => AnimateSidebar();
        toastTimer = new System.Windows.Forms.Timer { Interval = 1800 };
        toastTimer.Tick += (_, _) => { toastTimer.Stop(); toast.Visible = false; };

        BuildSidebar();
        BuildWorkspace();

        // Every region is positioned by hand, so the order controls are added in never matters.
        Resize += (_, _) => LayoutShell();
        sidebar.Resize += (_, _) => LayoutSidebar();
        workspace.Resize += (_, _) => LayoutWorkspace();
        side.Resize += (_, _) => LayoutSide();
        body.Resize += (_, _) => layoutBody?.Invoke();
        LayoutShell();
    }

    private void LayoutShell()
    {
        shell.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
        var inner = InnerBounds();
        PlaceSidebar(inner);
        var left = inner.X + (workspaceOpen ? SidebarWidth : 12);
        workspace.SetBounds(left, inner.Y + 12, Math.Max(0, inner.Right - 12 - left), Math.Max(0, inner.Height - 24));
    }

    private Rectangle InnerBounds() =>
        new(ShellInset, ShellInset, Math.Max(0, shell.Width - ShellInset * 2), Math.Max(0, shell.Height - ShellInset * 2));

    /// <summary>
    /// Moves ONLY the sidebar (cheap). The host clips it, so it slides in and out of the left edge.
    /// The big workspace is not touched while sliding, which is what keeps the animation smooth.
    /// </summary>
    private void PlaceSidebar(Rectangle inner)
    {
        sidebarHost.Visible = sidebarShown > 0;
        sidebarHost.SetBounds(inner.X, inner.Y, sidebarShown, inner.Height);
        sidebar.SetBounds(sidebarShown - SidebarWidth, 0, SidebarWidth, inner.Height);
    }

    private void ToggleSidebar()
    {
        sidebarOpen = !sidebarOpen;
        if (sidebarOpen && !workspaceOpen)
        {
            workspaceOpen = true; // opening: make room for the sidebar first, then slide it in
            LayoutShell();
        }
        animFrom = sidebarShown;
        animTo = sidebarOpen ? SidebarWidth : 0;
        animStart = Environment.TickCount64;
        sidebarTimer.Start();
    }

    /// <summary>Time-based slide with an ease-out curve. Only the sidebar moves on each frame.</summary>
    private void AnimateSidebar()
    {
        var t = Math.Min(1.0, (Environment.TickCount64 - animStart) / (double)AnimMs);
        var eased = 1 - Math.Pow(1 - t, 3);
        sidebarShown = (int)Math.Round(animFrom + (animTo - animFrom) * eased);
        PlaceSidebar(InnerBounds());
        if (t < 1) return;

        sidebarTimer.Stop();
        if (!sidebarOpen && workspaceOpen)
        {
            workspaceOpen = false; // closing: once the sidebar is gone, let the workspace grow into the space (one relayout)
            LayoutShell();
        }
    }

    /// <summary>The workspace width at rest (used to decide whether the right panel fits).</summary>
    private int FinalWorkspaceWidth() =>
        Math.Max(0, ClientSize.Width - ShellInset * 2 - 12 - (workspaceOpen ? SidebarWidth : 12));

    // ---------------------------------------------------------------- sidebar

    private void BuildSidebar()
    {
        sidebar.Controls.Add(new Avatar(40) { Letter = "S", Fill = Color.White, Fore = ModernTheme.Primary, BackColor = ModernTheme.ShellPurple, Location = new Point(22, 26) });
        sidebar.Controls.Add(new Label { Text = "StudyNest", Font = ModernTheme.Ui(17, FontStyle.Bold), ForeColor = Color.White, BackColor = ModernTheme.ShellPurple, AutoSize = true, Location = new Point(72, 29) });

        sidebar.Controls.Add(SectionLabel("MENU", 100));
        navNotes = NavItem("All notes", Glyph.Home, 126, () => { if (currentView != ViewKind.Notes) ShowPage(); });
        navStudy = NavItem("Study List", Glyph.Star, 174, () => { if (currentView != ViewKind.Study) ShowStudyList(); });
        navTrash = NavItem("Trash", Glyph.Trash, 222, () => { if (currentView != ViewKind.Trash) ShowTrash(); });
        sidebar.Controls.AddRange([navNotes, navStudy, navTrash]);

        sidebar.Controls.Add(SectionLabel("NOTEBOOKS", 292));
        notebookList = new TransparentFlow { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = ModernTheme.ShellPurple };
        sidebar.Controls.Add(notebookList);

        addNotebookButton = new PillButton("New notebook", Glyph.Add, PillStyle.Glass) { AutoFit = false, Size = new Size(SidebarWidth - 44, 42), BackColor = ModernTheme.ShellPurple, AccessibleName = "Add notebook" };
        addNotebookButton.Click += (_, _) => AddNotebook();
        sidebar.Controls.Add(addNotebookButton);
    }

    private void LayoutSidebar()
    {
        notebookList.SetBounds(0, 318, SidebarWidth, Math.Max(0, sidebar.Height - 318 - 84));
        addNotebookButton.Location = new Point(22, Math.Max(0, sidebar.Height - 66));
    }

    private static Label SectionLabel(string text, int y) => new()
    {
        Text = text,
        Font = ModernTheme.Ui(8, FontStyle.Bold),
        ForeColor = ModernTheme.SidebarText,
        BackColor = ModernTheme.ShellPurple,
        AutoSize = true,
        Location = new Point(26, y)
    };

    private static SidebarItem NavItem(string text, string icon, int y, Action action)
    {
        var item = new SidebarItem(text) { IconText = icon, Location = new Point(0, y), Size = new Size(SidebarWidth - 14, 44) };
        item.Click += (_, _) => action();
        return item;
    }

    private void UpdateNav()
    {
        navNotes.Active = currentView == ViewKind.Notes;
        navStudy.Active = currentView == ViewKind.Study;
        navTrash.Active = currentView == ViewKind.Trash;
    }

    private void RefreshNotebooks()
    {
        var books = service.Notebooks.ToList();
        var existing = notebookList.Controls.OfType<SidebarItem>().ToList();

        // Same notebooks as before? Just update the rows that are already there (no rebuild, so no flicker).
        if (existing.Count == books.Count && existing.Select(row => row.Tag).SequenceEqual(books.Cast<object>()))
        {
            for (var i = 0; i < existing.Count; i++)
            {
                existing[i].Text = books[i].Name;
                existing[i].Badge = books[i].Initials;
                existing[i].Locked = locks.HasLock(books[i]);
                existing[i].Active = books[i] == selectedNotebook;
                existing[i].Invalidate();
            }
            return;
        }

        NativeUi.Freeze(notebookList);
        notebookList.SuspendLayout();
        ClearControls(notebookList);
        foreach (var notebook in service.Notebooks)
        {
            var item = new SidebarItem(notebook.Name)
            {
                Tag = notebook,
                Badge = notebook.Initials,
                Indicator = false,
                Locked = locks.HasLock(notebook), // LOCK: shows a small lock icon for notebooks with a password
                Active = notebook == selectedNotebook,
                Size = new Size(SidebarWidth - 18, 44),
                Margin = new Padding(0, 0, 0, 2)
            };
            var captured = notebook;
            item.Click += (_, _) =>
            {
                selectedNotebook = captured;
                selectedPage = service.GetFirstActivePage(captured);
                RefreshNotebooks();
                ShowPage();
            };
            notebookList.Controls.Add(item);
        }
        notebookList.ResumeLayout();
        NativeUi.Thaw(notebookList);
    }

    // LOCK: redraw the sidebar (lock icons) AND the page. Used after any lock change or unlock.
    private void RefreshAll()
    {
        RefreshNotebooks();
        ShowPage();
    }

    // ---------------------------------------------------------------- workspace (header + body + right panel)

    private void BuildWorkspace()
    {
        toggle = new PillButton("", Glyph.Menu, PillStyle.Soft) { AutoFit = false, Size = new Size(42, 42), AccessibleName = "Toggle sidebar" };
        toggle.Click += (_, _) => ToggleSidebar();

        titleLabel = new Label
        {
            Font = ModernTheme.Ui(22, FontStyle.Bold),
            ForeColor = ModernTheme.Primary,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };

        search = new RoundedInput(Glyph.Search) { PlaceholderText = "Search notebooks and pages..." };
        searchTimer = new System.Windows.Forms.Timer { Interval = 280 };
        searchTimer.Tick += (_, _) => { searchTimer.Stop(); Search(search.Value); };
        search.ValueChanged += (_, _) => { searchTimer.Stop(); searchTimer.Start(); };

        body = new Panel { BackColor = Color.White };

        toastLabel = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White, BackColor = Color.Transparent, Font = ModernTheme.Ui(10, FontStyle.Bold) };
        toast = new RoundedPanel { Fill = ModernTheme.Ink, Radius = 20, Visible = false, Size = new Size(160, 40) };
        toast.Controls.Add(toastLabel);

        BuildSide();
        workspace.Controls.AddRange([toggle, titleLabel, search, body, side, toast]);
    }

    private void LayoutWorkspace()
    {
        var w = workspace.Width;
        var h = workspace.Height;
        var showSide = FinalWorkspaceWidth() >= 980; // on a narrow window the right panel hides itself (decided by the END size, so it never flickers mid-slide)
        side.Visible = showSide;
        var mainWidth = showSide ? w - SidePanelWidth - 12 : w;
        if (showSide) side.SetBounds(w - SidePanelWidth - 12, 12, SidePanelWidth, Math.Max(0, h - 24));

        const int pad = 32;
        toggle.Location = new Point(pad - 8, 22);
        var searchWidth = Math.Min(290, Math.Max(160, mainWidth / 3));
        search.SetBounds(mainWidth - pad - searchWidth, 22, searchWidth, 42);
        var titleLeft = toggle.Right + 14;
        titleLabel.SetBounds(titleLeft, 22, Math.Max(0, search.Left - 14 - titleLeft), 42);
        body.SetBounds(pad, 86, Math.Max(0, mainWidth - pad * 2), Math.Max(0, h - 86 - 18));
        toast.Location = new Point((w - toast.Width) / 2, Math.Max(0, h - 76));
    }

    private void SetTitle(string text) => titleLabel.Text = text;

    private void ShowToast(string text)
    {
        toastLabel.Text = text;
        toast.Width = TextRenderer.MeasureText(text, toastLabel.Font).Width + 56;
        toast.Location = new Point((workspace.Width - toast.Width) / 2, Math.Max(0, workspace.Height - 76));
        toast.Visible = true;
        toast.BringToFront();
        toastTimer.Stop();
        toastTimer.Start();
    }

    // ---------------------------------------------------------------- right panel (profile, calendar, highlights)

    private void BuildSide()
    {
        side = new RoundedPanel { Fill = ModernTheme.Lavender, Radius = 24 };
        profile = new ListRow
        {
            Hoverable = false,
            Letter = char.ToUpperInvariant(UserName[0]).ToString(),
            Title = UserName,
            Location = new Point(18, 20),
            Size = new Size(SidePanelWidth - 36, 52)
        };
        var calendar = new MiniCalendar { Location = new Point(18, 90) };
        var heading = new Label { Text = "Study highlights", Font = ModernTheme.Ui(12, FontStyle.Bold), ForeColor = ModernTheme.Primary, BackColor = Color.Transparent, AutoSize = true, Location = new Point(24, 366) };
        var seeAll = new Label { Text = "See all", Font = ModernTheme.Ui(9.5f, FontStyle.Bold), ForeColor = ModernTheme.Primary, BackColor = Color.Transparent, AutoSize = true, Cursor = Cursors.Hand };
        seeAll.Location = new Point(SidePanelWidth - 24 - seeAll.PreferredWidth, 370);
        seeAll.Click += (_, _) => ShowStudyList();
        highlightHost = new RoundedPanel { Fill = Color.Transparent, Location = new Point(12, HighlightTop), Size = new Size(SidePanelWidth - 24, 200) };
        side.Controls.AddRange([profile, calendar, heading, seeAll, highlightHost]);
    }

    private void LayoutSide()
    {
        highlightHost.SetBounds(12, HighlightTop, SidePanelWidth - 24, Math.Max(0, side.Height - HighlightTop - 14));
    }

    /// <summary>Refreshes the notebook count and the highlight list in the right panel.</summary>
    private void RefreshSide()
    {
        profile.Subtitle = $"{service.Notebooks.Count()} notebooks";
        profile.Invalidate();

        var locked = locks.IsLocked(selectedNotebook); // LOCK: a locked notebook must not reveal its highlights
        var pages = new List<PageNote>();
        if (!locked)
            pages = service.GetHighlightedPages(selectedNotebook).Where(p => !locks.IsLocked(p)).Take(4).ToList();

        // Nothing changed since last time? Leave the list alone (no rebuild, so no flicker).
        var signature = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(selectedNotebook) + "|" + locked + "|" +
                        string.Join("|", pages.Select(p => p.Title + "\u0001" + p.StudyText));
        if (signature == lastSideSignature) return;
        lastSideSignature = signature;

        NativeUi.Freeze(highlightHost);
        ClearControls(highlightHost);

        if (pages.Count == 0)
        {
            highlightHost.Controls.Add(new Label
            {
                Text = locked ? "This notebook is locked." : "Highlight key text on a page and it will show up here.",
                Font = ModernTheme.Ui(9.5f),
                ForeColor = ModernTheme.Muted,
                BackColor = Color.Transparent,
                Location = new Point(8, 6),
                Size = new Size(SidePanelWidth - 48, 44)
            });
            NativeUi.Thaw(highlightHost);
            return;
        }

        for (var i = 0; i < pages.Count; i++)
        {
            var page = pages[i];
            var row = new ListRow
            {
                Letter = FirstLetter(page.Title),
                Title = page.Title,
                Subtitle = Snippet(page.StudyText),
                AccentIndex = i,
                Location = new Point(0, i * 56),
                Size = new Size(SidePanelWidth - 24, 52)
            };
            row.Click += (_, _) => { selectedPage = page; ShowPage(); };
            highlightHost.Controls.Add(row);
        }
        NativeUi.Thaw(highlightHost);
    }

    private static string FirstLetter(string? text) =>
        string.IsNullOrWhiteSpace(text) ? "\u2022" : char.ToUpperInvariant(text.Trim()[0]).ToString();

    private static string Snippet(string? text)
    {
        var clean = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length <= 38 ? clean : clean[..38] + "\u2026";
    }

    // ---------------------------------------------------------------- page screen

    private void ShowPage() => SwapBody(BuildPageScreen);

    private void BuildPageScreen()
    {
        currentView = ViewKind.Notes;
        UpdateNav();
        SetTitle(selectedNotebook.Name);
        RefreshSide();
        body.AutoScroll = false;
        layoutBody = null;

        // LOCK: locked notebook -> show only the unlock card and stop. No page info is drawn, so nothing leaks.
        if (locks.IsLocked(selectedNotebook))
        {
            var notebookCard = lockUi.CreateLockedCard("notebook", selectedNotebook.Name, selectedNotebook, RefreshAll);
            notebookCard.Location = new Point(2, 18);
            body.Controls.Add(notebookCard);
            return;
        }

        var pages = selectedNotebook.Pages.Where(p => !p.Deleted).ToList();

        // ---- top row: "Pages" label, notebook lock menu, "New page" button
        var heading = new Label { Text = $"Pages  \u00B7  {pages.Count}", Font = ModernTheme.Ui(12, FontStyle.Bold), ForeColor = ModernTheme.Ink, BackColor = Color.Transparent, AutoSize = true };
        var addPage = new PillButton("New page", Glyph.Add, PillStyle.Filled);
        addPage.Click += (_, _) => { selectedPage = service.AddPage(selectedNotebook); ShowPage(); };
        // LOCK: menu button (Set password / Lock now / Remove lock) for the whole notebook.
        var notebookLock = lockUi.CreateMenuButton("Notebook lock", "this notebook", selectedNotebook, RefreshAll);

        // ---- the row of pastel page cards
        var tabs = new FlowLayoutPanel { AutoScroll = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.White };
        PageCard? selectedCard = null;
        var index = 0;
        foreach (var page in pages)
        {
            var captured = page;
            var isLocked = locks.IsLocked(page); // LOCK: a locked page shows "Locked" instead of its text preview
            var card = new PageCard
            {
                Title = page.Title,
                Preview = isLocked ? "Locked. Enter the password to open." : page.Preview,
                Locked = isLocked,
                Selected = page == selectedPage,
                PaletteIndex = index++,
                Margin = new Padding(0, 0, 8, 0)
            };
            if (card.Selected) selectedCard = card;
            card.Click += (_, _) => { if (captured == selectedPage) return; selectedPage = captured; ShowPage(); };
            tabs.Controls.Add(card);
        }
        var addTab = new PageCard { AddMode = true, Size = new Size(96, 118), Margin = new Padding(0) };
        addTab.Click += (_, _) => { selectedPage = service.AddPage(selectedNotebook); ShowPage(); };
        tabs.Controls.Add(addTab);
        body.Controls.AddRange([heading, addPage, notebookLock, tabs]);

        int LayoutTop()
        {
            var w = body.ClientSize.Width;
            heading.Location = new Point(2, 8);
            addPage.Location = new Point(w - addPage.Width, 0);
            notebookLock.Location = new Point(addPage.Left - 10 - notebookLock.Width, 0);
            tabs.SetBounds(0, 48, w, 142);
            return w;
        }

        // LOCK: locked page -> show only the unlock card (below the cards) and stop. Title, editor and drawing stay hidden.
        if (locks.IsLocked(selectedPage))
        {
            var pageCard = lockUi.CreateLockedCard("page", selectedPage.Title, selectedPage, RefreshAll);
            body.Controls.Add(pageCard);
            layoutBody = () => { LayoutTop(); pageCard.Location = new Point(2, 206); };
            layoutBody();
            ScrollCardIntoView(tabs, selectedCard);
            return;
        }

        // ---- title + formatting toolbar
        var title = new Label { Text = selectedPage.Title, Font = ModernTheme.Ui(26, FontStyle.Bold), ForeColor = ModernTheme.Ink, BackColor = Color.Transparent, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        var tools = new FlowLayoutPanel { WrapContents = false, BackColor = Color.White };
        AddTool(tools, "B", FontStyle.Bold, () => pageEditor.SelectedText = $"**{pageEditor.SelectedText}**");
        AddTool(tools, "I", FontStyle.Italic, () => pageEditor.SelectedText = $"_{pageEditor.SelectedText}_");
        AddTool(tools, "Highlight", FontStyle.Regular, () => pageEditor.SelectedText = $"=={pageEditor.SelectedText}==");
        AddTool(tools, "U", FontStyle.Underline, () => pageEditor.SelectedText = $"__{pageEditor.SelectedText}__");
        AddTool(tools, "Draw", FontStyle.Regular, ShowDrawing, Glyph.Edit);
        AddTool(tools, "Move to trash", FontStyle.Regular, () => { service.MoveToTrash(selectedPage); ShowPage(); }, Glyph.Trash);
        // LOCK: menu button (Set password / Lock now / Remove lock) for this page, at the end of the toolbar.
        tools.Controls.Add(lockUi.CreateMenuButton("Page lock", "this page", selectedPage, RefreshAll));

        // ---- the editor, inside a rounded white card
        var page0 = selectedPage;
        var editor = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            Font = ModernTheme.Ui(12),
            ForeColor = ModernTheme.Ink,
            BackColor = Color.White,
            Dock = DockStyle.Fill
        };
        editor.Text = page0.Content;
        editor.TextChanged += (_, _) => page0.Content = editor.Text;
        pageEditor = editor;
        var editorCard = new RoundedPanel { Fill = Color.White, BorderColor = ModernTheme.Line, Radius = 22, Padding = new Padding(24, 20, 20, 16) };
        editorCard.Controls.Add(editor);

        var tip = new Label { Text = "Tip: select text, then use Highlight or U. Highlighted passages appear in Study List.", ForeColor = ModernTheme.Muted, BackColor = Color.Transparent, Font = ModernTheme.Ui(9), AutoSize = true };
        body.Controls.AddRange([title, tools, editorCard, tip]);

        // ---- saved drawing preview (only when the page has one)
        Label? drawLabel = null;
        RoundedPanel? drawCard = null;
        if (selectedPage.Strokes.Count > 0)
        {
            drawLabel = new Label { Text = "Saved drawing (click to edit)", ForeColor = ModernTheme.Muted, BackColor = Color.Transparent, Font = ModernTheme.Ui(9, FontStyle.Bold), AutoSize = true };
            var preview = new CanvasPanel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(252, 253, 255), Cursor = Cursors.Hand };
            preview.Paint += (_, e) => DrawingRenderer.DrawStrokesFit(e.Graphics, selectedPage.Strokes, preview.ClientSize);
            preview.Click += (_, _) => ShowDrawing();
            drawCard = new RoundedPanel { Fill = Color.White, BorderColor = ModernTheme.Line, Radius = 20, Padding = new Padding(10) };
            drawCard.Controls.Add(preview);
            body.Controls.AddRange([drawLabel, drawCard]);
        }

        layoutBody = () =>
        {
            var w = LayoutTop();
            var h = body.ClientSize.Height;
            title.SetBounds(0, 196, w, 58);
            tools.SetBounds(0, 258, w, 42);
            const int editorTop = 312;

            var tipTop = h - 22;
            tip.Location = new Point(2, tipTop);
            var editorBottom = tipTop - 8;
            if (drawCard is not null && drawLabel is not null)
            {
                var drawBottom = tipTop - 8;
                var drawTop = drawBottom - 120;
                drawCard.SetBounds(0, drawTop, w, 120);
                drawLabel.Location = new Point(2, drawTop - 24);
                editorBottom = drawTop - 30;
            }
            editorCard.SetBounds(0, editorTop, w, Math.Max(120, editorBottom - editorTop));
        };
        layoutBody();
        ScrollCardIntoView(tabs, selectedCard);
    }

    /// <summary>Scrolls the card row so the selected card is visible (after the screen has been laid out).</summary>
    private void ScrollCardIntoView(FlowLayoutPanel tabs, PageCard? card)
    {
        if (card is null || !IsHandleCreated) return;
        BeginInvoke(new Action(() =>
        {
            if (!tabs.IsDisposed && !card.IsDisposed) tabs.ScrollControlIntoView(card);
        }));
    }

    private void ShowDrawing()
    {
        using var dialog = new DrawingDialog(selectedPage.Strokes);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        selectedPage.Strokes = dialog.Strokes;
        ShowPage(); // refresh so the saved drawing shows on the page
    }

    private static void AddTool(Control panel, string text, FontStyle style, Action action, string icon = "")
    {
        var button = new PillButton(text, icon, PillStyle.Soft)
        {
            Font = ModernTheme.Ui(10, style),
            Margin = new Padding(0, 0, 8, 0),
            MinWidth = text.Length == 1 ? 40 : 0
        };
        button.Click += (_, _) => action();
        panel.Controls.Add(button);
    }

    // ---------------------------------------------------------------- study list and trash

    private void ShowStudyList() => SwapBody(BuildStudyScreen);

    private void BuildStudyScreen()
    {
        currentView = ViewKind.Study;
        UpdateNav();
        SetTitle("Study List");
        RefreshSide();
        layoutBody = null;
        body.AutoScroll = true;

        body.Controls.Add(new Label { Text = "Review the important passages from " + selectedNotebook.Name, Font = ModernTheme.Ui(10.5f), ForeColor = ModernTheme.Muted, BackColor = Color.Transparent, AutoSize = true, Location = new Point(2, 6) });

        // LOCK: a locked notebook must not reveal its highlights.
        if (locks.IsLocked(selectedNotebook))
        {
            AddEmptyState("This notebook is locked. Unlock it to see its study list.", 48);
            return;
        }

        var width = Math.Max(240, body.ClientSize.Width - 20);
        var font = ModernTheme.Ui(11);
        var y = 48;
        var count = 0;
        // LOCK: also skip individual locked pages in an unlocked notebook.
        foreach (var page in service.GetHighlightedPages(selectedNotebook).Where(p => !locks.IsLocked(p)))
        {
            var text = page.StudyText ?? "";
            var textHeight = TextRenderer.MeasureText(text, font, new Size(width - 52, int.MaxValue), TextFormatFlags.WordBreak).Height;
            var palette = count % ModernTheme.CardTop.Length;
            var card = new RoundedPanel
            {
                Fill = ModernTheme.CardTop[palette],
                FillEnd = ModernTheme.CardBottom[palette],
                Radius = 20,
                Location = new Point(0, y),
                Size = new Size(width, textHeight + 70),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            card.Controls.Add(new Label { Text = text, Font = font, ForeColor = ModernTheme.Ink, BackColor = Color.Transparent, Location = new Point(26, 18), Size = new Size(width - 52, textHeight + 6), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right });
            card.Controls.Add(new Label { Text = "From: " + page.Title, Font = ModernTheme.Ui(9, FontStyle.Bold), ForeColor = ModernTheme.Muted, BackColor = Color.Transparent, AutoSize = true, Location = new Point(26, textHeight + 38) });
            body.Controls.Add(card);
            y += card.Height + 14;
            count++;
        }
        if (count == 0) AddEmptyState("No highlighted passages yet. Open a page and highlight key text.", 48);
    }

    private void ShowTrash() => SwapBody(BuildTrashScreen);

    private void BuildTrashScreen()
    {
        currentView = ViewKind.Trash;
        UpdateNav();
        SetTitle("Trash");
        RefreshSide();
        layoutBody = null;
        body.AutoScroll = true;

        var width = Math.Max(240, body.ClientSize.Width - 20);
        var y = 6;
        foreach (var page in service.GetTrash())
        {
            // LOCK: find the page's notebook, then show "Locked page" instead of the title if either one is locked.
            var owner = service.Notebooks.First(n => n.Pages.Contains(page));
            var title = locks.IsHidden(owner, page) ? "Locked page" : page.Title;

            var row = new RoundedPanel { Fill = Color.White, BorderColor = ModernTheme.Line, Radius = 18, Location = new Point(0, y), Size = new Size(width, 64), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            row.Controls.Add(new Label { Text = title, Font = ModernTheme.Ui(11, FontStyle.Bold), ForeColor = ModernTheme.Ink, BackColor = Color.Transparent, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Location = new Point(24, 0), Size = new Size(width - 170, 64), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right });
            var restore = new PillButton("Restore", Glyph.Undo, PillStyle.Soft) { Anchor = AnchorStyles.Top | AnchorStyles.Right };
            restore.Location = new Point(width - 20 - restore.Width, 14);
            restore.Click += (_, _) => { service.Restore(page); ShowTrash(); };
            row.Controls.Add(restore);
            body.Controls.Add(row);
            y += 76;
        }
        if (y == 6) AddEmptyState("Your trash is empty.", 6);
    }

    /// <summary>A soft rounded card with a short message, for screens that have nothing to show.</summary>
    private void AddEmptyState(string message, int top)
    {
        var card = new RoundedPanel { Fill = ModernTheme.Lavender, Radius = 20, Location = new Point(0, top), Size = new Size(Math.Min(560, Math.Max(240, body.ClientSize.Width - 20)), 84) };
        card.Controls.Add(new Label { Text = message, Font = ModernTheme.Ui(10.5f), ForeColor = ModernTheme.Muted, BackColor = Color.Transparent, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter });
        body.Controls.Add(card);
    }

    // ---------------------------------------------------------------- actions

    private void Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return;
        // LOCK: locks.IsHidden makes search skip locked pages, so their text can't be found.
        var result = service.FindFirstMatch(query, locks.IsHidden);
        if (result is null) return;
        if (result.Notebook == selectedNotebook && result.Page == selectedPage && currentView == ViewKind.Notes) return;
        selectedNotebook = result.Notebook;
        selectedPage = result.Page;
        RefreshNotebooks(); // keeps the sidebar highlight in sync with the match
        ShowPage();
    }

    private void AddNotebook()
    {
        var name = ModernDialogs.Prompt(this, "New notebook", "Name your subject notebook:", "New Subject", "Create");
        if (string.IsNullOrWhiteSpace(name)) return;
        selectedNotebook = service.AddNotebook(name);
        selectedPage = selectedNotebook.Pages[0];
        RefreshNotebooks();
        ShowPage();
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>
    /// Builds a screen inside a NEW, hidden panel, then shows it in one go and throws the old one away.
    /// The user never sees a half-built screen, so there is nothing to flash or jump.
    /// </summary>
    private void SwapBody(Action build)
    {
        var old = body;
        var fresh = new Panel { BackColor = Color.White, Visible = false, Bounds = old.Bounds };
        fresh.Resize += (_, _) => layoutBody?.Invoke();
        body = fresh;
        layoutBody = null;
        workspace.Controls.Add(fresh);

        build(); // fills "fresh" while it is still invisible

        fresh.BringToFront();
        fresh.Visible = true;
        if (toast.Visible) toast.BringToFront();
        workspace.Controls.Remove(old);
        if (IsHandleCreated) BeginInvoke(new Action(old.Dispose));
        else old.Dispose();
    }

    /// <summary>
    /// Removes every child control, then disposes them AFTER the current event finishes.
    /// (Many screens are rebuilt from inside a click handler of a control that is about to disappear,
    /// and disposing a control while its own event is still running can throw.)
    /// </summary>
    private void ClearControls(Control host)
    {
        var old = host.Controls.Cast<Control>().ToList();
        host.Controls.Clear();
        if (old.Count == 0) return;
        if (IsHandleCreated) BeginInvoke(new Action(() => old.ForEach(c => c.Dispose())));
        else old.ForEach(c => c.Dispose());
    }
}
