using StudyNest.Models;
using StudyNest.Services;

namespace StudyNest.ModernUI;

internal sealed partial class ModernStudyNestForm
{
    private TrashKind currentTrashKind = TrashKind.Pages;
    private readonly ToolTip trashToolTip = new();

    private void ShowTrash() => ShowTrash(TrashKind.Pages);

    private void ShowTrash(TrashKind kind)
    {
        currentTrashKind = kind;
        SwapBody(BuildTrashScreen);
    }

    private void BuildTrashScreen()
    {
        currentView = ViewKind.Trash;
        UpdateNav();
        SetTitle("Trash");
        RefreshSide();
        layoutBody = null;
        body.AutoScroll = true;

        var width = Math.Max(240, body.ClientSize.Width - 20);
        var notebooks = service.GetTrashNotebooks().ToList();
        var pages = service.GetTrash().ToList();
        var pagesTab = new PillButton($"Pages ({pages.Count})", "", currentTrashKind == TrashKind.Pages ? PillStyle.Filled : PillStyle.Soft);
        var notebooksTab = new PillButton($"Notebooks ({notebooks.Count})", "", currentTrashKind == TrashKind.Notebooks ? PillStyle.Filled : PillStyle.Soft);
        pagesTab.Location = new Point(2, 8);
        notebooksTab.Location = new Point(pagesTab.Right + 8, 8);
        pagesTab.Click += (_, _) => ShowTrash(TrashKind.Pages);
        notebooksTab.Click += (_, _) => ShowTrash(TrashKind.Notebooks);
        body.Controls.AddRange([pagesTab, notebooksTab]);

        var y = 58;
        if (NotebookService.TrashDays > 0)
        {
            body.Controls.Add(new Label
            {
                Text = $"Items in Trash can be restored. They are erased for good after {NotebookService.TrashDays} days.",
                ForeColor = ModernTheme.Muted,
                BackColor = Color.Transparent,
                Font = ModernTheme.Ui(9),
                AutoSize = true,
                Location = new Point(4, y)
            });
            y += 30;
        }

        void AddTrashRow(string title, DateTime? deletedAt, string deleteAccessibleName, Action viewAction, Action restoreAction, Action deleteAction)
        {
            var timeLeft = NotebookService.TrashTimeLeft(deletedAt);
            var view = new PillButton("", Glyph.View, PillStyle.Soft) { AccessibleName = "View content" };
            var restore = new PillButton("", Glyph.Undo, PillStyle.Soft) { AccessibleName = "Restore" };
            var delete = new PillButton("", Glyph.Trash, PillStyle.Outline) { AccessibleName = deleteAccessibleName };
            trashToolTip.SetToolTip(view, "View content");
            trashToolTip.SetToolTip(restore, "Restore");
            trashToolTip.SetToolTip(delete, "Delete permanently");

            var stackedActions = width < 360;
            var row = new RoundedPanel
            {
                Fill = Color.White,
                BorderColor = ModernTheme.Line,
                Radius = 18,
                Location = new Point(0, y),
                Size = new Size(width, stackedActions ? 112 : 64),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var label = new Label
            {
                Text = timeLeft == "" ? title : $"{title}   \u00B7   {timeLeft}",
                Font = ModernTheme.Ui(11, FontStyle.Bold),
                ForeColor = ModernTheme.Ink,
                BackColor = Color.Transparent,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Location = new Point(24, 0),
                Size = new Size(stackedActions ? width - 48 : Math.Max(40, width - view.Width - restore.Width - delete.Width - 88), stackedActions ? 42 : 64),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            if (stackedActions)
            {
                view.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                restore.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                delete.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                view.Location = new Point(24, 60);
                restore.Location = new Point(view.Right + 8, 60);
                delete.Location = new Point(restore.Right + 8, 60);
            }
            else
            {
                view.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                restore.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                delete.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                var buttonLeft = width - 24 - view.Width - restore.Width - delete.Width - 16;
                view.Location = new Point(buttonLeft, 14);
                restore.Location = new Point(view.Right + 8, 14);
                delete.Location = new Point(restore.Right + 8, 14);
                label.Width = buttonLeft - 34;
            }
            row.Controls.Add(label);
            view.Click += (_, _) => viewAction();
            restore.Click += (_, _) => restoreAction();
            delete.Click += (_, _) => deleteAction();
            row.Controls.Add(view);
            row.Controls.Add(restore);
            row.Controls.Add(delete);
            body.Controls.Add(row);
            y += row.Height + 12;
        }

        if (currentTrashKind == TrashKind.Notebooks)
        {
            foreach (var notebook in notebooks)
            {
                var title = locks.IsLocked(notebook) ? "Locked notebook" : notebook.Name;
                AddTrashRow(title, notebook.DeletedAt, "Permanently delete notebook", () =>
                    ModernDialogs.ViewNotebookPages(this, notebook, title, page => locks.IsHidden(notebook, page)), () =>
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
                }, () =>
                {
                    if (!ModernDialogs.ConfirmDelete(this, "Delete notebook forever?", title,
                            "and all of its pages will be permanently erased.")) return;
                    service.PermanentlyDelete(notebook);
                    ShowTrash(TrashKind.Notebooks);
                });
            }
            if (notebooks.Count == 0) AddEmptyState("No deleted notebooks.", y);
        }
        else
        {
            foreach (var page in pages)
            {
                var owner = service.Notebooks.First(n => n.Pages.Contains(page));
                var title = locks.IsHidden(owner, page) ? "Locked page" : page.Title;
                AddTrashRow(title, page.DeletedAt, "Permanently delete page", () =>
                {
                    var content = locks.IsHidden(owner, page)
                        ? "This page or its notebook is locked. Its content is hidden."
                        : page.Content;
                    ModernDialogs.ViewContent(this, title, content);
                }, () =>
                {
                    service.Restore(page);
                    ShowTrash(TrashKind.Pages);
                }, () =>
                {
                    if (!ModernDialogs.ConfirmDelete(this, "Delete page forever?", title,
                            "will be permanently erased, including its drawings.")) return;
                    service.PermanentlyDelete(page);
                    ShowTrash(TrashKind.Pages);
                });
            }
            if (pages.Count == 0) AddEmptyState("No deleted pages.", y);
        }
    }
}
