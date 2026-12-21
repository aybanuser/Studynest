using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using StudyNest.Models;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Controls;

/// <summary>
/// The transparent note overlay and drawing surface. Each held left click creates one stroke.
/// </summary>
internal sealed class DrawingCanvas : Grid
{
    private const double EraserRadius = 12;
    private static readonly int DefaultColor = System.Drawing.Color.FromArgb(75, 92, 207).ToArgb();

    private List<System.Drawing.Point>? current;
    private bool isDrawingEnabled;
    private bool transparentBackground;
    private bool isErasing;
    private bool gestureChanged;
    private readonly DrawingSurface surface;

    /// <summary>The strokes on the canvas (this is the canvas's own copy).</summary>
    public List<List<System.Drawing.Point>> Strokes { get; }
    public List<DrawingStrokeStyle> StrokeStyles { get; }
    public event EventHandler? Changed;
    public DrawingToolType ActiveTool { get; set; } = DrawingToolType.Pen;
    public int PenColorArgb { get; set; } = DefaultColor;
    public double PenThickness { get; set; } = 3;

    public bool TransparentBackground
    {
        get => transparentBackground;
        set
        {
            transparentBackground = value;
            Background = value ? Brushes.Transparent : Palette.CanvasBackground;
        }
    }

    public bool IsDrawingEnabled
    {
        get => isDrawingEnabled;
        set
        {
            isDrawingEnabled = value;
            Cursor = new Cursor(value ? StandardCursorType.Cross : StandardCursorType.Arrow);
        }
    }

    public DrawingCanvas(List<List<System.Drawing.Point>> strokes, List<DrawingStrokeStyle>? strokeStyles = null)
    {
        Strokes = strokes;
        StrokeStyles = strokeStyles ?? [];
        while (StrokeStyles.Count < Strokes.Count)
            StrokeStyles.Add(new DrawingStrokeStyle(DefaultColor, 3));
        if (StrokeStyles.Count > Strokes.Count)
            StrokeStyles.RemoveRange(Strokes.Count, StrokeStyles.Count - Strokes.Count);

        surface = new DrawingSurface(Strokes, StrokeStyles)
        {
            IsHitTestVisible = false,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch
        };
        Children.Add(surface);
        TransparentBackground = false;
        IsDrawingEnabled = true;
        ClipToBounds = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!IsDrawingEnabled) return;
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed) return;

        e.Pointer.Capture(this);
        gestureChanged = false;
        if (ActiveTool == DrawingToolType.Eraser)
        {
            isErasing = true;
            gestureChanged = EraseAt(point.Position);
        }
        else
        {
            current = [ToStored(point.Position)];
            Strokes.Add(current);
            StrokeStyles.Add(new DrawingStrokeStyle(PenColorArgb, PenThickness, ActiveTool));
            gestureChanged = true;
            Redraw();
        }
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (current is not null)
        {
            e.Handled = true;
            current.Add(ToStored(e.GetPosition(this)));
            gestureChanged = true;
            Redraw();
        }
        else if (isErasing)
        {
            e.Handled = true;
            gestureChanged |= EraseAt(e.GetPosition(this));
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (current is null && !isErasing) return;
        e.Handled = true;
        current = null;
        isErasing = false;
        e.Pointer.Capture(null);
        if (gestureChanged) Changed?.Invoke(this, EventArgs.Empty);
        gestureChanged = false;
    }

    public void UndoLine()
    {
        if (Strokes.Count == 0) return;
        Strokes.RemoveAt(Strokes.Count - 1);
        if (StrokeStyles.Count > Strokes.Count) StrokeStyles.RemoveAt(StrokeStyles.Count - 1);
        Redraw();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        if (Strokes.Count == 0) return;
        Strokes.Clear();
        StrokeStyles.Clear();
        Redraw();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Redraw()
    {
        InvalidateVisual();
        surface.InvalidateVisual();
    }

    private static System.Drawing.Point ToStored(Avalonia.Point point) =>
        new((int)Math.Round(point.X), (int)Math.Round(point.Y));

    private bool EraseAt(Avalonia.Point point)
    {
        var changed = false;
        for (var index = Strokes.Count - 1; index >= 0; index--)
        {
            if (!IsNearStroke(Strokes[index], point)) continue;
            Strokes.RemoveAt(index);
            if (index < StrokeStyles.Count) StrokeStyles.RemoveAt(index);
            changed = true;
        }

        if (changed) Redraw();
        return changed;
    }

    private static bool IsNearStroke(IReadOnlyList<System.Drawing.Point> stroke, Avalonia.Point point)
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
                : Math.Clamp(((point.X - start.X) * dx + (point.Y - start.Y) * dy) / lengthSquared, 0, 1);
            if (Distance(point, start.X + projection * dx, start.Y + projection * dy) <= EraserRadius)
                return true;
        }

        return false;
    }

    private static double Distance(Avalonia.Point point, double x, double y)
    {
        var dx = point.X - x;
        var dy = point.Y - y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private sealed class DrawingSurface(
        List<List<System.Drawing.Point>> strokes,
        List<DrawingStrokeStyle> styles) : Control
    {
        public override void Render(DrawingContext context) =>
            DrawingRenderer.Draw(context, strokes, styles, p => new Avalonia.Point(p.X, p.Y));
    }
}