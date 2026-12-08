using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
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
    private enum TrashKind { Pages, Notebooks }

    private const int SidebarWidth = 236;
    private const int SidePanelWidth = 304;
    private const int ShellInset = 24;
    private const int BodyPad = 32;     // space between the workspace edge and the page contents
    private const int HighlightTop = 506;

    private readonly NotebookService service = new();
    private readonly LockService locks = new();
    private readonly ModernLockUi lockUi;

    // AUTO-SAVE: after a change we wait 1.5 seconds, then save once.
    // If the user keeps typing, the wait restarts, so we save once after they pause
    // instead of on every key press.
    private readonly System.Windows.Forms.Timer saveTimer = new() { Interval = 1500 };
    private bool hasUnsavedChanges;

    private Notebook selectedNotebook;
    private PageNote selectedPage;
    private ViewKind currentView = ViewKind.Notes;
    private TrashKind currentTrashKind = TrashKind.Pages;
    private int sidebarShown = SidebarWidth;   // how much of the sidebar is visible right now (0 .. SidebarWidth)
    private bool sideShown = true;              // is the right panel visible (it hides itself on narrow windows)?
    // SIDEBAR SLIDE: while sliding, the real controls are hidden and we animate PICTURES of them instead (see ToggleSidebar).
    private SlideOverlay? slideOverlay;         // one control that paints every frame of the slide
    private Bitmap? slideBase;                  // the window background + purple shell (never moves)
    private Bitmap? slideSidebar;               // picture of the sidebar
    private Bitmap? slideWorkspace;             // picture of the white workspace, already laid out at its final width
    private Bitmap? slideSide;                  // picture of the right panel (null when it is hidden)
    private Rectangle slideSideBounds;          // where the right panel sits
    private Control? focusBeforeSlide;          // e.g. the note editor, so typing focus comes back after the slide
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
    private Label toastUndo = null!;   // the "Undo" link on the toast (only shown after moving something to Trash)
    private Action? pendingUndo;       // what clicking "Undo" (or Ctrl+Z) does; null when there is nothing to undo
    private const int UndoSeconds = 8; // how long Undo stays available after moving something to Trash
    private RoundedInput search = null!;
    private MiniCalendar calendar = null!;
    private RoundedPanel reminderHost = null!;
    private Label reminderDateLabel = null!;
    private PillButton addReminderButton = null!;
    private readonly ToolTip trashToolTip = new();
    // The page editor that is on screen right now, and the page it shows (both null on other screens).
    private RichTextBox? pageEditor;
    private PageNote? editorPage;
    private System.Windows.Forms.Timer sidebarTimer = null!;
    private System.Windows.Forms.Timer toastTimer = null!;
    private System.Windows.Forms.Timer searchTimer = null!;

    public ModernStudyNestForm()
    {
        // Open the first notebook that isn't in Trash (fall back to any notebook if all are trashed).
        selectedNotebook = service.GetActiveNotebooks().FirstOrDefault() ?? service.Notebooks[0];
        selectedPage = service.GetFirstActivePage(selectedNotebook); // skip pages that are in Trash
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
        service.Changed += MarkChanged; // new page, trash, restore, new notebook
        locks.Changed += MarkChanged;   // password set or removed
        saveTimer.Tick += (_, _) => SaveNow();
        BuildShell();
        RefreshNotebooks();
        ShowPage();
    }

    // ---------------------------------------------------------------- anti-flicker

    /// <summary>
    /// FLICKER FIX. Normally Windows paints the window one control at a time: first the purple shell,
    /// then the white workspace, then every card, button and text box on top. For a split second you
    /// can see the half-painted steps, which looks like the whole window flickering.
    /// WS_EX_COMPOSITED tells Windows to paint EVERYTHING into a hidden image first and then show the
    /// finished image in one go (double-buffering for the whole window, not just one control).
    /// </summary>
    protected override CreateParams CreateParams
    {
        get
        {
            const int WS_EX_COMPOSITED = 0x02000000;
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_COMPOSITED;
            return cp;
        }
    }

    // ---------------------------------------------------------------- window background

    /// <summary>Paints the soft lavender-to-pink gradient behind the purple shell.</summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // During the sidebar slide the overlay covers the whole window, so painting this
        // gradient underneath it on every frame would only waste time.
        if (slideOverlay is { Visible: true }) return;
        PaintWindowBackground(e.Graphics, ClientRectangle);
    }

    /// <summary>Draws the gradient and the two little rings. Also used to make the slide's background picture.</summary>
    private static void PaintWindowBackground(Graphics g, Rectangle rect)
    {
        if (rect.Width < 2 || rect.Height < 2) return;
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

    /// <summary>Saves any last changes before the window closes, so nothing is lost.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (hasUnsavedChanges) SaveNow();
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        saveTimer.Dispose();
        sidebarTimer.Dispose();
        toastTimer.Dispose();
        searchTimer.Dispose();
        trashToolTip.Dispose();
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

        // Ctrl+Z right after "Move to Trash" brings the page/notebook back (same as clicking Undo on the toast).
        // Only while the toast is showing; after that, Ctrl+Z goes back to undoing typing in the editor.
        // KeyPreview = true, so the form sees this key BEFORE the editor does.
        if (e.Control && !e.Shift && e.KeyCode == Keys.Z && pendingUndo is not null)
        {
            var undo = pendingUndo;
            HideToast(); // clears pendingUndo, so it can't run twice
            undo();
            e.Handled = e.SuppressKeyPress = true; // don't let the editor ALSO undo typing
        }
    }

    /// <summary>Ctrl+S: save right away instead of waiting for auto-save.</summary>
    private void SaveCurrentPage()
    {
        SaveNow();
        ShowToast("Saved");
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
            SyncEditorMarks(); // copy the editor's bold/highlight/... into the page before saving
            service.Save();
            hasUnsavedChanges = false;
        }
        catch (Exception ex)
        {
            // Never crash because of a save problem. Keep the changes in memory and tell the user.
            // hasUnsavedChanges stays true, so the next change or closing the window tries again.
            ShowToast("Couldn't save: " + ex.Message);
        }
    }

    /// <summary>
    /// Copies the formatting shown in the editor into editorPage.Marks.
    /// (The text is copied on every key press by TextChanged; formatting is read here, just before
    /// saving or leaving the page, because reading it takes a little more work.)
    /// </summary>
    private void SyncEditorMarks()
    {
        if (pageEditor is null || pageEditor.IsDisposed || editorPage is null) return;
        var marks = RichTextFormatting.ReadMarks(pageEditor);
        editorPage.Marks.Clear();
        editorPage.Marks.AddRange(marks);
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

        // Windows timers can't tick faster than about every 15 ms, so asking for 8 ms only made frames uneven.
        sidebarTimer = new System.Windows.Forms.Timer { Interval = 15 };
        sidebarTimer.Tick += (_, _) => AnimateSidebar();
        toastTimer = new System.Windows.Forms.Timer { Interval = 1800 };
        toastTimer.Tick += (_, _) => HideToast();

        BuildSidebar();
        BuildWorkspace();
        shell.Controls.Add(side); // the right panel lives on the shell, NOT inside the workspace, so it never moves or reflows when the sidebar slides
        side.BringToFront();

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
        PlaceSide(inner);      // before the workspace: the workspace needs to know whether the right panel is shown
        PlaceWorkspace(inner);
    }

    /// <summary>The workspace's left edge follows the sidebar's right edge, so it is pushed along while the sidebar slides.</summary>
    private void PlaceWorkspace(Rectangle inner)
    {
        var left = inner.X + Math.Max(12, sidebarShown);
        workspace.SetBounds(left, inner.Y + 12, Math.Max(0, inner.Right - 12 - left), Math.Max(0, inner.Height - 24));
    }

    /// <summary>The right panel always sits against the right edge, whatever the sidebar is doing.</summary>
    private void PlaceSide(Rectangle inner)
    {
        sideShown = FinalWorkspaceWidth() >= 980; // on a narrow window the right panel hides itself
        side.Visible = sideShown;
        if (sideShown)
            side.SetBounds(inner.Right - 24 - SidePanelWidth, inner.Y + 24, SidePanelWidth, Math.Max(0, inner.Height - 48));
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

    /// <summary>
    /// SMOOTH SLIDE. Moving and re-drawing ~100 real controls (cards, editor, buttons) on every frame is
    /// too slow for Windows Forms, which is why the slide looked like a 12 fps cartoon.
    /// So instead:
    ///   1. put the real controls straight into their FINAL position (the user can't see this happen),
    ///   2. take a picture (bitmap) of the sidebar, the workspace and the right panel,
    ///   3. hide the real controls and slide the pictures, which is just a few fast image copies per frame,
    ///   4. at the end, show the real controls again. They are already in the right place.
    /// </summary>
    private void ToggleSidebar()
    {
        if (sidebarTimer.Enabled) return; // a slide is already running (it only lasts AnimMs), ignore extra clicks

        var openedBefore = sidebarShown > 0;
        sidebarOpen = !sidebarOpen;
        animFrom = sidebarShown;
        animTo = sidebarOpen ? SidebarWidth : 0;

        // Picture of the sidebar while it is on screen. When CLOSING that is now (before it gets hidden);
        // when OPENING it is after the layout below (once it has been made visible).
        if (openedBefore) slideSidebar = Snapshot(sidebar, ModernTheme.ShellPurple);

        // 1. Real controls jump to the end position. This also lays the page out once, at its final width.
        sidebarShown = animTo;
        LayoutShell();

        // 2. Pictures. A solid purple background is used for the snapshot so the rounded corners
        //    (normally transparent) come out the right color.
        if (!openedBefore) slideSidebar = Snapshot(sidebar, ModernTheme.ShellPurple);
        slideWorkspace = Snapshot(workspace, ModernTheme.ShellPurple);
        slideSide = side.Visible ? Snapshot(side, null) : null;
        slideSideBounds = side.Bounds;
        slideBase = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(slideBase))
        {
            PaintWindowBackground(g, ClientRectangle);
            shell.PaintSurface(g); // the purple rounded shell with its shadow (shell sits at 0,0, so no offset needed)
        }

        // 3. Swap the real controls for the overlay.
        if (slideOverlay is null)
        {
            slideOverlay = new SlideOverlay { Visible = false };
            slideOverlay.PaintFrame = PaintSlideFrame;
            Controls.Add(slideOverlay);
        }
        focusBeforeSlide = ActiveControl;
        slideOverlay.Bounds = ClientRectangle;
        slideOverlay.Visible = true;
        slideOverlay.BringToFront();
        shell.Visible = false;

        // Start at the OLD position, so the first frame looks exactly like the screen did a moment ago.
        sidebarShown = animFrom;
        animStart = Environment.TickCount64;
        sidebarTimer.Start();
    }

    /// <summary>One timer tick: move the sidebar a bit further (ease-out curve) and redraw the overlay.</summary>
    private void AnimateSidebar()
    {
        var t = Math.Min(1.0, (Environment.TickCount64 - animStart) / (double)AnimMs);
        var eased = 1 - Math.Pow(1 - t, 3); // fast at first, gently slowing down at the end
        sidebarShown = (int)Math.Round(animFrom + (animTo - animFrom) * eased);
        slideOverlay?.Invalidate();
        if (t >= 1) EndSlide();
    }

    /// <summary>Shows the real controls again and frees the pictures.</summary>
    private void EndSlide()
    {
        sidebarTimer.Stop();
        sidebarShown = animTo;
        LayoutShell(); // in case the window was resized during the slide
        shell.Visible = true;
        if (slideOverlay is not null) slideOverlay.Visible = false;
        if (focusBeforeSlide is { IsDisposed: false, CanFocus: true }) focusBeforeSlide.Focus();
        focusBeforeSlide = null;

        slideBase?.Dispose(); slideBase = null;
        slideSidebar?.Dispose(); slideSidebar = null;
        slideWorkspace?.Dispose(); slideWorkspace = null;
        slideSide?.Dispose(); slideSide = null;
    }

    /// <summary>Draws one frame of the slide using the pictures. Same positions as PlaceSidebar/PlaceWorkspace.</summary>
    private void PaintSlideFrame(Graphics g)
    {
        if (slideBase is null) return;
        g.DrawImageUnscaled(slideBase, 0, 0); // background + shell
        var inner = InnerBounds();

                // Sidebar: slides in from the left edge, cut off at the edge (like sidebarHost does for the real one).
        if (sidebarShown > 0 && slideSidebar is not null)
        {
            // The sidebar picture is a plain rectangle with a solid purple background, but the shell
            // behind it has rounded corners. Clip to the shell's rounded shape so the picture's square
            // corners don't cover them. This is the same shape RoundedPanel.PaintSurface draws for the shell.
            using var shellShape = ModernTheme.RoundedRect(
                new RectangleF(inner.X, inner.Y, inner.Width - 1, inner.Height - 1), shell.Radius);
            var saved = g.Save();
            g.SetClip(shellShape);
            g.IntersectClip(new Rectangle(inner.X, inner.Y, sidebarShown, inner.Height)); // and the sliding edge
            g.DrawImageUnscaled(slideSidebar, inner.X + sidebarShown - SidebarWidth, inner.Y);
            g.Restore(saved);
        }
        // Workspace: a white rounded card whose left edge follows the sidebar.
        if (slideWorkspace is not null)
        {
            var left = inner.X + Math.Max(12, sidebarShown);
            var card = new Rectangle(left, inner.Y + 12, Math.Max(0, inner.Right - 12 - left), Math.Max(0, inner.Height - 24));
            if (card.Width > 2 && card.Height > 2)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = ModernTheme.RoundedRect(new RectangleF(card.X, card.Y, card.Width - 1, card.Height - 1), workspace.Radius);
                using (var white = new SolidBrush(Color.White)) g.FillPath(white, path);

                // Copy the picture, leaving out its right-hand rounded corners: the card's own white
                // rounded right edge (drawn above) is used instead, so the corners always sit at the card's edge.
                const int cornerSpace = 32;
                var copyWidth = Math.Max(0, Math.Min(slideWorkspace.Width, card.Width) - cornerSpace);
                var saved = g.Save();
                g.SetClip(path);
                g.DrawImage(slideWorkspace, new Rectangle(card.X, card.Y, copyWidth, slideWorkspace.Height),
                    new Rectangle(0, 0, copyWidth, slideWorkspace.Height), GraphicsUnit.Pixel);
                g.Restore(saved);
            }
        }

        // Right panel: never moves, drawn on top.
        if (slideSide is not null) g.DrawImageUnscaled(slideSide, slideSideBounds.Location);
    }

    /// <summary>
    /// Takes a picture of a control and everything inside it.
    /// solidBack temporarily replaces a transparent background, so the picture has no see-through corners.
    /// </summary>
    private static Bitmap Snapshot(Control control, Color? solidBack)
    {
        var oldBack = control.BackColor;
        if (solidBack is { } back) control.BackColor = back;
        var bitmap = new Bitmap(Math.Max(1, control.Width), Math.Max(1, control.Height), PixelFormat.Format32bppPArgb);
        control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        if (solidBack is not null) control.BackColor = oldBack;
        return bitmap;
    }

    /// <summary>The control that shows the slide. It paints itself in one go (no children), which is what makes it fast.</summary>
    private sealed class SlideOverlay : Control
    {
        public SlideOverlay()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
            SetStyle(ControlStyles.Selectable, false);
        }

               // Hidden: tells the Visual Studio designer not to try saving this property (it holds code, not a setting).
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Action<Graphics>? PaintFrame { get; set; }

        protected override void OnPaint(PaintEventArgs e) => PaintFrame?.Invoke(e.Graphics);
    }

    /// <summary>The workspace width at rest (used to decide whether the right panel fits).</summary>
    private int FinalWorkspaceWidth() =>
        Math.Max(0, ClientSize.Width - ShellInset * 2 - 12 - (sidebarOpen ? SidebarWidth : 12));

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
        var books = service.GetActiveNotebooks().ToList();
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
        foreach (var notebook in books)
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

        toastLabel = new Label { TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.White, BackColor = Color.Transparent, Font = ModernTheme.Ui(10, FontStyle.Bold) };
        // UNDO: a clickable word on the toast. Undo is friendlier than an "Are you sure?" box:
        // the user isn't interrupted, and a mistake can still be fixed (HCI: user control and freedom).
        toastUndo = new Label
        {
            Text = "Undo (Ctrl+Z)", // shows the shortcut, so users learn it exists
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.FromArgb(196, 181, 253), // light lavender, so it reads as a link on the dark toast
            BackColor = Color.Transparent,
            Font = ModernTheme.Ui(10, FontStyle.Bold | FontStyle.Underline),
            Cursor = Cursors.Hand,
            Visible = false
        };
        toastUndo.Click += (_, _) =>
        {
            var undo = pendingUndo;
            HideToast();      // also clears pendingUndo, so Undo can't run twice
            undo?.Invoke();
        };
        toast = new RoundedPanel { Fill = ModernTheme.Ink, Radius = 20, Visible = false, Size = new Size(160, 40) };
        toast.Controls.Add(toastLabel);
        toast.Controls.Add(toastUndo);

        BuildSide();
        workspace.Controls.AddRange([toggle, titleLabel, search, body, toast]);
    }

    private void LayoutWorkspace()
    {
        var w = workspace.Width;
        var h = workspace.Height;
        var mainWidth = sideShown ? w - SidePanelWidth - 12 : w;

        const int pad = BodyPad;
        toggle.Location = new Point(pad - 8, 22);
        var searchWidth = Math.Min(290, Math.Max(160, mainWidth / 3));
        search.SetBounds(mainWidth - pad - searchWidth, 22, searchWidth, 42);
        var titleLeft = toggle.Right + 14;
        titleLabel.SetBounds(titleLeft, 22, Math.Max(0, search.Left - 14 - titleLeft), 42);
        body.SetBounds(pad, 86, Math.Max(0, mainWidth - pad * 2), Math.Max(0, h - 86 - 18));
        toast.Location = new Point((w - toast.Width) / 2, Math.Max(0, h - 76));
    }

    private void SetTitle(string text) => titleLabel.Text = text;

    /// <summary>
    /// Shows a short message at the bottom of the workspace.
    /// With an undo action it also shows an "Undo" link and stays longer (UndoSeconds) so there is time to click it or press Ctrl+Z.
    /// </summary>
    private void ShowToast(string text, Action? undo = null)
    {
        pendingUndo = undo;
        toastLabel.Text = text;
        var textWidth = TextRenderer.MeasureText(text, toastLabel.Font).Width;
        if (undo is null)
        {
            toastUndo.Visible = false;
            toast.Width = textWidth + 56;
            toastLabel.SetBounds(0, 0, toast.Width, toast.Height);
        }
        else
        {
            var undoWidth = TextRenderer.MeasureText(toastUndo.Text, toastUndo.Font).Width + 8;
            toast.Width = 28 + textWidth + 16 + undoWidth + 24;
            toastLabel.SetBounds(28, 0, textWidth, toast.Height);
            toastUndo.SetBounds(toastLabel.Right + 16, 0, undoWidth, toast.Height);
            toastUndo.Visible = true;
        }
        toast.Location = new Point((workspace.Width - toast.Width) / 2, Math.Max(0, workspace.Height - 76));
        toast.Visible = true;
        toast.BringToFront();
        toastTimer.Stop();
        toastTimer.Interval = undo is null ? 1800 : UndoSeconds * 1000;
        toastTimer.Start();
    }

    private void HideToast()
    {
        toastTimer.Stop();
        toast.Visible = false;
        pendingUndo = null; // after the toast is gone, there is nothing left to undo
    }

    // ---------------------------------------------------------------- right panel (calendar, reminders, highlights)

    private void BuildSide()
    {
        // BackColor White: the corners behind the rounded lavender card must show the white workspace, not the purple shell.
        side = new RoundedPanel { Fill = ModernTheme.Lavender, Radius = 24, BackColor = Color.White };

        calendar = new MiniCalendar { Location = new Point(18, 16), HasReminder = ReminderStore.Has };
        calendar.SelectedDateChanged += (_, _) => RefreshReminders();

        var remindersHeading = new Label { Text = "Reminders", Font = ModernTheme.Ui(12, FontStyle.Bold), ForeColor = ModernTheme.Primary, BackColor = Color.Transparent, AutoSize = true, Location = new Point(24, 294) };
        addReminderButton = new PillButton("Add", Glyph.Add, PillStyle.Filled) { Height = 32, AccessibleName = "Add reminder" };
        addReminderButton.Location = new Point(SidePanelWidth - 24 - addReminderButton.Width, 288);
        addReminderButton.Click += (_, _) => AddReminder();
        reminderDateLabel = new Label { Font = ModernTheme.Ui(9), ForeColor = ModernTheme.Muted, BackColor = Color.Transparent, AutoSize = true, Location = new Point(24, 322) };
        reminderHost = new RoundedPanel { Fill = Color.Transparent, Location = new Point(12, 344), Size = new Size(SidePanelWidth - 24, 124) };

        var heading = new Label { Text = "Study highlights", Font = ModernTheme.Ui(12, FontStyle.Bold), ForeColor = ModernTheme.Primary, BackColor = Color.Transparent, AutoSize = true, Location = new Point(24, 478) };
        var seeAll = new Label { Text = "See all", Font = ModernTheme.Ui(9.5f, FontStyle.Bold), ForeColor = ModernTheme.Primary, BackColor = Color.Transparent, AutoSize = true, Cursor = Cursors.Hand };
        seeAll.Location = new Point(SidePanelWidth - 24 - seeAll.PreferredWidth, 482);
        seeAll.Click += (_, _) => ShowStudyList();
        highlightHost = new RoundedPanel { Fill = Color.Transparent, Location = new Point(12, HighlightTop), Size = new Size(SidePanelWidth - 24, 140) };

        side.Controls.AddRange([calendar, remindersHeading, addReminderButton, reminderDateLabel, reminderHost, heading, seeAll, highlightHost]);
        RefreshReminders();
    }

    private void LayoutSide()
    {
        highlightHost.SetBounds(12, HighlightTop, SidePanelWidth - 24, Math.Max(0, side.Height - HighlightTop - 14));
        RefreshSide(); // how many highlight rows fit may have changed (it skips the rebuild if not)
    }

    /// <summary>Asks for the text and saves a reminder on the date picked in the calendar.</summary>
    private void AddReminder()
    {
        var date = calendar.SelectedDate;
        var text = ModernDialogs.Prompt(this, "New reminder", $"Reminder for {date.ToString("dddd, MMM d", CultureInfo.CurrentCulture)}:", "", "Add");
        if (string.IsNullOrWhiteSpace(text)) return;
        ReminderStore.Add(date, text.Trim());
        RefreshReminders();
    }

    /// <summary>Shows the reminders of the picked date under the calendar (and refreshes the dots on the calendar).</summary>
    private void RefreshReminders()
    {
        var date = calendar.SelectedDate;
        var items = ReminderStore.Get(date);
        reminderDateLabel.Text = date == DateTime.Today ? "Today" : date.ToString("dddd, MMM d", CultureInfo.CurrentCulture);

        NativeUi.Freeze(reminderHost);
        ClearControls(reminderHost);
        if (items.Count == 0)
        {
            reminderHost.Controls.Add(new Label
            {
                Text = "Nothing planned. Pick a date, then press Add.",
                Font = ModernTheme.Ui(9.5f),
                ForeColor = ModernTheme.Muted,
                BackColor = Color.Transparent,
                Location = new Point(12, 4),
                // Wrap at this width and grow as tall as needed. The old fixed 40 px height hid the
                // second line ("press Add.") when Windows display scaling makes the text bigger.
                AutoSize = true,
                MaximumSize = new Size(SidePanelWidth - 48, 0)
            });
        }
        else
        {
            var rows = items.Count > 3 ? 2 : items.Count; // with more than 3, show 2 and a "+N more" line
            for (var i = 0; i < rows; i++)
            {
                var index = i;
                var row = new ReminderRow(items[i]) { Location = new Point(4, i * 40), Size = new Size(SidePanelWidth - 32, 36) };
                row.DeleteClicked += (_, _) => { ReminderStore.Remove(date, index); RefreshReminders(); };
                reminderHost.Controls.Add(row);
            }
            if (items.Count > rows)
                reminderHost.Controls.Add(new Label
                {
                    Text = $"+{items.Count - rows} more on this day",
                    Font = ModernTheme.Ui(9, FontStyle.Bold),
                    ForeColor = ModernTheme.Muted,
                    BackColor = Color.Transparent,
                    AutoSize = true,
                    Location = new Point(14, rows * 40 + 6)
                });
        }
        NativeUi.Thaw(reminderHost);
        calendar.Invalidate(); // refresh the reminder dots
    }

    /// <summary>Refreshes the highlight list in the right panel.</summary>
    private void RefreshSide()
    {
        var locked = selectedNotebook.Deleted || locks.IsLocked(selectedNotebook); // Never show highlights from a trashed or locked notebook.
        var capacity = Math.Max(1, highlightHost.Height / 56); // how many 56px rows fit
        var pages = new List<PageNote>();
        if (!locked)
            pages = service.GetHighlightedPages(selectedNotebook).Where(p => !locks.IsLocked(p)).Take(capacity).ToList();

        // Nothing changed since last time? Leave the list alone (no rebuild, so no flicker).
        var signature = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(selectedNotebook) + "|" + locked + "|" + capacity + "|" +
                        string.Join("|", pages.Select(p => p.Title + "\u0001" + p.HighlightedText));
        if (signature == lastSideSignature) return;
        lastSideSignature = signature;

        NativeUi.Freeze(highlightHost);
        ClearControls(highlightHost);

        if (pages.Count == 0)
        {
            highlightHost.Controls.Add(new Label
            {
                Text = selectedNotebook.Deleted ? "This notebook is in Trash." : locked ? "This notebook is locked." : "Highlight key text on a page and it will show up here.",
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
                Subtitle = Snippet(page.HighlightedText), // the highlighted words, not the whole page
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
        SetTitle(selectedNotebook.Deleted ? "All notes" : selectedNotebook.Name);
        RefreshSide();
        body.AutoScroll = false;
        layoutBody = null;

        if (selectedNotebook.Deleted)
        {
            AddEmptyState("All notebooks are in Trash. Restore a notebook or create a new one.", 18);
            return;
        }

        var moveNotebook = new PillButton("Move notebook to Trash", Glyph.Trash, PillStyle.Outline);
        moveNotebook.Click += (_, _) =>
        {
            // No "Are you sure?" box: moving to Trash is safe now (it can be undone or restored), so we offer Undo instead.
            var trashed = selectedNotebook;
            service.MoveToTrash(trashed);
            var nextNotebook = service.GetActiveNotebooks().FirstOrDefault();
            if (nextNotebook is not null)
            {
                selectedNotebook = nextNotebook;
                selectedPage = service.GetFirstActivePage(nextNotebook);
            }
            RefreshNotebooks();
            ShowPage();
            ShowToast("Notebook moved to Trash", () =>
            {
                service.Restore(trashed);
                selectedNotebook = trashed;
                selectedPage = service.GetFirstActivePage(trashed);
                RefreshNotebooks();
                ShowPage();
            });
        };

        // LOCK: locked notebook -> show only the unlock card and stop. No page info is drawn, so nothing leaks.
        if (locks.IsLocked(selectedNotebook))
        {
            var notebookCard = lockUi.CreateLockedCard("notebook", selectedNotebook.Name, selectedNotebook, RefreshAll);
            moveNotebook.Location = new Point(Math.Max(2, body.ClientSize.Width - moveNotebook.Width - 2), 18);
            notebookCard.Location = new Point(2, 70);
            body.Controls.AddRange([moveNotebook, notebookCard]);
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
        body.Controls.AddRange([heading, addPage, notebookLock, moveNotebook, tabs]);

        int LayoutTop()
        {
            var w = body.ClientSize.Width;
            heading.Location = new Point(2, 8);
            addPage.Location = new Point(w - addPage.Width, 0);
            notebookLock.Location = new Point(addPage.Left - 10 - notebookLock.Width, 0);
            moveNotebook.Location = new Point(notebookLock.Left - 10 - moveNotebook.Width, 0);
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
        // FORMATTING: each button switches its style on/off for the selected text (real formatting, no symbols).
        var formatButtons = new Dictionary<MarkType, PillButton>
        {
            [MarkType.Bold] = AddTool(tools, "B", FontStyle.Bold, () => ApplyFormat(MarkType.Bold)),
            [MarkType.Italic] = AddTool(tools, "I", FontStyle.Italic, () => ApplyFormat(MarkType.Italic)),
            [MarkType.Highlight] = AddTool(tools, "Highlight", FontStyle.Regular, () => ApplyFormat(MarkType.Highlight)),
            [MarkType.Underline] = AddTool(tools, "U", FontStyle.Underline, () => ApplyFormat(MarkType.Underline)),
        };
        trashToolTip.SetToolTip(formatButtons[MarkType.Bold], "Bold (Ctrl+B)");
        trashToolTip.SetToolTip(formatButtons[MarkType.Italic], "Italic (Ctrl+I)");
        trashToolTip.SetToolTip(formatButtons[MarkType.Highlight], "Highlight (Ctrl+H)");
        trashToolTip.SetToolTip(formatButtons[MarkType.Underline], "Underline (Ctrl+U)");
        AddTool(tools, "Draw", FontStyle.Regular, AddDrawing, Glyph.Edit);
        AddTool(tools, "Move to trash", FontStyle.Regular, () =>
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
                if (owner.Deleted) { ShowToast("Page restored (its notebook is in Trash)"); return; }
                selectedNotebook = owner;
                selectedPage = trashedPage;
                RefreshNotebooks();
                ShowPage();
            });
        }, Glyph.Trash);
        // LOCK: menu button (Set password / Lock now / Remove lock) for this page, at the end of the toolbar.
        tools.Controls.Add(lockUi.CreateMenuButton("Page lock", "this page", selectedPage, RefreshAll));

        // ---- the editor, inside a rounded white card
        var page0 = selectedPage;
        // A RichTextBox (not a TextBox) can show bold, italic, underline and highlight colors.
        var editor = new RichTextBox
        {
            ScrollBars = RichTextBoxScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            Font = ModernTheme.Ui(12),
            ForeColor = ModernTheme.Ink,
            BackColor = Color.White,
            DetectUrls = false, // don't turn web addresses into blue links
            Dock = DockStyle.Fill
        };
        editor.Text = page0.Content;
        RichTextFormatting.ApplyMarks(editor, page0.Marks); // show the saved formatting
        editor.ClearUndo(); // otherwise Ctrl+Z right after opening the page would "undo" the saved formatting
        editor.TextChanged += (_, _) =>
        {
            page0.Content = editor.Text;
            page0.UpdatedAt = DateTime.Now;
            MarkChanged();
        };
        // Light up B / I / U / Highlight when the text under the cursor has that style
        // (HCI: "visibility of system status", the user can see what is applied).
        editor.SelectionChanged += (_, _) =>
        {
            if (RichTextFormatting.IsReading) return; // ReadMarks is just scanning, not the user
            foreach (var (type, button) in formatButtons)
                button.Style = RichTextFormatting.IsOn(editor, type) ? PillStyle.Filled : PillStyle.Soft;
        };
        editor.KeyDown += EditorKeyDown;
        pageEditor = editor;
        editorPage = page0;
        var editorCard = new RoundedPanel { Fill = Color.White, BorderColor = ModernTheme.Line, Radius = 22, Padding = new Padding(24, 20, 20, 16) };
        editorCard.Controls.Add(editor);

        var tip = new Label { Text = "Tip: select text, then press B, I, U or Highlight (Ctrl+B / I / U / H). Highlights appear in the Study List. Press Draw to sketch.", ForeColor = ModernTheme.Muted, BackColor = Color.Transparent, Font = ModernTheme.Ui(9), AutoSize = true };
        body.Controls.AddRange([title, tools, editorCard, tip]);

        // ---- saved drawings: small previews below the notepad. Click one to edit it.
        var blocks = selectedPage.Drawings;
        Label? drawLabel = null;
        var previews = new List<RoundedPanel>();
        if (blocks.Count > 0)
        {
            drawLabel = new Label { Text = $"Saved drawings ({blocks.Count}/{PageNote.MaxDrawings})  \u00B7  click one to edit", ForeColor = ModernTheme.Muted, BackColor = Color.Transparent, Font = ModernTheme.Ui(9, FontStyle.Bold), AutoSize = true };
            body.Controls.Add(drawLabel);
            foreach (var block in blocks)
            {
                var captured = block;
                var surface = new CanvasPanel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(252, 253, 255), Cursor = Cursors.Hand };
                surface.Paint += (_, e) => DrawingRenderer.DrawStrokesFit(e.Graphics, captured.Strokes, surface.ClientSize);
                surface.Click += (_, _) => EditDrawing(captured);
                var card = new RoundedPanel { Fill = Color.White, BorderColor = ModernTheme.Line, Radius = 20, Padding = new Padding(10) };
                card.Controls.Add(surface);
                previews.Add(card);
                body.Controls.Add(card);
            }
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
            if (drawLabel is not null)
            {
                // Always 3 equal slots, filled from the left, so the previews keep the same size as you add more.
                const int previewHeight = 120;
                const int gap = 12;
                var previewWidth = (w - gap * (PageNote.MaxDrawings - 1)) / PageNote.MaxDrawings;
                var previewTop = tipTop - 8 - previewHeight;
                for (var i = 0; i < previews.Count; i++)
                    previews[i].SetBounds(i * (previewWidth + gap), previewTop, previewWidth, previewHeight);
                drawLabel.Location = new Point(2, previewTop - 24);
                editorBottom = previewTop - 30;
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
    /// Save puts it below the notepad. Saving an empty drawing removes it.
    /// </summary>
    private void EditDrawing(DrawingBlock? block)
    {
        var blocks = selectedPage.Drawings;
        using var dialog = new DrawingDialog(block?.Strokes ?? new List<List<Point>>());
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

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
        ShowPage(); // rebuild so the previews below the notepad are up to date
    }

    private static PillButton AddTool(Control panel, string text, FontStyle style, Action action, string icon = "")
    {
        var button = new PillButton(text, icon, PillStyle.Soft)
        {
            Font = ModernTheme.Ui(10, style),
            Margin = new Padding(0, 0, 8, 0),
            MinWidth = text.Length == 1 ? 40 : 0
        };
        button.Click += (_, _) => action();
        panel.Controls.Add(button);
        return button; // returned so the formatting buttons can light up (see BuildPageScreen)
    }

    /// <summary>B / I / U / Highlight (button or shortcut): switch the style for the selected text.</summary>
    private void ApplyFormat(MarkType type)
    {
        if (pageEditor is null || pageEditor.IsDisposed || editorPage is null) return;
        RichTextFormatting.Toggle(pageEditor, type);
        pageEditor.Focus(); // clicking the button took the focus away; give it back so typing continues
        editorPage.UpdatedAt = DateTime.Now;
        SyncEditorMarks();
        MarkChanged();      // formatting doesn't fire TextChanged, so ask for a save ourselves
        if (type == MarkType.Highlight) RefreshSide(); // the "Study highlights" panel shows highlights right away
    }

    /// <summary>Keyboard shortcuts inside the page editor.</summary>
    private void EditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not RichTextBox editor) return;

        // Ctrl+B / I / U / H = formatting, like in Word and Google Docs.
        MarkType? format = (e.Control, e.Shift, e.KeyCode) switch
        {
            (true, false, Keys.B) => MarkType.Bold,
            (true, false, Keys.I) => MarkType.Italic,
            (true, false, Keys.U) => MarkType.Underline,
            (true, false, Keys.H) => MarkType.Highlight,
            _ => null
        };
        if (format is { } type)
        {
            ApplyFormat(type);
            e.Handled = e.SuppressKeyPress = true; // stop Windows' own meaning (Ctrl+I would type a Tab)
            return;
        }

        // Paste as PLAIN text. Text copied from a website or Word brings its own fonts, sizes and colors,
        // which would look messy and can't be saved as Marks anyway.
        if ((e.Control && e.KeyCode == Keys.V) || (e.Shift && e.KeyCode == Keys.Insert))
        {
            if (Clipboard.ContainsText()) editor.SelectedText = Clipboard.GetText();
            e.Handled = e.SuppressKeyPress = true;
            return;
        }

        // The RichTextBox has hidden shortcuts for alignment (Ctrl+L/E/R/J), line spacing (Ctrl+1/2/5)
        // and font size (Ctrl+Shift+< / >). StudyNest can't save those, so switch them off
        // instead of letting a page look different after it is reopened.
        if (e.Control && e.KeyCode is Keys.L or Keys.E or Keys.R or Keys.J or Keys.D1 or Keys.D2 or Keys.D5
                or Keys.Oemcomma or Keys.OemPeriod)
            e.Handled = e.SuppressKeyPress = true;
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
            // One card per highlighted passage, so the Study List shows only the important parts, not whole pages.
            foreach (var text in page.GetHighlightedPassages())
            {
                var textHeight = TextRenderer.MeasureText(text, font, new Size(width - 52, int.MaxValue), TextFormatFlags.WordBreak).Height;
                var palette = count % ModernTheme.CardTop.Length;
                var card = new RoundedPanel
                {
                    Fill = ModernTheme.CardTop[palette],
                    FillEnd = ModernTheme.CardBottom[palette],
                    Radius = 20,
                    Location = new Point(0, y),
                    Size = new Size(width, textHeight + 70),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    Cursor = Cursors.Hand
                };
                card.Controls.Add(new Label { Text = text, Font = font, ForeColor = ModernTheme.Ink, BackColor = Color.Transparent, Location = new Point(26, 18), Size = new Size(width - 52, textHeight + 6), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right });
                card.Controls.Add(new Label { Text = "From: " + page.Title + "  \u00B7  click to open", Font = ModernTheme.Ui(9, FontStyle.Bold), ForeColor = ModernTheme.Muted, BackColor = Color.Transparent, AutoSize = true, Location = new Point(26, textHeight + 38) });

                // Clicking the card (or its text) opens the page it came from.
                var captured = page;
                void OpenPage(object? s, EventArgs e) { selectedPage = captured; ShowPage(); }
                card.Click += OpenPage;
                foreach (Control child in card.Controls) { child.Click += OpenPage; child.Cursor = Cursors.Hand; }

                body.Controls.Add(card);
                y += card.Height + 14;
                count++;
            }
        }
        if (count == 0) AddEmptyState("No highlighted passages yet. Open a page and highlight key text.", 48);
    }

    private void ShowTrash() => ShowTrash(TrashKind.Pages);

    private void ShowTrash(TrashKind kind)
    {
        currentTrashKind = kind;
        SwapBody(BuildTrashScreen);
    }

    private void BuildTrashScreen()
    {
        currentView = ViewKind.Trash;
        UpdateNav();
        SetTitle("Trash");
        RefreshSide();
        layoutBody = null;
        body.AutoScroll = true;

        var width = Math.Max(240, body.ClientSize.Width - 20);
        var notebooks = service.GetTrashNotebooks().ToList();
        var pages = service.GetTrash().ToList();
        var pagesTab = new PillButton($"Pages ({pages.Count})", "", currentTrashKind == TrashKind.Pages ? PillStyle.Filled : PillStyle.Soft);
        var notebooksTab = new PillButton($"Notebooks ({notebooks.Count})", "", currentTrashKind == TrashKind.Notebooks ? PillStyle.Filled : PillStyle.Soft);
        pagesTab.Location = new Point(2, 8);
        notebooksTab.Location = new Point(pagesTab.Right + 8, 8);
        pagesTab.Click += (_, _) => ShowTrash(TrashKind.Pages);
        notebooksTab.Click += (_, _) => ShowTrash(TrashKind.Notebooks);
        body.Controls.AddRange([pagesTab, notebooksTab]);

        var y = 58;
        if (NotebookService.TrashDays > 0)
        {
            // Tell users the rule up front, so nothing disappears by surprise.
            body.Controls.Add(new Label
            {
                Text = $"Items in Trash can be restored. They are erased for good after {NotebookService.TrashDays} days.",
                ForeColor = ModernTheme.Muted,
                BackColor = Color.Transparent,
                Font = ModernTheme.Ui(9),
                AutoSize = true,
                Location = new Point(4, y)
            });
            y += 30;
        }

        void AddTrashRow(string title, DateTime? deletedAt, string deleteAccessibleName, Action viewAction, Action restoreAction, Action deleteAction)
        {
            var timeLeft = NotebookService.TrashTimeLeft(deletedAt); // e.g. "27 days left"

            var view = new PillButton("", Glyph.View, PillStyle.Soft)
            {
                AccessibleName = "View content"
            };
            var restore = new PillButton("", Glyph.Undo, PillStyle.Soft)
            {
                AccessibleName = "Restore"
            };
            var delete = new PillButton("", Glyph.Trash, PillStyle.Outline)
            {
                AccessibleName = deleteAccessibleName
            };
            trashToolTip.SetToolTip(view, "View content");
            trashToolTip.SetToolTip(restore, "Restore");
            trashToolTip.SetToolTip(delete, "Delete permanently");

            var stackedActions = width < 360;
            var row = new RoundedPanel
            {
                Fill = Color.White,
                BorderColor = ModernTheme.Line,
                Radius = 18,
                Location = new Point(0, y),
                Size = new Size(width, stackedActions ? 112 : 64),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var label = new Label
            {
                Text = timeLeft == "" ? title : $"{title}   \u00B7   {timeLeft}",
                Font = ModernTheme.Ui(11, FontStyle.Bold),
                ForeColor = ModernTheme.Ink,
                BackColor = Color.Transparent,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(24, 0),
                Size = new Size(stackedActions ? width - 48 : Math.Max(40, width - view.Width - restore.Width - delete.Width - 88), stackedActions ? 42 : 64),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            if (stackedActions)
            {
                view.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                restore.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                delete.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                view.Location = new Point(24, 60);
                restore.Location = new Point(view.Right + 8, 60);
                delete.Location = new Point(restore.Right + 8, 60);
            }
            else
            {
                view.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                restore.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                delete.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                var buttonLeft = width - 24 - view.Width - restore.Width - delete.Width - 16;
                view.Location = new Point(buttonLeft, 14);
                restore.Location = new Point(view.Right + 8, 14);
                delete.Location = new Point(restore.Right + 8, 14);
                label.Width = buttonLeft - 34;
            }
            row.Controls.Add(label);
            view.Click += (_, _) => viewAction();
            restore.Click += (_, _) => restoreAction();
            delete.Click += (_, _) => deleteAction();
            row.Controls.Add(view);
            row.Controls.Add(restore);
            row.Controls.Add(delete);
            body.Controls.Add(row);
            y += row.Height + 12;
        }

        if (currentTrashKind == TrashKind.Notebooks)
        {
            foreach (var notebook in notebooks)
            {
                var title = locks.IsLocked(notebook) ? "Locked notebook" : notebook.Name;
                AddTrashRow(title, notebook.DeletedAt, "Permanently delete notebook", () =>
                    ModernDialogs.ViewNotebookPages(this, notebook, title, page => locks.IsHidden(notebook, page)), () =>
                {
                    var selectRestoredNotebook = selectedNotebook.Deleted;
                    service.Restore(notebook);
                    if (selectRestoredNotebook)
                    {
                        selectedNotebook = notebook;
                        selectedPage = service.GetFirstActivePage(notebook);
                    }
                    RefreshNotebooks();
                    ShowTrash(TrashKind.Notebooks);
                }, () =>
                {
                    if (!ModernDialogs.ConfirmDelete(this, "Delete notebook forever?", title,
                            "and all of its pages will be permanently erased.")) return;
                    service.PermanentlyDelete(notebook);
                    ShowTrash(TrashKind.Notebooks);
                });
            }
            if (notebooks.Count == 0) AddEmptyState("No deleted notebooks.", y);
        }
        else
        {
            foreach (var page in pages)
            {
                var owner = service.Notebooks.First(n => n.Pages.Contains(page));
                var title = locks.IsHidden(owner, page) ? "Locked page" : page.Title;
                AddTrashRow(title, page.DeletedAt, "Permanently delete page", () =>
                {
                    var content = locks.IsHidden(owner, page)
                        ? "This page or its notebook is locked. Its content is hidden."
                        : page.Content;
                    ModernDialogs.ViewContent(this, title, content);
                }, () =>
                {
                    service.Restore(page);
                    ShowTrash(TrashKind.Pages);
                }, () =>
                {
                    if (!ModernDialogs.ConfirmDelete(this, "Delete page forever?", title,
                            "will be permanently erased, including its drawings.")) return;
                    service.PermanentlyDelete(page);
                    ShowTrash(TrashKind.Pages);
                });
            }
            if (pages.Count == 0) AddEmptyState("No deleted pages.", y);
        }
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
        selectedPage = service.GetFirstActivePage(selectedNotebook); // skip pages that are in Trash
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
        // Leaving the current screen: keep the page's formatting, then forget the old editor.
        SyncEditorMarks();
        pageEditor = null;
        editorPage = null;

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