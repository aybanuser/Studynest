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

    public string Name { get; }
    public string Initials { get; }

     /// <summary>The notebook's row number in the database. 0 means "not saved yet".</summary>
    public long Id { get; set; }
    public List<PageNote> Pages { get; } = [];
    public bool Deleted { get; set; }
    /// <summary>Password data for this notebook. Locking a notebook hides all of its pages.</summary>
    public LockInfo Lock { get; } = new();
}