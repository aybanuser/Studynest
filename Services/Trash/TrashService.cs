using StudyNest.Models;

namespace StudyNest.Services;

/// <summary>All Trash rules: move, restore, purge and permanently delete items.</summary>
public sealed class TrashService
{
    public const int TrashDays = 30;

    private readonly NotebookService service;

    public TrashService(NotebookService service)
    {
        this.service = service;
    }

    public bool PurgeOldTrash()
    {
        var now = DateTime.Now;
        var cutoff = now.AddDays(-TrashDays);

        var removed = service.Notebooks.RemoveAll(n =>
            n.DeletedAt is { } deletedAt && deletedAt < cutoff);
        foreach (var notebook in service.Notebooks)
        {
            removed += notebook.Pages.RemoveAll(p =>
                p.DeletedAt is { } deletedAt && deletedAt < cutoff);
        }
        return removed > 0;
    }

    public static string TrashTimeLeft(DateTime? deletedAt)
    {
        if (deletedAt is null) return "";
        var elapsed = DateTime.Now - deletedAt.Value;
        var daysLeft = elapsed.TotalDays < 0
            ? TrashDays
            : TrashDays - (int)elapsed.TotalDays;
        return daysLeft <= 1 ? "erased tomorrow" : $"{daysLeft} days left";
    }

    public void MoveToTrash(PageNote page)
    {
        page.DeletedAt ??= DateTime.Now;
        service.RaiseChanged();
    }

    public void MoveToTrash(Notebook notebook)
    {
        notebook.DeletedAt ??= DateTime.Now;
        service.RaiseChanged();
    }

    public void Restore(PageNote page)
    {
        page.DeletedAt = null;
        service.RaiseChanged();
    }

    public void Restore(Notebook notebook)
    {
        notebook.DeletedAt = null;
        service.RaiseChanged();
    }

    public void PermanentlyDelete(PageNote page)
    {
        var notebook = service.Notebooks.FirstOrDefault(n => n.Pages.Contains(page));
        if (notebook is null) return;
        notebook.Pages.Remove(page);
        service.RaiseChanged();
    }

    public void PermanentlyDelete(Notebook notebook)
    {
        service.Notebooks.Remove(notebook);
        service.RaiseChanged();
    }

    public IEnumerable<Notebook> GetTrashNotebooks() =>
        service.Notebooks.Where(n => n.Deleted);

    public IEnumerable<PageNote> GetTrashPages() =>
        service.GetActiveNotebooks().SelectMany(n => n.Pages).Where(p => p.Deleted);
}
