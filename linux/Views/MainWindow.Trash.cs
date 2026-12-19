using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using StudyNest.Linux.Controls;
using StudyNest.Linux.Dialogs;
using StudyNest.Linux.Theme;
using StudyNest.ModernUI; // TrashKind (shared with the Windows version)
using StudyNest.Models;
using StudyNest.Services;

namespace StudyNest.Linux.Views;

/// <summary>The Trash screen: deleted pages and notebooks that can be viewed, restored or erased for good.</summary>
internal sealed partial class MainWindow
{
    private TrashKind currentTrashKind = TrashKind.Pages;

    private void ShowTrash() => ShowTrash(TrashKind.Pages);

    private void ShowTrash(TrashKind kind)
    {
        currentTrashKind = kind;
        SwapBody(BuildTrashScreen);
    }

    private Control BuildTrashScreen()
    {
        currentView = ViewKind.Trash;
        UpdateNav();
        SetTitle("Trash");
        RefreshSide();

        var notebooks = service.GetTrashNotebooks().ToList();
        var pages = service.GetTrash().ToList();

        var stack = new StackPanel { Spacing = 12, Margin = new Thickness(0, 6, 12, 12) };

        // ---- tabs: Pages | Notebooks
        var pagesTab = new PillButton($"Pages ({pages.Count})", null,
            currentTrashKind == TrashKind.Pages ? PillStyle.Filled : PillStyle.Soft, 38);
        var notebooksTab = new PillButton($"Notebooks ({notebooks.Count})", null,
            currentTrashKind == TrashKind.Notebooks ? PillStyle.Filled : PillStyle.Soft, 38);
        pagesTab.Click += (_, _) => ShowTrash(TrashKind.Pages);
        notebooksTab.Click += (_, _) => ShowTrash(TrashKind.Notebooks);

        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        tabs.Children.Add(pagesTab);
        tabs.Children.Add(notebooksTab);
        stack.Children.Add(tabs);

        stack.Children.Add(Ui.Label(
            $"Items in Trash can be restored. They are erased for good after {NotebookService.TrashDays} days.",
            12, false, Palette.Muted));

        // One row of the list: title + time left, and the View / Restore / Delete buttons.
        void AddTrashRow(string title, DateTime? deletedAt, Func<Task> viewAction, Action restoreAction, Func<Task> deleteAction)
        {
            var timeLeft = NotebookService.TrashTimeLeft(deletedAt);

            var view = new PillButton("", Icons.View, PillStyle.Soft, 38);
            var restore = new PillButton("", Icons.Undo, PillStyle.Soft, 38);
            var delete = new PillButton("", Icons.Trash, PillStyle.Outline, 38);
            ToolTip.SetTip(view, "View content");
            ToolTip.SetTip(restore, "Restore");
            ToolTip.SetTip(delete, "Delete permanently");

            view.Click += async (_, _) => await viewAction();
            restore.Click += (_, _) => restoreAction();
            delete.Click += async (_, _) => await deleteAction();

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center
            };
            buttons.Children.Add(view);
            buttons.Children.Add(restore);
            buttons.Children.Add(delete);
            Grid.SetColumn(buttons, 1);

            var label = Ui.Label(timeLeft == "" ? title : $"{title}   ·   {timeLeft}", 15, true);
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.Margin = new Thickness(0, 0, 16, 0);

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            grid.Children.Add(label);
            grid.Children.Add(buttons);

            stack.Children.Add(new Border
            {
                Background = Palette.White,
                BorderBrush = Palette.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18),
                Height = 64,
                Padding = new Thickness(24, 0),
                Child = grid
            });
        }

        if (currentTrashKind == TrashKind.Notebooks)
        {
            foreach (var notebook in notebooks)
            {
                var title = locks.IsLocked(notebook) ? "Locked notebook" : notebook.Name;
                AddTrashRow(
                    title,
                    notebook.DeletedAt,
                    () => AppDialogs.ViewNotebookPagesAsync(this, notebook, title, page => locks.IsHidden(notebook, page)),
                    () =>
                    {
                        var selectRestoredNotebook = selectedNotebook.Deleted;
                        service.Restore(notebook);
                        if (selectRestoredNotebook)
                        {
                            selectedNotebook = notebook;
                            selectedPage = service.GetFirstActivePage(notebook);
                        }
                        RefreshNotebooks();
                        ShowTrash(TrashKind.Notebooks);
                    },
                    async () =>
                    {
                        if (!await AppDialogs.ConfirmDeleteAsync(this, "Delete notebook forever?", title,
                                "and all of its pages will be permanently erased.")) return;
                        service.PermanentlyDelete(notebook);
                        ShowTrash(TrashKind.Notebooks);
                    });
            }
            if (notebooks.Count == 0) stack.Children.Add(Ui.EmptyState("No deleted notebooks."));
        }
        else
        {
            foreach (var page in pages)
            {
                var owner = service.Notebooks.First(n => n.Pages.Contains(page));
                var title = locks.IsHidden(owner, page) ? "Locked page" : page.Title;
                AddTrashRow(
                    title,
                    page.DeletedAt,
                    () =>
                    {
                        var content = locks.IsHidden(owner, page)
                            ? "This page or its notebook is locked. Its content is hidden."
                            : page.Content;
                        return AppDialogs.ViewContentAsync(this, title, content);
                    },
                    () =>
                    {
                        service.Restore(page);
                        ShowTrash(TrashKind.Pages);
                    },
                    async () =>
                    {
                        if (!await AppDialogs.ConfirmDeleteAsync(this, "Delete page forever?", title,
                                "will be permanently erased, including its drawings.")) return;
                        service.PermanentlyDelete(page);
                        ShowTrash(TrashKind.Pages);
                    });
            }
            if (pages.Count == 0) stack.Children.Add(Ui.EmptyState("No deleted pages."));
        }

        return new ScrollViewer { Content = stack };
    }
}
