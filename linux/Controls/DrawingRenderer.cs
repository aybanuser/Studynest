using Avalonia.Media;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Controls;

/// <summary>
/// Draws pen strokes. Strokes are stored as System.Drawing points (that is what the shared Models and the
/// database use), so a "map" function converts each stored point to an on-screen Avalonia point.
/// </summary>
internal static class DrawingRenderer
{
    private const double Thickness = 3;

    public static void Draw(DrawingContext context, IEnumerable<List<System.Drawing.Point>> strokes,
        Func<System.Drawing.Point, Avalonia.Point> map)
    {
        var pen = new Pen(Palette.Primary, Thickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

        foreach (var stroke in strokes)
        {
            if (stroke.Count == 1)
            {
                // A single click makes a dot.
                context.DrawEllipse(Palette.Primary, null, map(stroke[0]), Thickness / 2, Thickness / 2);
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
