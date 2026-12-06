using System.Drawing.Drawing2D;
using StudyNest.Models; // DrawingBlock
using StudyNest.Views; // DrawingRenderer (reused as it is)

namespace StudyNest.ModernUI;

/// <summary>
/// A small drawing canvas that floats on top of the notepad.
/// Draw on the white area. Drag the top bar to move it, drag the corner to resize it.
/// The buttons in the top bar are: undo last line, clear everything, and delete this drawing.
/// </summary>
internal sealed class DrawingBlockView : Control
{
    private const int HeaderHeight = 30;
    private const int GripSize = 18;

    private enum Mode { None, Draw, Move, Resize }

    private Mode mode;
    private List<Point>? current;   // the line being drawn right now
    private Point dragStart;        // mouse position (on screen) when a move/resize began
    private Point startLocation;
    private Size startSize;

    public DrawingBlockView(DrawingBlock block, int number)
    {
        Block = block;
        Number = number;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.White; // solid, so it can be dragged over the text box without transparency problems
        Size = block.Size;
        Cursor = Cursors.Cross;
    }

    public DrawingBlock Block { get; }

    /// <summary>1, 2 or 3. Shown in the top bar.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Number { get; set; }

    /// <summary>Raised when the user clicks the X. The form removes the drawing.</summary>
    public event EventHandler? DeleteRequested;

    private Rectangle UndoRect => new(Width - 88, 2, 26, 26);
    private Rectangle ClearRect => new(Width - 60, 2, 26, 26);
    private Rectangle DeleteRect => new(Width - 32, 2, 26, 26);
    private Rectangle GripRect => new(Width - GripSize, Height - GripSize, GripSize, GripSize);

    /// <summary>Keeps the drawing inside its parent (used after the notepad is resized).</summary>
    public void ClampToParent()
    {
        if (Parent is null) return;
        var area = Parent.ClientSize;
        Size = new Size(Math.Min(Width, Math.Max(180, area.Width)), Math.Min(Height, Math.Max(140, area.Height)));
        Location = new Point(
            Math.Clamp(Left, 0, Math.Max(0, area.Width - Width)),
            Math.Clamp(Top, 0, Math.Max(0, area.Height - Height)));
        Block.Location = Location;
        Block.Size = Size;
    }

    private void BeginDrag()
    {
        dragStart = Cursor.Position;
        startLocation = Location;
        startSize = Size;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        BringToFront(); // whichever drawing you touch comes to the front

        if (DeleteRect.Contains(e.Location)) { DeleteRequested?.Invoke(this, EventArgs.Empty); return; }
        if (UndoRect.Contains(e.Location))
        {
            if (Block.Strokes.Count > 0) Block.Strokes.RemoveAt(Block.Strokes.Count - 1);
            Invalidate();
            return;
        }
        if (ClearRect.Contains(e.Location)) { Block.Strokes.Clear(); Invalidate(); return; }
        if (GripRect.Contains(e.Location)) { mode = Mode.Resize; BeginDrag(); return; }
        if (e.Y < HeaderHeight) { mode = Mode.Move; BeginDrag(); return; }

        // Every mouse press starts a NEW line, so lifting the mouse cuts the line.
        mode = Mode.Draw;
        current = [new Point(e.X, e.Y - HeaderHeight)];
        Block.Strokes.Add(current);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        switch (mode)
        {
            case Mode.Draw when current is not null:
                var point = new Point(e.X, e.Y - HeaderHeight);
                if (current.Count == 0 || current[^1] != point)
                {
                    current.Add(point);
                    Invalidate();
                }
                break;

            case Mode.Move:
            {
                var area = Parent?.ClientSize ?? Size;
                var dx = Cursor.Position.X - dragStart.X;
                var dy = Cursor.Position.Y - dragStart.Y;
                Location = new Point(
                    Math.Clamp(startLocation.X + dx, 0, Math.Max(0, area.Width - Width)),
                    Math.Clamp(startLocation.Y + dy, 0, Math.Max(0, area.Height - Height)));
                break;
            }

            case Mode.Resize:
            {
                var area = Parent?.ClientSize ?? new Size(2000, 2000);
                var dx = Cursor.Position.X - dragStart.X;
                var dy = Cursor.Position.Y - dragStart.Y;
                Size = new Size(
                    Math.Clamp(startSize.Width + dx, 180, Math.Max(180, area.Width - Left)),
                    Math.Clamp(startSize.Height + dy, 140, Math.Max(140, area.Height - Top)));
                break;
            }

            default:
                Cursor = DeleteRect.Contains(e.Location) || UndoRect.Contains(e.Location) || ClearRect.Contains(e.Location) ? Cursors.Hand
                    : GripRect.Contains(e.Location) ? Cursors.SizeNWSE
                    : e.Y < HeaderHeight ? Cursors.SizeAll
                    : Cursors.Cross;
                break;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (mode is Mode.Move or Mode.Resize)
        {
            Block.Location = Location; // remember where the user put it
            Block.Size = Size;
        }
        mode = Mode.None;
        current = null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = ModernTheme.RoundedRect(rect, 14);

        using (var surface = new SolidBrush(Color.FromArgb(252, 253, 255)))
            g.FillPath(surface, path);

        // Top bar (the part you drag), clipped to the rounded shape.
        var saved = g.Save();
        g.SetClip(path);
        using (var header = new SolidBrush(ModernTheme.Lavender))
            g.FillRectangle(header, 0, 0, Width, HeaderHeight);
        g.Restore(saved);

        using (var border = new Pen(Color.FromArgb(120, ModernTheme.Primary), 1.3f))
            g.DrawPath(border, path);

        // Grip dots + title + buttons
        using (var dots = new SolidBrush(ModernTheme.Muted))
            for (var row = 0; row < 2; row++)
                for (var col = 0; col < 3; col++)
                    g.FillEllipse(dots, 12 + col * 6, 10 + row * 6, 3, 3);
        ModernTheme.DrawText(g, $"Drawing {Number}", ModernTheme.Ui(9, FontStyle.Bold), ModernTheme.Muted,
            new RectangleF(36, 0, Math.Max(0, Width - 36 - 96), HeaderHeight));
        ModernTheme.DrawText(g, Glyph.Undo, ModernTheme.Icons(9), ModernTheme.Muted, UndoRect, StringAlignment.Center, StringAlignment.Center);
        ModernTheme.DrawText(g, Glyph.Trash, ModernTheme.Icons(9), ModernTheme.Muted, ClearRect, StringAlignment.Center, StringAlignment.Center);
        ModernTheme.DrawText(g, "\uE711", ModernTheme.Icons(9), ModernTheme.Danger, DeleteRect, StringAlignment.Center, StringAlignment.Center);

        // The lines, drawn below the top bar.
        var beforeStrokes = g.Save();
        g.SetClip(new RectangleF(1, HeaderHeight, Math.Max(0, Width - 2), Math.Max(0, Height - HeaderHeight - 1)));
        g.TranslateTransform(0, HeaderHeight);
        DrawingRenderer.DrawStrokes(g, Block.Strokes);
        g.Restore(beforeStrokes);

        // Resize grip (two small diagonal lines in the corner)
        using var gripPen = new Pen(Color.FromArgb(150, ModernTheme.Muted), 1.5f);
        g.DrawLine(gripPen, Width - 6, Height - 14, Width - 14, Height - 6);
        g.DrawLine(gripPen, Width - 6, Height - 9, Width - 9, Height - 6);
    }
}
