namespace StudyNest.Models;

/// <summary>One note page: a title, the typed text, and its drawings.</summary>
public sealed class PageNote(string title, string content) : ILockable
{
    /// <summary>The most drawings one page can hold.</summary>
    public const int MaxDrawings = 3;

    public string Title { get; } = title;
    public string Content { get; set; } = content;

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

    // Temporary: highlights are still "==text==" symbols inside the text.
    // These two go away when we replace them with real Mark objects.
    public bool HasHighlights => Content.Contains("==");
    public string StudyText => Content.Replace("==", "");
}