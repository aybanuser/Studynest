using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using StudyNest.Linux.Controls;
using StudyNest.Linux.Theme;
using StudyNest.Models;
using StudyNest.Services;

namespace StudyNest.Linux.Dialogs;

/// <summary>
/// The small popups (ask for a name, ask for a password, confirm a delete, view text).
/// Pure UI: they only collect input. Methods that ask for text return null when the user cancels.
/// </summary>
internal static class AppDialogs
{
    /// <summary>A "type a name" popup (new notebook, new reminder).</summary>
    public static async Task<string?> PromptAsync(Window owner, string title, string message, string defaultValue, string okText)
    {
        var dialog = new DialogWindow(title, 420, message);
        var box = DialogWindow.InputBox(defaultValue);
        var ok = new PillButton(okText, null, PillStyle.Filled);
        var cancel = new PillButton("Cancel", null, PillStyle.Soft);

        void Submit() => dialog.Close(box.Text);
        ok.Click += (_, _) => Submit();
        cancel.Click += (_, _) => dialog.Close(null);
        dialog.EnterAction = Submit;
        dialog.Opened += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };

        dialog.Body.Children.Add(box);
        dialog.Body.Children.Add(DialogWindow.ButtonRow(cancel, ok));
        return await dialog.ShowDialog<string?>(owner);
    }

    /// <summary>Asks for an existing password (one hidden box). Used by "Remove lock".</summary>
    public static async Task<string?> AskPasswordAsync(Window owner, string title, string message)
    {
        var dialog = new DialogWindow(title, 420, message);
        var box = DialogWindow.InputBox(password: true, placeholder: "Password");
        var ok = new PillButton("OK", null, PillStyle.Filled);
        var cancel = new PillButton("Cancel", null, PillStyle.Soft);

        void Submit() => dialog.Close(box.Text);
        ok.Click += (_, _) => Submit();
        cancel.Click += (_, _) => dialog.Close(null);
        dialog.EnterAction = Submit;
        dialog.Opened += (_, _) => box.Focus();

        dialog.Body.Children.Add(box);
        dialog.Body.Children.Add(DialogWindow.ButtonRow(cancel, ok));
        return await dialog.ShowDialog<string?>(owner);
    }

    /// <summary>Asks for a NEW password twice (it must match and be long enough).</summary>
    public static async Task<string?> AskNewPasswordAsync(Window owner, string title)
    {
        var dialog = new DialogWindow(title, 420,
            $"Choose a password ({LockService.MinPasswordLength} or more characters). It cannot be recovered if you forget it.");
        var first = DialogWindow.InputBox(password: true, placeholder: "Password");
        var second = DialogWindow.InputBox(password: true, placeholder: "Repeat password");
        var error = Ui.Label("", 13, false, Palette.Danger);
        var ok = new PillButton("Set password", null, PillStyle.Filled);
        var cancel = new PillButton("Cancel", null, PillStyle.Soft);

        void Submit()
        {
            var password = first.Text ?? "";
            if (password.Length < LockService.MinPasswordLength)
            {
                error.Text = $"Use at least {LockService.MinPasswordLength} characters.";
                first.Focus();
                return;
            }
            if (password != (second.Text ?? ""))
            {
                error.Text = "The two passwords are not the same.";
                second.Focus();
                return;
            }
            dialog.Close(password);
        }

        ok.Click += (_, _) => Submit();
        cancel.Click += (_, _) => dialog.Close(null);
        dialog.EnterAction = Submit;
        dialog.Opened += (_, _) => first.Focus();

        dialog.Body.Children.Add(first);
        dialog.Body.Children.Add(second);
        dialog.Body.Children.Add(error);
        dialog.Body.Children.Add(DialogWindow.ButtonRow(cancel, ok));
        return await dialog.ShowDialog<string?>(owner);
    }

    /// <summary>"Delete forever?" popup. Returns true only if the user confirms.</summary>
    public static async Task<bool> ConfirmDeleteAsync(Window owner, string title, string itemName, string details)
    {
        var dialog = new DialogWindow(title, 440, $"“{itemName}” {details}");
        var delete = new PillButton("Delete forever", Icons.Trash, PillStyle.Danger);
        var cancel = new PillButton("Cancel", null, PillStyle.Soft);

        delete.Click += (_, _) => dialog.Close(true);
        cancel.Click += (_, _) => dialog.Close(false);

        dialog.Body.Children.Add(DialogWindow.ButtonRow(cancel, delete));
        return await dialog.ShowDialog<bool>(owner);
    }

    /// <summary>A read-only preview of some text.</summary>
    public static async Task ViewContentAsync(Window owner, string title, string content)
    {
        var dialog = new DialogWindow(title, 460, "This is a read-only preview.");
        var preview = new TextBox
        {
            Text = content,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 288
        };
        var close = new PillButton("Close", null, PillStyle.Filled);
        close.Click += (_, _) => dialog.Close();

        dialog.Body.Children.Add(preview);
        dialog.Body.Children.Add(DialogWindow.ButtonRow(close));
        await dialog.ShowDialog(owner);
    }

    /// <summary>Lists the pages of a notebook (used for notebooks in Trash). Click a page to read it.</summary>
    public static async Task ViewNotebookPagesAsync(Window owner, Notebook notebook, string title, Func<PageNote, bool> isHidden)
    {
        var dialog = new DialogWindow(title, 460, "Select a page to view it in a separate window.");
        var list = new StackPanel { Spacing = 8 };

        var pages = notebook.Pages.ToList();
        if (pages.Count == 0)
            list.Children.Add(Ui.Label("This notebook has no pages.", 13, false, Palette.Muted));

        var index = 0;
        foreach (var page in pages)
        {
            var hidden = isHidden(page);
            var pageTitle = hidden ? "Locked page" : page.Title;
            var content = hidden ? "This page or its notebook is locked. Its content is hidden." : page.Content;
            var letter = string.IsNullOrWhiteSpace(pageTitle) ? "•" : char.ToUpperInvariant(pageTitle.Trim()[0]).ToString();

            var row = new ListRow(letter, pageTitle, hidden ? "Content hidden" : "", index++);
            row.Click += async (_, _) => await ViewContentAsync(dialog, pageTitle, content);
            list.Children.Add(row);
        }

        var close = new PillButton("Close", null, PillStyle.Filled);
        close.Click += (_, _) => dialog.Close();

        dialog.Body.Children.Add(new ScrollViewer { MaxHeight = 320, Content = list });
        dialog.Body.Children.Add(DialogWindow.ButtonRow(close));
        await dialog.ShowDialog(owner);
    }

    /// <summary>A plain message with an OK button.</summary>
    public static async Task MessageAsync(Window owner, string title, string message)
    {
        var dialog = new DialogWindow(title, 420, message);
        var ok = new PillButton("OK", null, PillStyle.Filled);
        ok.Click += (_, _) => dialog.Close();
        dialog.EnterAction = () => dialog.Close();

        dialog.Body.Children.Add(DialogWindow.ButtonRow(ok));
        await dialog.ShowDialog(owner);
    }
}
