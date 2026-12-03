using System.Runtime.CompilerServices;
using StudyNest.Models;

namespace StudyNest.ModernUI;

/// <summary>One drawing on a page: its lines, where it sits on the notepad and how big it is.</summary>
internal sealed class DrawingBlock
{
    public List<List<Point>> Strokes { get; set; } = new();

    /// <summary>Position inside the notepad card. (-1, -1) means "not placed yet".</summary>
    public Point Location { get; set; } = new(-1, -1);

    public Size Size { get; set; } = new(300, 220);
}

/// <summary>
/// Keeps each page's drawings (at most MaxPerPage) while the app is running.
/// The FIRST drawing is also stored in PageNote.Strokes, so the old single-drawing field stays in sync.
/// </summary>
internal static class DrawingStore
{
    public const int MaxPerPage = 3;

    private static readonly ConditionalWeakTable<PageNote, List<DrawingBlock>> Pages = new();

    /// <summary>The drawings of a page. A drawing saved the old way (PageNote.Strokes) becomes the first one.</summary>
    public static List<DrawingBlock> Get(PageNote page)
    {
        if (Pages.TryGetValue(page, out var blocks)) return blocks;
        blocks = new List<DrawingBlock>();
        if (page.Strokes.Count > 0) blocks.Add(new DrawingBlock { Strokes = page.Strokes });
        Pages.Add(page, blocks);
        return blocks;
    }

    /// <summary>Call after adding or removing a drawing so PageNote.Strokes always matches the first one.</summary>
    public static void Sync(PageNote page, List<DrawingBlock> blocks) =>
        page.Strokes = blocks.Count > 0 ? blocks[0].Strokes : new List<List<Point>>();
}
