namespace StudyNest.Models;

/// <summary>A subject notebook that holds a list of pages.</summary>
public sealed class Notebook : ILockable
{
    public Notebook(string name, string initials, PageNote firstPage)
    {
        Name = name;
        Initials = initials;
        Pages.Add(firstPage);
    }

    public string Name { get; internal set; }
    public string Initials { get; internal set; }

     /// <summary>The notebook's row number in the database. 0 means "not saved yet".</summary>
    public long Id { get; set; }
    public List<PageNote> Pages { get; } = [];

    /// <summary>When the notebook was moved to Trash. null = not in Trash.</summary>
    public DateTime? DeletedAt { get; set; }

    /// <summary>True while the notebook is in Trash. It is only HIDDEN, not erased, so it can be restored.</summary>
    public bool Deleted => DeletedAt is not null;

    /// <summary>Password data for this notebook. Locking a notebook hides all of its pages.</summary>
    public LockInfo Lock { get; } = new();
}