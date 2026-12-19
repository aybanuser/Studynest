using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Controls;

/// <summary>
/// A small card that shows a saved drawing scaled to fit (never enlarged). Click it to edit the drawing.
/// The card is a Border; the drawing itself is painted by a small inner control.
/// </summary>
internal sealed class DrawingPreview : Border
{
    public event EventHandler? Click;

    public DrawingPreview(List<List<System.Drawing.Point>> strokes)
    {
        Background = Palette.CanvasBackground;
        BorderBrush = Palette.Line;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(20);
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
        Child = new Surface(strokes);
        Tapped += (_, e) =>
        {
            e.Handled = true;
            Click?.Invoke(this, EventArgs.Empty);
        };
    }

    private sealed class Surface : Control
    {
        private const double Pad = 12;
        private readonly List<List<System.Drawing.Point>> strokes;

        public Surface(List<List<System.Drawing.Point>> strokes)
        {
            this.strokes = strokes;
            IsHitTestVisible = false; // clicks go to the card
        }

        public override void Render(DrawingContext context)
        {
            var all = strokes.SelectMany(stroke => stroke).ToList();
            if (all.Count == 0) return;

            int minX = all.Min(p => p.X), maxX = all.Max(p => p.X);
            int minY = all.Min(p => p.Y), maxY = all.Max(p => p.Y);
            double width = Math.Max(1, maxX - minX), height = Math.Max(1, maxY - minY);

            var target = Bounds.Size;
            var scale = Math.Min(1.0, Math.Min((target.Width - 2 * Pad) / width, (target.Height - 2 * Pad) / height));
            if (scale <= 0) return;

            var left = Pad + (target.Width - 2 * Pad - width * scale) / 2;
            var top = Pad + (target.Height - 2 * Pad - height * scale) / 2;

            DrawingRenderer.Draw(context, strokes,
                p => new Avalonia.Point(left + (p.X - minX) * scale, top + (p.Y - minY) * scale));
        }
    }
}