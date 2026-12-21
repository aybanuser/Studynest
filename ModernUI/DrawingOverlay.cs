using StudyNest.Models;
using StudyNest.Views;
using System.ComponentModel;

namespace StudyNest.ModernUI;

internal sealed class DrawingOverlay : Control
{
    private const double EraserRadius = 12;
    private static readonly int DefaultColor = Color.FromArgb(75, 92, 207).ToArgb();
    private List<Point>? current;
    private bool isErasing;
    private bool gestureChanged;

    public List<List<Point>> Strokes { get; }
    public List<DrawingStrokeStyle> StrokeStyles { get; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DrawingToolType ActiveTool { get; set; } = DrawingToolType.Pen;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int PenColorArgb { get; set; } = DefaultColor;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double PenThickness { get; set; } = 3;
    public event EventHandler? Changed;

    public DrawingOverlay(List<List<Point>> strokes, List<DrawingStrokeStyle> styles)
    {
        Strokes = strokes;
        StrokeStyles = styles;
        while (StrokeStyles.Count < Strokes.Count)
            StrokeStyles.Add(new DrawingStrokeStyle(DefaultColor, 3));
        if (StrokeStyles.Count > Strokes.Count)
            StrokeStyles.RemoveRange(Strokes.Count, StrokeStyles.Count - Strokes.Count);

        // BLACK BOARD FIX: no OptimizedDoubleBuffer here. This overlay is see-through: Windows paints the
        // page underneath first (WS_EX_TRANSPARENT, below), then we draw only the strokes on top.
        // A double buffer starts out black and we never paint a background into it, so the whole
        // drawing area showed up black instead of showing the white page underneath.
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        SetStyle(ControlStyles.Selectable, false);
        BackColor = Color.Transparent;
        Cursor = Cursors.Cross;
        Visible = false;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            const int WsExTransparent = 0x20;
            var parameters = base.CreateParams;
            parameters.ExStyle |= WsExTransparent;
            return parameters;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e) =>
        DrawingRenderer.DrawStrokes(e.Graphics, Strokes, StrokeStyles);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Visible || e.Button != MouseButtons.Left) return;

        gestureChanged = false;
        if (ActiveTool == DrawingToolType.Eraser)
        {
            isErasing = true;
            gestureChanged = EraseAt(e.Location);
        }
        else
        {
            current = [e.Location];
            Strokes.Add(current);
            StrokeStyles.Add(new DrawingStrokeStyle(PenColorArgb, PenThickness, ActiveTool));
            gestureChanged = true;
            Invalidate();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (current is not null && e.Button == MouseButtons.Left)
        {
            current.Add(e.Location);
            gestureChanged = true;
            Invalidate();
        }
        else if (isErasing && e.Button == MouseButtons.Left)
        {
            gestureChanged |= EraseAt(e.Location);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || (current is null && !isErasing)) return;

        current = null;
        isErasing = false;
        if (gestureChanged) Changed?.Invoke(this, EventArgs.Empty);
        gestureChanged = false;
    }

    public void UndoLine()
    {
        if (Strokes.Count == 0) return;
        Strokes.RemoveAt(Strokes.Count - 1);
        if (StrokeStyles.Count > Strokes.Count) StrokeStyles.RemoveAt(StrokeStyles.Count - 1);
        RepaintWithPage();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        if (Strokes.Count == 0) return;
        Strokes.Clear();
        StrokeStyles.Clear();
        RepaintWithPage();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private bool EraseAt(Point point)
    {
        var changed = false;
        for (var index = Strokes.Count - 1; index >= 0; index--)
        {
            if (!IsNearStroke(Strokes[index], point)) continue;
            Strokes.RemoveAt(index);
            if (index < StrokeStyles.Count) StrokeStyles.RemoveAt(index);
            changed = true;
        }

        if (changed) RepaintWithPage();
        return changed;
    }

    /// <summary>
    /// Repaints this area together with the page underneath. Needed whenever a stroke is REMOVED
    /// (undo, clear, eraser): the overlay paints no background, so without repainting the page first,
    /// the removed stroke would still be visible. Adding a stroke only needs Invalidate().
    /// </summary>
    private void RepaintWithPage()
    {
        if (Parent is null) Invalidate();
        else Parent.Invalidate(Bounds, invalidateChildren: true);
    }

    private static bool IsNearStroke(IReadOnlyList<Point> stroke, Point point)
    {
        if (stroke.Count == 0) return false;
        if (stroke.Count == 1) return Distance(point, stroke[0].X, stroke[0].Y) <= EraserRadius;

        for (var index = 1; index < stroke.Count; index++)
        {
            var start = stroke[index - 1];
            var end = stroke[index];
            var dx = end.X - start.X;
            var dy = end.Y - start.Y;
            var lengthSquared = dx * dx + dy * dy;
            var projection = lengthSquared == 0
                ? 0
                : Math.Clamp(((point.X - start.X) * dx + (point.Y - start.Y) * dy) / (double)lengthSquared, 0, 1);
            if (Distance(point, start.X + projection * dx, start.Y + projection * dy) <= EraserRadius)
                return true;
        }
        return false;
    }

    private static double Distance(Point point, double x, double y)
    {
        var dx = point.X - x;
        var dy = point.Y - y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}