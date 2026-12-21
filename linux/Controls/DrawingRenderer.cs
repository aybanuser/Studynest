using Avalonia.Media;
using StudyNest.Models;

namespace StudyNest.Linux.Controls;

/// <summary>
/// Draws styled strokes stored as System.Drawing points, mapping them to Avalonia screen coordinates.
/// </summary>
internal static class DrawingRenderer
{
    private static readonly DrawingStrokeStyle DefaultStyle =
        new(System.Drawing.Color.FromArgb(75, 92, 207).ToArgb(), 3);

    public static void Draw(DrawingContext context, IEnumerable<List<System.Drawing.Point>> strokes,
        Func<System.Drawing.Point, Avalonia.Point> map) =>
        Draw(context, strokes.ToList(), [], map);

    public static void Draw(DrawingContext context, IReadOnlyList<List<System.Drawing.Point>> strokes,
        IReadOnlyList<DrawingStrokeStyle> styles, Func<System.Drawing.Point, Avalonia.Point> map)
    {
        for (var index = 0; index < strokes.Count; index++)
        {
            var stroke = strokes[index];
            var style = index < styles.Count ? styles[index] : DefaultStyle;
            var color = Avalonia.Media.Color.FromUInt32(unchecked((uint)style.ColorArgb));
            var width = Math.Max(1, style.Thickness);
            switch (style.Type)
            {
                case DrawingToolType.Marker:
                    width = Math.Max(width, 6);
                    color = Avalonia.Media.Color.FromArgb((byte)(color.A * 0.72), color.R, color.G, color.B);
                    break;
                case DrawingToolType.Highlighter:
                    color = Avalonia.Media.Color.FromArgb((byte)(color.A * 0.28), color.R, color.G, color.B);
                    break;
            }

            var brush = new SolidColorBrush(color);
            var pen = new Pen(brush, width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            if (stroke.Count == 1)
            {
                context.DrawEllipse(brush, null, map(stroke[0]), width / 2, width / 2);
            }
            else if (stroke.Count > 1)
            {
                // One polyline per stroke, never joined to the next one.
                var geometry = new StreamGeometry();
                using (var ctx = geometry.Open())
                {
                    ctx.BeginFigure(map(stroke[0]), false);
                    for (var i = 1; i < stroke.Count; i++)
                        ctx.LineTo(map(stroke[i]));
                    ctx.EndFigure(false);
                }
                context.DrawGeometry(null, pen, geometry);
            }
        }
    }
}
