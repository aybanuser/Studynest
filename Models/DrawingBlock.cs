namespace StudyNest.Models;

/// <summary>
/// One drawing on a page: its pen lines, where it sits, and how big it is.
/// It lives in Models (not ModernUI) because it is DATA that gets saved to the database,
/// not something that draws on the screen.
/// </summary>
public sealed class DrawingBlock
{
    /// <summary>The drawing's row number in the database. 0 means "not saved yet".</summary>
    public long Id { get; set; }

    /// <summary>Each inner list is one stroke (one mouse press to release).</summary>
    public List<List<Point>> Strokes { get; set; } = [];

    /// <summary>Style for each stroke, in the same order as <see cref="Strokes"/>.</summary>
    public List<DrawingStrokeStyle> StrokeStyles { get; set; } = [];

    /// <summary>Position on the page. (-1, -1) means "not placed yet".</summary>
    public Point Location { get; set; } = new(-1, -1);

    /// <summary>Width and height of the drawing area.</summary>
    public Size Size { get; set; } = new(300, 220);

}