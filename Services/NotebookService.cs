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

    /// <summary>All notebooks (including the ones in Trash), loaded from the database.</summary>
    public List<Notebook> Notebooks { get; }

    /// <summary>
    /// Raised whenever this service changes the notes (new notebook, new page, trash, restore, delete).
    /// The window listens to it and schedules a save. This way the service doesn't need to know about the window.
    /// </summary>
    public event Action? Changed;

    public NotebookService()
    {
        Database.CreateTables(); // safe to call every time: it only creates what is missing
        Notebooks = repository.LoadAll();

        // Very first start: the database is empty, so add the sample notebooks and save them.
        if (Notebooks.Count == 0)
        {
            Notebooks.AddRange(CreateSampleNotebooks());
            Save();
        }
    }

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

    /// <summary>First page that is not in Trash. Creates a new page if there is none.</summary>
    public PageNote GetFirstActivePage(Notebook notebook)
    {
        return notebook.Pages.FirstOrDefault(p => !p.Deleted) ?? AddPage(notebook);
    }

    // ---------------------------------------------------------------- Trash
    // Every method here calls Changed, so the window auto-saves the change.

    public void MoveToTrash(PageNote page)
    {
        page.Deleted = true;
        Changed?.Invoke();
    }

    public void MoveToTrash(Notebook notebook)
    {
        notebook.Deleted = true;
        Changed?.Invoke();
    }

    public void Restore(PageNote page)
    {
        page.Deleted = false;
        Changed?.Invoke();
    }

    public void Restore(Notebook notebook)
    {
        notebook.Deleted = false;
        Changed?.Invoke();
    }

    /// <summary>Removes a page for good. The next save removes it from the database too.</summary>
    public void PermanentlyDelete(PageNote page)
    {
        var notebook = Notebooks.FirstOrDefault(n => n.Pages.Contains(page));
        if (notebook is null) return; // already gone (e.g. its notebook was deleted first)
        notebook.Pages.Remove(page);
        Changed?.Invoke();
    }

    /// <summary>Removes a notebook and all its pages for good.</summary>
    public void PermanentlyDelete(Notebook notebook)
    {
        Notebooks.Remove(notebook);
        Changed?.Invoke();
    }

    /// <summary>Notebooks that are in Trash.</summary>
    public IEnumerable<Notebook> GetTrashNotebooks() => Notebooks.Where(n => n.Deleted);

    /// <summary>
    /// Pages in Trash. Pages of a trashed notebook are left out:
    /// they show up when you open that notebook from the Notebooks trash tab.
    /// </summary>
    public IEnumerable<PageNote> GetTrash()
    {
        return GetActiveNotebooks().SelectMany(n => n.Pages).Where(p => p.Deleted);
    }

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