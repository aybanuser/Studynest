using StudyNest.Models;

namespace StudyNest.Services;

/// <summary>
/// All the app's rules and data in one place. It never touches a window or a control,
/// so it can be tested from a plain console project.
/// It loads the notebooks from the database when it is created, and saves them when Save() is called.
/// </summary>
public sealed class NotebookService
{
    private readonly NotebookRepository repository = new();
    private readonly TrashService trash;

    /// <summary>
    /// How long items stay in Trash before they are erased for good (like Google Drive and Windows' Recycle Bin).
    /// Until then the user can restore them. Set it to 0 to keep Trash forever.
    /// </summary>
    public static readonly int TrashDays = TrashService.TrashDays;

    /// <summary>All notebooks (including the ones in Trash), loaded from the database.</summary>
    public List<Notebook> Notebooks { get; }

    /// <summary>
    /// Raised whenever this service changes the notes (new notebook, new page, trash, restore, delete).
    /// The window listens to it and schedules a save. This way the service doesn't need to know about the window.
    /// </summary>
    public event Action? Changed;
    internal void RaiseChanged() => Changed?.Invoke();

    public NotebookService()
    {
        Database.CreateTables(); // safe to call every time: it only creates what is missing
        Notebooks = repository.LoadAll();
        trash = new TrashService(this);
        var changed = trash.PurgeOldTrash(); // erase what has been in Trash longer than TrashDays

        // Pages written with the old toolbar contain symbols like **bold** or ==highlight==.
        // Turn them into real formatting once; after the save below they are gone for good.
        foreach (var page in Notebooks.SelectMany(n => n.Pages))
            if (OldMarkupConverter.Convert(page)) changed = true;

        // Very first start (or everything was erased): add the sample notebooks.
        if (Notebooks.Count == 0)
        {
            Notebooks.AddRange(CreateSampleNotebooks());
            changed = true;
        }
        if (changed) Save();
    }

    /// <summary>Text like "27 days left" for the Trash screen.</summary>
    public static string TrashTimeLeft(DateTime? deletedAt) => TrashService.TrashTimeLeft(deletedAt);

    /// <summary>Writes all notebooks to the database.</summary>
    public void Save() => repository.SaveAll(Notebooks);

    /// <summary>The first two letters of a name, in capitals ("Physics" becomes "PH").</summary>
    public static string MakeInitials(string name) => name[..Math.Min(2, name.Length)].ToUpperInvariant();

    /// <summary>Notebooks that are NOT in Trash.</summary>
    public IEnumerable<Notebook> GetActiveNotebooks() => Notebooks.Where(n => !n.Deleted);

    public Notebook AddNotebook(string name)
    {
        var notebook = new Notebook(name, MakeInitials(name), new PageNote("First page", "Start writing your notes here."));
        Notebooks.Add(notebook);
        Changed?.Invoke(); // "?." means: only call it if someone is listening
        return notebook;
    }

    public PageNote AddPage(Notebook notebook)
    {
        var page = new PageNote("Untitled page", "Start writing your notes here.");
        notebook.Pages.Add(page);
        Changed?.Invoke();
        return page;
    }

    public void RenameNotebook(Notebook notebook, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var newName = name.Trim();
        if (notebook.Name == newName) return;

        notebook.Name = newName;
        notebook.Initials = MakeInitials(newName);
        Changed?.Invoke();
    }

    public void RenamePage(PageNote page, string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        var newTitle = title.Trim();
        if (page.Title == newTitle) return;

        page.Title = newTitle;
        page.UpdatedAt = DateTime.Now;
        Changed?.Invoke();
    }

    /// <summary>First page that is not in Trash. Creates a new page if there is none.</summary>
    public PageNote GetFirstActivePage(Notebook notebook)
    {
        return notebook.Pages.FirstOrDefault(p => !p.Deleted) ?? AddPage(notebook);
    }

    // ---------------------------------------------------------------- Trash
    // Every method here calls Changed, so the window auto-saves the change.

    public void MoveToTrash(PageNote page)
    {
        trash.MoveToTrash(page);
    }

    public void MoveToTrash(Notebook notebook)
    {
        trash.MoveToTrash(notebook);
    }

    public void Restore(PageNote page)
    {
        trash.Restore(page);
    }

    public void Restore(Notebook notebook)
    {
        trash.Restore(notebook);
    }

    /// <summary>Removes a page for good. The next save removes it from the database too.</summary>
    public void PermanentlyDelete(PageNote page)
    {
        trash.PermanentlyDelete(page);
    }

    /// <summary>Removes a notebook and all its pages for good.</summary>
    public void PermanentlyDelete(Notebook notebook)
    {
        trash.PermanentlyDelete(notebook);
    }

    /// <summary>Notebooks that are in Trash.</summary>
    public IEnumerable<Notebook> GetTrashNotebooks() => trash.GetTrashNotebooks();

    /// <summary>
    /// Pages in Trash. Pages of a trashed notebook are left out:
    /// they show up when you open that notebook from the Notebooks trash tab.
    /// </summary>
    public IEnumerable<PageNote> GetTrash() => trash.GetTrashPages();

    public IEnumerable<PageNote> GetHighlightedPages(Notebook notebook)
    {
        return notebook.Pages.Where(p => !p.Deleted && p.HasHighlights);
    }

    /// <summary>
    /// Finds the first page (not in Trash) whose title or text contains the query.
    /// Pages for which isHidden returns true (locked pages) are skipped.
    /// </summary>
    public SearchResult? FindFirstMatch(string query, Func<Notebook, PageNote, bool>? isHidden = null)
    {
        foreach (var notebook in GetActiveNotebooks())
        {
            var page = notebook.Pages.FirstOrDefault(p => !p.Deleted &&
                // Skip locked pages (isHidden is null when no lock check is given, so nothing is skipped).
                !(isHidden?.Invoke(notebook, p) ?? false) &&
                (p.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 p.Content.Contains(query, StringComparison.OrdinalIgnoreCase)));
            if (page is not null) return new SearchResult(notebook, page);
        }
        return null;
    }

    /// <summary>The notebooks a brand-new user starts with.</summary>
    private static List<Notebook> CreateSampleNotebooks() =>
    [
        new("Computer Science", "CS", new("Binary Search Trees", "Review traversal, balancing, and common operations.")),
        new("Data Structures", "DS", new("Stacks & Queues", "LIFO and FIFO structures with practical examples.")),
        new("Software Design", "SD", new("OOP Principles", "Encapsulation, abstraction, inheritance, and polymorphism."))
    ];
}