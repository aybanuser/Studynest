using System.Drawing.Drawing2D;
using StudyNest.Models;

namespace StudyNest.Views;

internal static class DrawingRenderer
{
    private static readonly DrawingStrokeStyle DefaultStyle =
        new(Color.FromArgb(75, 92, 207).ToArgb(), 3);

    public static void DrawStrokes(Graphics g, List<List<Point>> strokes,
        IReadOnlyList<DrawingStrokeStyle>? styles = null)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (var index = 0; index < strokes.Count; index++)
        {
            var stroke = strokes[index];
            var style = styles is not null && index < styles.Count ? styles[index] : DefaultStyle;
            var color = Color.FromArgb(style.ColorArgb);
            var width = Math.Max(1, (float)style.Thickness);
            switch (style.Type)
            {
                case DrawingToolType.Marker:
                    width = Math.Max(width, 6);
                    color = Color.FromArgb((int)(color.A * 0.72), color.R, color.G, color.B);
                    break;
                case DrawingToolType.Highlighter:
                    color = Color.FromArgb((int)(color.A * 0.28), color.R, color.G, color.B);
                    break;
            }

            using var pen = new Pen(color, width)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            using var dot = new SolidBrush(color);
            if (stroke.Count == 1)
                g.FillEllipse(dot, stroke[0].X - width / 2, stroke[0].Y - width / 2, width, width);
            else if (stroke.Count > 1)
                g.DrawLines(pen, stroke.ToArray()); // one polyline per stroke, never joined to the next
        }
    }

    public static void DrawStrokesFit(Graphics g, List<List<Point>> strokes, Size target,
        IReadOnlyList<DrawingStrokeStyle>? styles = null)
    {
        var all = strokes.SelectMany(stroke => stroke).ToList();
        if (all.Count == 0) return;
        int minX = all.Min(pt => pt.X), maxX = all.Max(pt => pt.X);
        int minY = all.Min(pt => pt.Y), maxY = all.Max(pt => pt.Y);
        float w = Math.Max(1, maxX - minX), h = Math.Max(1, maxY - minY);
        const int pad = 12;
        var scale = Math.Min(1f, Math.Min((target.Width - 2 * pad) / w, (target.Height - 2 * pad) / h));
        g.TranslateTransform(pad + (target.Width - 2 * pad - w * scale) / 2, pad + (target.Height - 2 * pad - h * scale) / 2);
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(-minX, -minY);
        DrawStrokes(g, strokes, styles);
    }
}
