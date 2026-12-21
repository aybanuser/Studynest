using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using StudyNest.Models;
using StudyNest.Services;
using StudyNest.Views;

namespace StudyNest.ModernUI;

/// <summary>
/// The redesigned main window: purple shell, rounded white workspace, pastel page cards and a right-hand
/// panel with a calendar and study highlights. It uses the same services and lock rules as StudyNestForm.
/// </summary>
internal sealed partial class ModernStudyNestForm : Form
{
    private enum ViewKind { Notes, Study, Trash }

    private const int SidebarWidth = 236;
    private const int SidePanelWidth = 304;
    private const int ShellInset = 24;
    private const int BodyPad = 32;     // space between the workspace edge and the page contents
    private const int HighlightTop = 506;

    private readonly NotebookService service = new();
    private readonly LockService locks = new();
    private readonly ModernLockUi lockUi;
    private bool focusMode;
    private FormWindowState windowStateBeforeFocusMode;
    private FormBorderStyle borderStyleBeforeFocusMode;
    private int highlightColorArgb = Color.FromArgb(255, 236, 153).ToArgb();
    private DrawingOverlay? drawingOverlay;
    private List<DrawingBlock> originalDrawings = [];

    // AUTO-SAVE: after a change we wait 1.5 seconds, then save once.
    // If the user keeps typing, the wait restarts, so we save once after they pause
    // instead of on every key press.
    private readonly System.Windows.Forms.Timer saveTimer = new() { Interval = 1500 };
    private bool hasUnsavedChanges;

    private Notebook selectedNotebook;
    private PageNote selectedPage;
    private ViewKind currentView = ViewKind.Notes;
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
    private ContextMenuStrip? searchSuggestions;
    private MiniCalendar calendar = null!;
    private RoundedPanel reminderHost = null!;
    private Label reminderDateLabel = null!;
    private PillButton addReminderButton = null!;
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
        // FLICKER FIX: paint off-screen only while the user drags the window edge (smooth resizing),
        // and normally otherwise (so the blinking text cursor doesn't repaint the whole window).
        ResizeBegin += (_, _) => { isResizing = true; NativeUi.SetComposited(this, true); };
        ResizeEnd += (_, _) => { isResizing = false; NativeUi.SetComposited(this, false); };
        lockUi = new ModernLockUi(locks, this); // must be created before BuildShell/ShowPage use it
        service.Changed += MarkChanged; // new page, trash, restore, new notebook
        locks.Changed += MarkChanged;   // password set or removed
        saveTimer.Tick += (_, _) => SaveNow();
        BuildShell();
        RefreshNotebooks();
        ShowPage();
    }

    // ---------------------------------------------------------------- anti-flicker

    // FLICKER FIX: composited painting (see NativeUi.SetComposited) is switched on only while the
    // window is being resized, in the constructor: ResizeBegin turns it on, ResizeEnd turns it off.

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
        CloseSearchSuggestions();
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
        if (e.KeyCode == Keys.F11 && !e.Control && !e.Alt && !e.Shift &&
            currentView == ViewKind.Notes && !selectedNotebook.Deleted &&
            !locks.IsLocked(selectedNotebook) && !locks.IsLocked(selectedPage))
        {
            ToggleFocusMode();
            e.Handled = e.SuppressKeyPress = true;
            return;
        }

        if (e.KeyCode == Keys.Escape && focusMode)
        {
            ToggleFocusMode();
            e.Handled = e.SuppressKeyPress = true;
            return;
        }

        if (e.Control && e.KeyCode == Keys.N && currentView == ViewKind.Notes &&
            !selectedNotebook.Deleted && !locks.IsLocked(selectedNotebook))
        {
            selectedPage = service.AddPage(selectedNotebook);
            ShowPage();
            e.Handled = e.SuppressKeyPress = true;
            return;
        }

        if (e.Control && e.KeyCode == Keys.F)
        {
            if (focusMode) ToggleFocusMode();
            search.Box.Focus();
            search.Box.SelectAll();
            e.Handled = e.SuppressKeyPress = true;
            return;
        }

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
        if (focusMode)
        {
            sidebarHost.Visible = false;
            side.Visible = false;
            workspace.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
            LayoutWorkspace();
            return;
        }

        var inner = InnerBounds();
        PlaceSidebar(inner);
        PlaceSide(inner);      // before the workspace: the workspace needs to know whether the right panel is shown
        PlaceWorkspace(inner);
    }

    /// <summary>The workspace's left edge follows the sidebar's right edge, so it is pushed along while the sidebar slides.</summary>
    private void PlaceWorkspace(Rectangle inner)
    {
        if (focusMode)
        {
            workspace.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
            return;
        }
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
                OpenNotebook(captured);
            };

            var contextMenu = new ContextMenuStrip
            {
                Font = ModernTheme.Ui(10),
                ShowImageMargin = false
            };
            contextMenu.Items.Add("Open notebook", null, (_, _) => OpenNotebook(captured));
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add("Rename notebook...", null, (_, _) => RenameNotebook(captured));
            contextMenu.Items.Add(new ToolStripSeparator());
            lockUi.AddMenuItems(contextMenu, "this notebook", captured, RefreshCurrentView);
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add("Move to Trash", null, (_, _) => MoveNotebookToTrash(captured));
            ModernTheme.StyleContextMenu(contextMenu);
            item.ContextMenuStrip = contextMenu;
            item.Disposed += (_, _) => contextMenu.Dispose();

            notebookList.Controls.Add(item);
        }
        notebookList.ResumeLayout();
        NativeUi.Thaw(notebookList);
    }

    private void OpenNotebook(Notebook notebook)
    {
        selectedNotebook = notebook;
        selectedPage = service.GetFirstActivePage(notebook);
        RefreshNotebooks();
        ShowPage();
    }

    private void RenameNotebook(Notebook notebook)
    {
        var name = ModernDialogs.Prompt(this, "Rename notebook", "Enter a new notebook name:",
            notebook.Name, "Save");
        if (string.IsNullOrWhiteSpace(name)) return;

        service.RenameNotebook(notebook, name);
        RefreshNotebooks();
        if (notebook == selectedNotebook) RefreshCurrentView();
    }

    private void RenamePage(PageNote page)
    {
        var title = ModernDialogs.Prompt(this, "Rename page", "Enter a new page name:",
            page.Title, "Save");
        if (string.IsNullOrWhiteSpace(title)) return;

        service.RenamePage(page, title);
        RefreshCurrentView();
    }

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
        searchTimer.Tick += (_, _) => { searchTimer.Stop(); UpdateSearchSuggestions(); };
        search.ValueChanged += (_, _) => { searchTimer.Stop(); searchTimer.Start(); };
        search.Box.Enter += (_, _) => UpdateSearchSuggestions();
        search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                searchTimer.Stop();
                CloseSearchSuggestions();
                Search(search.Value);
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                CloseSearchSuggestions();
                e.Handled = e.SuppressKeyPress = true;
            }
        };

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
        if (focusMode)
        {
            toggle.Visible = false;
            titleLabel.Visible = false;
            search.Visible = false;
            body.SetBounds(0, 0, w, h);
            toast.Location = new Point((w - toast.Width) / 2, Math.Max(0, h - 76));
            layoutBody?.Invoke();
            return;
        }

        toggle.Visible = true;
        titleLabel.Visible = true;
        search.Visible = true;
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

    private void ToggleFocusMode()
    {
        if (!focusMode)
        {
            windowStateBeforeFocusMode = WindowState;
            borderStyleBeforeFocusMode = FormBorderStyle;
            focusMode = true;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            shell.Fill = Color.White;
            shell.Radius = 0;
            shell.ShadowSize = 0;
            workspace.Radius = 0;
        }
        else
        {
            focusMode = false;
            FormBorderStyle = borderStyleBeforeFocusMode;
            WindowState = windowStateBeforeFocusMode;
            shell.Fill = ModernTheme.ShellPurple;
            shell.Radius = 32;
            shell.ShadowSize = ShellInset;
            workspace.Radius = 26;
            toggle.Visible = true;
            titleLabel.Visible = true;
            search.Visible = true;
        }

        LayoutShell();
        ShowPage();
        if (focusMode) pageEditor?.Focus();
    }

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
        moveNotebook.Click += (_, _) => MoveNotebookToTrash(selectedNotebook);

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
            var contextMenu = new ContextMenuStrip { ShowImageMargin = false };
            contextMenu.Items.Add("Open page", null, (_, _) =>
            {
                selectedPage = captured;
                ShowPage();
            });
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add("Rename page...", null, (_, _) => RenamePage(captured));
            contextMenu.Items.Add(new ToolStripSeparator());
            lockUi.AddMenuItems(contextMenu, "this page", captured, RefreshAll);
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add("Move to Trash", null, (_, _) =>
            {
                var owner = selectedNotebook;
                service.MoveToTrash(captured);
                if (captured == selectedPage) selectedPage = service.GetFirstActivePage(owner);
                RefreshCurrentView();
                ShowToast("Page moved to Trash", () =>
                {
                    service.Restore(captured);
                    if (owner.Deleted) { ShowToast("Page restored (its notebook is in Trash)"); return; }
                    selectedNotebook = owner;
                    selectedPage = captured;
                    RefreshNotebooks();
                    ShowPage();
                });
            });
            ModernTheme.StyleContextMenu(contextMenu);
            card.ContextMenuStrip = contextMenu;
            card.Disposed += (_, _) => contextMenu.Dispose();
            tabs.Controls.Add(card);
        }
        var addTab = new PageCard { AddMode = true, Size = new Size(96, 118), Margin = new Padding(0) };
        addTab.Click += (_, _) => { selectedPage = service.AddPage(selectedNotebook); ShowPage(); };
        tabs.Controls.Add(addTab);
        body.Controls.AddRange([heading, addPage, notebookLock, moveNotebook, tabs]);

        Label? focusTitle = null;
        PillButton? exitFocus = null;
        if (focusMode)
        {
            heading.Visible = false;
            addPage.Visible = false;
            notebookLock.Visible = false;
            moveNotebook.Visible = false;
            tabs.Visible = false;
            focusTitle = new Label
            {
                Text = $"{selectedNotebook.Name}  \u00B7  {selectedPage.Title}",
                Font = ModernTheme.Ui(12, FontStyle.Bold),
                ForeColor = ModernTheme.Muted,
                BackColor = Color.Transparent,
                AutoEllipsis = true
            };
            exitFocus = new PillButton("Exit focus mode (Esc)", Glyph.View, PillStyle.Soft);
            exitFocus.Click += (_, _) => ToggleFocusMode();
            body.Controls.Add(focusTitle);
            body.Controls.Add(exitFocus);
        }

        int LayoutTop()
        {
            var w = body.ClientSize.Width;
            heading.Location = new Point(2, 8);
            // RESPONSIVE: the three buttons must fit between the "Pages" label and the right edge.
            // If the window is too narrow, "Move notebook to Trash" (then "Notebook lock") shows only its icon.
            FitButtonRow(w - heading.Right - 16, 10, [moveNotebook, notebookLock, addPage], [moveNotebook, notebookLock]);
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
        var page0 = selectedPage;
        var title = new Label { Text = page0.Title, Font = ModernTheme.Ui(26, FontStyle.Bold), ForeColor = ModernTheme.Ink, BackColor = Color.Transparent, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        var tools = new FlowLayoutPanel { WrapContents = true, BackColor = Color.White };
        // FORMATTING: each button switches its style on/off for the selected text (real formatting, no symbols).
        var formatButtons = new Dictionary<MarkType, PillButton>
        {
            [MarkType.Bold] = AddTool(tools, "B", FontStyle.Bold, () => ApplyFormat(MarkType.Bold)),
            [MarkType.Italic] = AddTool(tools, "I", FontStyle.Italic, () => ApplyFormat(MarkType.Italic)),
            [MarkType.Highlight] = AddTool(tools, "Highlight", FontStyle.Regular, () => ApplyFormat(MarkType.Highlight)),
            [MarkType.Underline] = AddTool(tools, "U", FontStyle.Underline, () => ApplyFormat(MarkType.Underline)),
        };
        var highlightColorButton = AddTool(tools, "Highlight color", FontStyle.Regular, () => { });
        highlightColorButton.Visible = false;
        var highlightColorMenu = CreateColorMenu(
        [
            ("Yellow", Color.FromArgb(255, 236, 153).ToArgb()),
            ("Green", Color.FromArgb(183, 228, 199).ToArgb()),
            ("Blue", Color.FromArgb(189, 224, 254).ToArgb()),
            ("Pink", Color.FromArgb(255, 200, 221).ToArgb()),
            ("Purple", Color.FromArgb(220, 198, 242).ToArgb()),
            ("Orange", Color.FromArgb(255, 214, 165).ToArgb())
        ], SetHighlightColor);
        highlightColorButton.Click += (_, _) => highlightColorMenu.Show(highlightColorButton, new Point(0, highlightColorButton.Height + 4));
        highlightColorButton.Disposed += (_, _) => highlightColorMenu.Dispose();
        trashToolTip.SetToolTip(formatButtons[MarkType.Bold], "Bold (Ctrl+B)");
        trashToolTip.SetToolTip(formatButtons[MarkType.Italic], "Italic (Ctrl+I)");
        trashToolTip.SetToolTip(formatButtons[MarkType.Highlight], "Highlight (Ctrl+H)");
        trashToolTip.SetToolTip(formatButtons[MarkType.Underline], "Underline (Ctrl+U)");

        var drawButton = AddTool(tools, "Draw", FontStyle.Regular, () => { }, Glyph.Edit);
        var drawingOptions = new List<Control>();
        void AddDrawingOption(Control control)
        {
            control.Visible = false;
            control.Margin = new Padding(0, 0, 8, 4);
            tools.Controls.Add(control);
            drawingOptions.Add(control);
        }

        PillButton DrawingAction(string text, Action action, PillStyle style = PillStyle.Soft)
        {
            var button = new PillButton(text, "", style)
            {
                Font = ModernTheme.Ui(9),
                Margin = new Padding(0, 0, 8, 4)
            };
            button.Click += (_, _) => action();
            return button;
        }

        var saveDrawingButton = DrawingAction("Save", () => { }, PillStyle.Filled);
        AddDrawingOption(saveDrawingButton);
        AddDrawingOption(DrawingAction("Undo line", () => drawingOverlay?.UndoLine()));
        AddDrawingOption(DrawingAction("Clear drawing", () => drawingOverlay?.Clear()));
        AddDrawingOption(DrawingAction("Save as PNG", ExportDrawingOverlay));
        var cancelDrawingButton = DrawingAction("Cancel", () => { }, PillStyle.Outline);
        AddDrawingOption(cancelDrawingButton);

        var drawingTool = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = ModernTheme.Ui(9),
            Width = 120,
            Height = 34,
            BackColor = Color.White,
            ForeColor = ModernTheme.Ink
        };
        drawingTool.Items.AddRange(Enum.GetValues<DrawingToolType>().Cast<object>().ToArray());
        drawingTool.SelectedItem = DrawingToolType.Pen;
        drawingTool.SelectedIndexChanged += (_, _) =>
        {
            if (drawingOverlay is not null && drawingTool.SelectedItem is DrawingToolType type)
                drawingOverlay.ActiveTool = type;
        };
        AddDrawingOption(drawingTool);

        var drawingSize = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Font = ModernTheme.Ui(9),
            Width = 72,
            Height = 34,
            BackColor = Color.White,
            ForeColor = ModernTheme.Ink
        };
        drawingSize.Items.AddRange([1, 2, 3, 5, 8, 12, 16, 24]);
        drawingSize.SelectedItem = 3;
        drawingSize.SelectedIndexChanged += (_, _) =>
        {
            if (drawingOverlay is not null && drawingSize.SelectedItem is int size)
                drawingOverlay.PenThickness = size;
        };
        AddDrawingOption(drawingSize);

        var penColorButton = DrawingAction("Pen color", () => { });
        var penColorMenu = CreateColorMenu(
        [
            ("Black", Color.FromArgb(36, 36, 36).ToArgb()),
            ("Red", Color.FromArgb(229, 57, 53).ToArgb()),
            ("Blue", Color.FromArgb(25, 118, 210).ToArgb()),
            ("Green", Color.FromArgb(46, 125, 50).ToArgb()),
            ("Purple", ModernTheme.Primary.ToArgb()),
            ("Orange", Color.FromArgb(239, 108, 0).ToArgb())
        ], color => { if (drawingOverlay is not null) drawingOverlay.PenColorArgb = color; });
        penColorButton.Click += (_, _) => penColorMenu.Show(penColorButton, new Point(0, penColorButton.Height + 4));
        penColorButton.Disposed += (_, _) => penColorMenu.Dispose();
        AddDrawingOption(penColorButton);

        var movePageToTrash = AddTool(tools, "Move to trash", FontStyle.Regular, () =>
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
        var focusModeButton = AddTool(tools, "Focus mode", FontStyle.Regular, ToggleFocusMode, Glyph.View);
        trashToolTip.SetToolTip(focusModeButton, "Focus mode (F11; Esc to exit)");
        // LOCK: menu button (Set password / Lock now / Remove lock) for this page, at the end of the toolbar.
        var pageLockButton = lockUi.CreateMenuButton("Page lock", "this page", selectedPage, RefreshAll);
        tools.Controls.Add(pageLockButton);

        // ---- the editor, inside a rounded white card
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
            highlightColorButton.Visible = RichTextFormatting.IsOn(editor, MarkType.Highlight);
        };
        editor.KeyDown += EditorKeyDown;
        pageEditor = editor;
        editorPage = page0;
        var editorCard = new RoundedPanel { Fill = Color.White, BorderColor = ModernTheme.Line, Radius = 22, Padding = new Padding(24, 20, 20, 16) };
        editorCard.Controls.Add(editor);
        var drawingData = GetDrawingData(page0.Drawings);
        var overlay = new DrawingOverlay(drawingData.Strokes, drawingData.Styles) { Dock = DockStyle.Fill };
        drawingOverlay = overlay;
        overlay.Changed += (_, _) =>
        {
            SaveOverlayDrawings(page0, overlay);
            page0.UpdatedAt = DateTime.Now;
            MarkChanged();
        };
        editorCard.Controls.Add(overlay);

        var tip = new Label { Text = "Tip: select text, then press B, I, U or Highlight (Ctrl+B / I / U / H). Highlights appear in the Study List. Press Draw to sketch.", ForeColor = ModernTheme.Muted, BackColor = Color.Transparent, Font = ModernTheme.Ui(9), AutoSize = true };
        tip.Visible = !focusMode;
        body.Controls.AddRange([title, tools, editorCard, tip]);

        var optionControls = drawingOptions;
        var highlightActive = RichTextFormatting.IsOn(editor, MarkType.Highlight);
        highlightColorButton.Visible = highlightActive;
        movePageToTrash.Visible = !focusMode;
        focusModeButton.Visible = !focusMode;
        pageLockButton.Visible = !focusMode;

        void SetDrawingMode(bool active)
        {
            overlay.Visible = active;
            drawButton.Style = active ? PillStyle.Filled : PillStyle.Soft;
            foreach (var control in optionControls) control.Visible = active;
            if (active)
            {
                overlay.Cursor = Cursors.Cross;
                overlay.BringToFront();
            }
            else
            {
                overlay.Cursor = Cursors.Default;
                editor.Focus();
            }
            layoutBody?.Invoke();
        }

        void StartDrawingMode()
        {
            if (overlay.Visible) return;
            originalDrawings = CloneDrawings(page0.Drawings);
            SetDrawingMode(true);
        }

        void SaveDrawingMode()
        {
            SaveOverlayDrawings(page0, overlay);
            page0.UpdatedAt = DateTime.Now;
            SetDrawingMode(false);
            MarkChanged();
        }

        void CancelDrawingMode()
        {
            page0.Drawings.Clear();
            page0.Drawings.AddRange(CloneDrawings(originalDrawings));
            LoadDrawingOverlay(overlay, originalDrawings);
            page0.UpdatedAt = DateTime.Now;
            SetDrawingMode(false);
            MarkChanged();
        }

        drawButton.Click += (_, _) => StartDrawingMode();
        saveDrawingButton.Click += (_, _) => SaveDrawingMode();
        cancelDrawingButton.Click += (_, _) => CancelDrawingMode();

        if (focusTitle is not null && exitFocus is not null)
        {
            title.Visible = false;
            exitFocus.BringToFront();
        }

        layoutBody = () =>
        {
            var w = body.ClientSize.Width;
            var h = body.ClientSize.Height;
            if (focusMode && focusTitle is not null && exitFocus is not null)
            {
                focusTitle.SetBounds(24, 14, Math.Max(0, w - 260), 34);
                exitFocus.SetBounds(Math.Max(24, w - exitFocus.Width - 24), 10, exitFocus.Width, 40);
                tools.SetBounds(24, 54, Math.Max(0, w - 48), 82);
                editorCard.SetBounds(24, 142, Math.Max(0, w - 48), Math.Max(120, h - 162));
                return;
            }

            LayoutTop();
            title.SetBounds(0, 196, w, 58);
            tools.SetBounds(0, 258, w, 80);
            var tipTop = h - 22;
            tip.Location = new Point(2, tipTop);
            editorCard.SetBounds(0, 342, w, Math.Max(120, tipTop - 350));
        };
        layoutBody();
        ScrollCardIntoView(tabs, selectedCard);
    }

    private static (List<List<Point>> Strokes, List<DrawingStrokeStyle> Styles) GetDrawingData(
        IEnumerable<DrawingBlock> drawings)
    {
        var strokes = new List<List<Point>>();
        var styles = new List<DrawingStrokeStyle>();
        var defaultStyle = new DrawingStrokeStyle(Color.FromArgb(75, 92, 207).ToArgb(), 3);
        foreach (var drawing in drawings)
        {
            for (var index = 0; index < drawing.Strokes.Count; index++)
            {
                var stroke = drawing.Strokes[index];
                if (stroke.Count == 0) continue;
                strokes.Add(new List<Point>(stroke));
                styles.Add(index < drawing.StrokeStyles.Count ? drawing.StrokeStyles[index] : defaultStyle);
            }
        }
        return (strokes, styles);
    }

    private static List<DrawingBlock> CloneDrawings(IEnumerable<DrawingBlock> drawings) =>
        drawings.Select(drawing => new DrawingBlock
        {
            Id = drawing.Id,
            Location = drawing.Location,
            Size = drawing.Size,
            Strokes = drawing.Strokes.Select(stroke => new List<Point>(stroke)).ToList(),
            StrokeStyles = drawing.StrokeStyles.ToList()
        }).ToList();

    private static void LoadDrawingOverlay(DrawingOverlay overlay, IEnumerable<DrawingBlock> drawings)
    {
        var data = GetDrawingData(drawings);
        overlay.Strokes.Clear();
        overlay.Strokes.AddRange(data.Strokes);
        overlay.StrokeStyles.Clear();
        overlay.StrokeStyles.AddRange(data.Styles);
        overlay.Invalidate();
    }

    private static void SaveOverlayDrawings(PageNote page, DrawingOverlay overlay)
    {
        var pairs = overlay.Strokes
            .Select((stroke, index) => (stroke, index))
            .Where(pair => pair.stroke.Count > 0)
            .ToList();
        if (pairs.Count == 0)
        {
            page.Drawings.Clear();
            return;
        }

        var drawing = page.Drawings.FirstOrDefault() ?? new DrawingBlock();
        drawing.Strokes = pairs.Select(pair => new List<Point>(pair.stroke)).ToList();
        drawing.StrokeStyles = pairs.Select(pair => overlay.StrokeStyles[pair.index]).ToList();
        drawing.Location = Point.Empty;
        drawing.Size = overlay.ClientSize;
        page.Drawings.Clear();
        page.Drawings.Add(drawing);
    }

    private void ExportDrawingOverlay()
    {
        if (drawingOverlay is null) return;
        using var dialog = new SaveFileDialog { Filter = "PNG image|*.png", FileName = "drawing.png" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        using var bitmap = new Bitmap(Math.Max(1, drawingOverlay.ClientSize.Width), Math.Max(1, drawingOverlay.ClientSize.Height));
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.White);
            DrawingRenderer.DrawStrokes(graphics, drawingOverlay.Strokes, drawingOverlay.StrokeStyles);
        }
        bitmap.Save(dialog.FileName, ImageFormat.Png);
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

    /// <summary>
    /// RESPONSIVE BUTTON ROWS. When the window is narrow, a row of pill buttons can be wider than its space,
    /// so buttons overlap other things or get cut off. This first gives every button its full label.
    /// If the row is still too wide, it turns buttons into icon-only buttons, in the order given,
    /// until the row fits. The full label moves into a tooltip, so hovering still says what the button does.
    /// </summary>
    /// <param name="availableWidth">How many pixels the row may use.</param>
    /// <param name="gap">The space between two buttons.</param>
    /// <param name="all">Every button in the row.</param>
    /// <param name="shrinkOrder">The buttons that may become icon-only, most expendable first.</param>
    private void FitButtonRow(int availableWidth, int gap, PillButton[] all, PillButton[] shrinkOrder)
    {
        // 1. Start from the full labels. AccessibleName keeps each button's full label
        //    (screen readers use it too, so an icon-only button still has a name).
        foreach (var button in all)
        {
            button.AccessibleName ??= button.Text;
            button.Text = button.AccessibleName ?? "";
        }

        int RowWidth() => all.Sum(b => b.Width) + gap * (all.Length - 1);

        // 2. Still too wide? Hide labels one button at a time until the row fits.
        foreach (var button in shrinkOrder)
        {
            if (RowWidth() <= availableWidth) return;
            if (button.IconText.Length == 0) continue; // a button without an icon would be blank, so skip it
            trashToolTip.SetToolTip(button, button.AccessibleName);
            button.Text = ""; // PillButton resizes itself to a round icon button
        }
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
        RichTextFormatting.Toggle(pageEditor, type,
            type == MarkType.Highlight ? highlightColorArgb : null);
        pageEditor.Focus(); // clicking the button took the focus away; give it back so typing continues
        editorPage.UpdatedAt = DateTime.Now;
        SyncEditorMarks();
        MarkChanged();      // formatting doesn't fire TextChanged, so ask for a save ourselves
        if (type == MarkType.Highlight) RefreshSide(); // the "Study highlights" panel shows highlights right away
    }

    private void SetHighlightColor(int colorArgb)
    {
        highlightColorArgb = colorArgb;
        if (pageEditor is null || pageEditor.IsDisposed || editorPage is null) return;
        RichTextFormatting.SetHighlightColor(pageEditor, colorArgb);
        editorPage.UpdatedAt = DateTime.Now;
        SyncEditorMarks();
        MarkChanged();
        RefreshSide();
        pageEditor.Focus();
    }

    private static ContextMenuStrip CreateColorMenu(
        (string Name, int Argb)[] options,
        Action<int> select)
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false };
        foreach (var option in options)
        {
            var color = option.Argb;
            menu.Items.Add(option.Name, null, (_, _) => select(color));
        }
        ModernTheme.StyleContextMenu(menu);
        return menu;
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
        SaveSearchHistory(query);
        var result = service.FindFirstMatch(query, locks.IsHidden);
        if (result is null) return;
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
        CloseSearchSuggestions();
        var query = search.Value.Trim();
        var menu = new ContextMenuStrip { ShowImageMargin = false };

        if (query.Length == 0)
        {
            menu.Items.Add(new ToolStripMenuItem("Recent searches") { Enabled = false });
            IReadOnlyList<string> history;
            try
            {
                history = SearchHistoryStore.GetRecent();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                menu.Items.Add(new ToolStripMenuItem("Search history unavailable") { Enabled = false });
                ShowToast(ex.Message);
                history = [];
            }

            if (history.Count == 0)
                menu.Items.Add(new ToolStripMenuItem("No recent searches") { Enabled = false });
            foreach (var item in history)
            {
                var captured = item;
                menu.Items.Add(captured, null, (_, _) =>
                {
                    searchTimer.Stop();
                    search.Value = captured;
                    CloseSearchSuggestions();
                    Search(captured);
                });
            }
        }
        else
        {
            menu.Items.Add(new ToolStripMenuItem("Suggested pages") { Enabled = false });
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

            if (matches.Count == 0)
                menu.Items.Add(new ToolStripMenuItem("No matching pages") { Enabled = false });
            foreach (var result in matches)
            {
                var captured = result;
                var label = $"{result.Page.Title}  \u00B7  {result.Notebook.Name}";
                menu.Items.Add(label, null, (_, _) =>
                {
                    SaveSearchHistory(query);
                    OpenSearchResult(captured);
                });
            }
        }

        ModernTheme.StyleContextMenu(menu);
        searchSuggestions = menu;
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(searchSuggestions, menu)) searchSuggestions = null;
            // CRASH FIX: don't dispose the menu here. Windows is still finishing closing it when Closed runs,
            // and touching a disposed menu throws ObjectDisposedException (the app closed on the next click,
            // e.g. the minimize button). Dispose it a moment later instead, once closing has finished.
            DisposeLater(menu);
        };
        menu.Show(search, new Point(0, search.Height + 4));
    }

    private void SaveSearchHistory(string query)
    {
        try
        {
            SearchHistoryStore.Add(query);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowToast("Couldn't save search history: " + ex.Message);
        }
    }

    private void CloseSearchSuggestions()
    {
        var menu = searchSuggestions;
        searchSuggestions = null;
        if (menu is null) return;
        // An open menu disposes itself after closing (see the Closed handler above);
        // one that was never shown has no Closed event coming, so dispose it here.
        if (menu.Visible) menu.Close();
        else DisposeLater(menu);
    }

    /// <summary>
    /// Disposes a menu after the current message has been handled, so WinForms can finish closing it first.
    /// </summary>
    private void DisposeLater(ContextMenuStrip menu)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(new Action(menu.Dispose));
        else menu.Dispose();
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
    // True while the user drags the window edge (see the constructor). SwapBody uses it so it never
    // switches composited painting off in the middle of a resize.
    private bool isResizing;

    private void SwapBody(Action build)
    {
        // FLICKER FIX (screen switches): paint off-screen for this one switch, then switch back.
        // 1. Composited painting makes Windows draw the new screen into a hidden image and show it in one go.
        // 2. Freeze stops the workspace from painting half-built steps while we swap the panels.
        // Composited is switched off again once the app is idle (after the new screen has painted),
        // so the blinking text cursor does not make the whole window repaint while typing.
        NativeUi.SetComposited(this, true);
        NativeUi.Freeze(workspace);
        try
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
        finally
        {
            NativeUi.Thaw(workspace); // allow painting again: the new screen is painted once, off-screen
            Application.Idle += EndSwitchPainting;
        }
    }

    /// <summary>
    /// Runs once, when the app is idle after a screen switch (all painting is done by then).
    /// Turns composited painting off again, unless the user is resizing the window right now.
    /// </summary>
    private void EndSwitchPainting(object? sender, EventArgs e)
    {
        Application.Idle -= EndSwitchPainting;
        if (!isResizing) NativeUi.SetComposited(this, false, repaint: false);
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