using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Controls;

/// <summary>
/// The drawing surface in the drawing window. Every mouse press starts a NEW stroke,
/// so lifting the mouse cuts the line (same as the Windows version).
/// </summary>
internal sealed class DrawingCanvas : Control
{
    private List<System.Drawing.Point>? current;

    /// <summary>The strokes on the canvas (this is the canvas's own copy).</summary>
    public List<List<System.Drawing.Point>> Strokes { get; }

    public DrawingCanvas(List<List<System.Drawing.Point>> strokes)
    {
        Strokes = strokes;
        Cursor = new Cursor(StandardCursorType.Cross);
        ClipToBounds = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed) return;

        e.Pointer.Capture(this);
        current = [ToStored(point.Position)];
        Strokes.Add(current);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (current is null) return;
        current.Add(ToStored(e.GetPosition(this)));
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        current = null;
        e.Pointer.Capture(null);
    }

    public void UndoLine()
    {
        if (Strokes.Count > 0) Strokes.RemoveAt(Strokes.Count - 1);
        InvalidateVisual();
    }

    public void Clear()
    {
        Strokes.Clear();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        // Painting the background also makes the canvas receive the mouse.
        context.FillRectangle(Palette.CanvasBackground, new Rect(Bounds.Size));
        DrawingRenderer.Draw(context, Strokes, p => new Avalonia.Point(p.X, p.Y));
    }

    private static System.Drawing.Point ToStored(Avalonia.Point point) =>
        new((int)Math.Round(point.X), (int)Math.Round(point.Y));
}