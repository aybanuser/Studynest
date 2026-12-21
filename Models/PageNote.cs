namespace StudyNest.Models;

/// <summary>One note page: a title, the typed text, its formatting (Marks) and its drawings.</summary>
public sealed class PageNote(string title, string content) : ILockable
{
    /// <summary>The most drawings one page can hold.</summary>
    public const int MaxDrawings = 3;

    public string Title { get; internal set; } = title;

    /// <summary>The page text, as PLAIN text. Bold, italic, underline and highlights are stored in Marks.</summary>
    public string Content { get; set; } = content;

    /// <summary>The formatting on this page (which characters are bold, highlighted, ...).</summary>
    public List<Mark> Marks { get; } = [];

    /// <summary>When the page was moved to Trash. null = not in Trash.</summary>
    public DateTime? DeletedAt { get; set; }

    /// <summary>True while the page is in Trash. It is only HIDDEN, not erased, so it can be restored.</summary>
    public bool Deleted => DeletedAt is not null;

    /// <summary>The page's row number in the database. 0 means "not saved yet".</summary>
    public long Id { get; set; }

    /// <summary>When the page was last changed. Saved to the database, shown later on page cards.</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    /// <summary>Password data for this page. Empty until the user sets a password.</summary>
    public LockInfo Lock { get; } = new();

    /// <summary>The drawings on this page (at most MaxDrawings), in the order they were added.</summary>
    public List<DrawingBlock> Drawings { get; } = [];

    public string Preview => Content.Length > 38 ? Content[..38] + "..." : Content;

    /// <summary>Does this page have at least one highlighted passage? (Used by the Study List.)</summary>
    public bool HasHighlights => GetHighlightedPassages().Count > 0;

    /// <summary>
    /// The highlighted pieces of text, in the order they appear on the page.
    /// Highlights that touch or overlap are joined into one passage.
    /// </summary>
    public List<string> GetHighlightedPassages()
    {
        var passages = new List<string>();
        var start = -1;
        var end = -1;
        foreach (var mark in Marks.Where(m => m.Type == MarkType.Highlight).OrderBy(m => m.Start))
        {
            if (start >= 0 && mark.Start <= end)
            {
                end = Math.Max(end, mark.End); // touches the current passage: make it longer
                continue;
            }
            AddPassage(start, end);
            start = mark.Start;
            end = mark.End;
        }
        AddPassage(start, end);
        return passages;

        // Cuts the passage out of the text (never past the end of the text, in case the text just got shorter).
        void AddPassage(int from, int to)
        {
            from = Math.Max(0, from);
            to = Math.Min(to, Content.Length);
            if (to <= from) return;
            var text = Content[from..to].Trim();
            if (text.Length > 0) passages.Add(text);
        }
    }

    /// <summary>All highlighted passages in one line, e.g. for the small preview in the right panel.</summary>
    public string HighlightedText => string.Join("  \u00B7  ", GetHighlightedPassages());
}