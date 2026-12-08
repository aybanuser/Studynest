using StudyNest.Models;

namespace StudyNest.Services;

/// <summary>
/// All the app's rules and data in one place. It never touches a window or a control,
/// so it can be tested from a plain console project.
/// It loads the notebooks from the database when it is created, and saves them when Save() is called.
/// </summary>
public sealed class NotebookService
{
    // Sample data (will be replaced by the database later).
    public List<Notebook> Notebooks { get; } =
    [
        new("Computer Science", "CS", new("Binary Search Trees", "Review traversal, balancing, and common operations.")),
        new("Data Structures", "DS", new("Stacks & Queues", "LIFO and FIFO structures with practical examples.")),
        new("Software Design", "SD", new("OOP Principles", "Encapsulation, abstraction, inheritance, and polymorphism."))
    ];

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

    public void MoveToTrash(PageNote page) => page.Deleted = true;

    public void MoveToTrash(Notebook notebook) => notebook.Deleted = true;

    public void Restore(PageNote page) => page.Deleted = false;

    public void Restore(Notebook notebook) => notebook.Deleted = false;

    public void PermanentlyDelete(PageNote page)
    {
        var notebook = Notebooks.First(n => n.Pages.Contains(page));
        notebook.Pages.Remove(page);
    }

    public void PermanentlyDelete(Notebook notebook) => Notebooks.Remove(notebook);

    public IEnumerable<Notebook> GetTrashNotebooks() => Notebooks.Where(n => n.Deleted);

    public IEnumerable<PageNote> GetTrash()
    {
        return Notebooks.Where(n => !n.Deleted).SelectMany(n => n.Pages).Where(p => p.Deleted);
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

    internal static string MakeInitials(string name)
    {
        throw new NotImplementedException();
    }
}