using StudyNest.Services;
using StudyNest.Models;

namespace StudyNest.ModernUI;

/// <summary>
/// Restyled versions of PromptDialog and PasswordDialog. Pure UI: they only collect text.
/// Every method returns null if the user cancels.
/// </summary>
internal static class ModernDialogs
{
    private const int Pad = 28;
    private const int ContentWidth = 364;

    /// <summary>A "type a name" popup (used for new notebooks).</summary>
    public static string? Prompt(IWin32Window owner, string title, string message, string defaultValue, string okText) =>
        AskText(owner, title, message, defaultValue, okText, password: false);

    /// <summary>Asks for an existing password (one masked box). Used by "Remove lock".</summary>
    public static string? AskPassword(IWin32Window owner, string title, string message) =>
        AskText(owner, title, message, "", "OK", password: true);

    public static void ViewContent(IWin32Window owner, string title, string content)
    {
        using var dialog = Create(title, 460);
        AddHeader(dialog, title, "This is a read-only preview.");

        var preview = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle,
            Font = ModernTheme.Ui(10),
            ForeColor = ModernTheme.Ink,
            BackColor = Color.White,
            Location = new Point(Pad, 98),
            Size = new Size(ContentWidth, 288),
            Text = content
        };
        var close = new PillButton("Close", "", PillStyle.Filled)
        {
            AutoFit = false,
            Size = new Size(104, 38),
            Location = new Point(dialog.ClientSize.Width - Pad - 104, dialog.ClientSize.Height - 58)
        };
        dialog.Controls.Add(preview);
        close.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        WireKeys(dialog, close);
        dialog.Shown += (_, _) => preview.Focus();
        dialog.ShowDialog(owner);
    }

    public static void ViewNotebookPages(IWin32Window owner, Notebook notebook, string title, Func<PageNote, bool> isHidden)
    {
        using var dialog = Create(title, 460);
        AddHeader(dialog, title, "Select a page to view it in a separate window.");

        var list = new FlowLayoutPanel
        {
            AutoScroll = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Location = new Point(Pad, 98),
            Size = new Size(ContentWidth, 288),
            BackColor = Color.White
        };
        dialog.Controls.Add(list);

        if (notebook.Pages.Count == 0)
        {
            list.Controls.Add(new Label
            {
                Text = "This notebook has no pages.",
                Font = ModernTheme.Ui(10),
                ForeColor = ModernTheme.Muted,
                AutoSize = true,
                Margin = new Padding(4, 8, 4, 8)
            });
        }
        else
        {
            foreach (var page in notebook.Pages)
            {
                var hidden = isHidden(page);
                var pageTitle = hidden ? "Locked page" : page.Title;
                var openPage = new PillButton(pageTitle, Glyph.View, PillStyle.Soft)
                {
                    Width = ContentWidth - 24,
                    Height = 42,
                    AutoFit = false,
                    Margin = new Padding(2, 2, 2, 6),
                    AccessibleName = $"View {pageTitle}"
                };
                openPage.Click += (_, _) => ViewContent(owner, pageTitle,
                    hidden ? "This page or its notebook is locked. Its content is hidden." : page.Content);
                list.Controls.Add(openPage);
            }
        }

        var close = new PillButton("Close", "", PillStyle.Filled)
        {
            AutoFit = false,
            Size = new Size(104, 38),
            Location = new Point(dialog.ClientSize.Width - Pad - 104, dialog.ClientSize.Height - 58)
        };
        close.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        WireKeys(dialog, close);
        dialog.Controls.Add(close);
        dialog.ShowDialog(owner);
    }

    /// <summary>
    /// "Delete forever?" confirmation, styled like the rest of the app. Returns true only if the user clicks the red button.
    /// HCI choices:
    ///   - the buttons say what they DO ("Delete forever" / "Cancel"), so nobody clicks "Yes" without reading,
    ///   - the dangerous button is red, the safe one is a plain outline,
    ///   - Cancel has the keyboard focus, so pressing Enter or Esc by reflex keeps the data.
    /// </summary>
    public static bool ConfirmDelete(IWin32Window owner, string title, string itemName, string details)
    {
        using var dialog = Create(title, 228);

        // Header: the question, then what will be lost (with the item's name, so the user knows exactly what).
        dialog.Controls.Add(new Label { Text = title, Font = ModernTheme.Ui(16, FontStyle.Bold), ForeColor = ModernTheme.Ink, Location = new Point(Pad, 20), AutoSize = true });
        // Very long names are shortened by hand, so the sentence stays short.
        var shownName = itemName.Length > 40 ? itemName[..40] + "\u2026" : itemName; // \u2026 = "…"
        var message = new Label
        {
            Text = $"\u201C{shownName}\u201D {details}", // \u201C and \u201D are curly quotes: “name”
            Font = ModernTheme.Ui(10),
            ForeColor = ModernTheme.Ink,
            Location = new Point(Pad + 2, 64),
            // AutoSize + MaximumSize = wrap at ContentWidth and grow as tall as the text needs.
            // (A fixed height cuts off the last line when Windows display scaling makes text bigger,
            // and AutoEllipsis would stop the text from wrapping at all.)
            AutoSize = true,
            MaximumSize = new Size(ContentWidth, 0)
        };
        var warning = new Label
        {
            Text = "This can't be undone.",
            Font = ModernTheme.Ui(9.5f, FontStyle.Bold),
            ForeColor = ModernTheme.Danger,
            AutoSize = true
        };
        warning.Location = new Point(Pad + 2, message.Bottom + 10); // always just below the message, however tall it is
        dialog.Controls.Add(message);
        dialog.Controls.Add(warning);
        // Make the window taller if the text needs more room than planned (e.g. 150% display scaling).
        var neededHeight = warning.Bottom + 24 + 38 + 20; // gap + buttons + bottom margin
        if (dialog.ClientSize.Height < neededHeight) dialog.ClientSize = new Size(dialog.ClientSize.Width, neededHeight);

        var delete = new PillButton("Delete forever", Glyph.Trash, PillStyle.Danger);
        var cancel = new PillButton("Cancel", "", PillStyle.Outline);
        PlaceButtons(dialog, delete, cancel);
        delete.AutoFit = true;              // size the button to its text + icon...
        delete.Width += 12;                 // ...plus a little room, since the drawn text is slightly wider than measured
        delete.Left = dialog.ClientSize.Width - Pad - delete.Width;
        cancel.Left = delete.Left - 10 - cancel.Width;

        delete.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        cancel.Click += (_, _) => dialog.DialogResult = DialogResult.Cancel;
        WireKeys(dialog, cancel);           // Enter = Cancel (the safe choice), Esc = Cancel
        dialog.Shown += (_, _) => cancel.Focus();

        return dialog.ShowDialog(owner) == DialogResult.OK;
    }

    /// <summary>Asks for a NEW password, typed twice, and validates it before closing.</summary>
    public static string? AskNewPassword(IWin32Window owner, string title)
    {
        using var dialog = Create(title, 336);
        AddHeader(dialog, title, $"Choose a password (at least {LockService.MinPasswordLength} characters).");

        var first = new RoundedInput(Glyph.Lock) { Password = true, PlaceholderText = "Password", Location = new Point(Pad, 98), Width = ContentWidth };
        var second = new RoundedInput(Glyph.Lock) { Password = true, PlaceholderText = "Type it again", Location = new Point(Pad, 150), Width = ContentWidth };
        var error = new Label { ForeColor = ModernTheme.Danger, Font = ModernTheme.Ui(9), Location = new Point(Pad + 4, 200), AutoSize = true };
        var hint = new Label { Text = "If you forget it, it cannot be recovered.", ForeColor = ModernTheme.Muted, Font = ModernTheme.Ui(9), Location = new Point(Pad + 4, 224), AutoSize = true };
        dialog.Controls.AddRange([first, second, error, hint]);

        var ok = new PillButton("Lock", "", PillStyle.Filled);
        var cancel = new PillButton("Cancel", "", PillStyle.Soft);
        PlaceButtons(dialog, ok, cancel);

        // Only a valid password closes the popup (by setting DialogResult.OK).
        ok.Click += (_, _) =>
        {
            if (first.Value.Length < LockService.MinPasswordLength)
            {
                error.Text = $"Use at least {LockService.MinPasswordLength} characters.";
                return;
            }
            if (first.Value != second.Value)
            {
                error.Text = "The passwords don't match.";
                return;
            }
            dialog.DialogResult = DialogResult.OK;
        };
        cancel.Click += (_, _) => dialog.DialogResult = DialogResult.Cancel;
        WireKeys(dialog, ok);
        dialog.Shown += (_, _) => first.Box.Focus();

        return dialog.ShowDialog(owner) == DialogResult.OK ? first.Value : null;
    }

    private static string? AskText(IWin32Window owner, string title, string message, string defaultValue, string okText, bool password)
    {
        using var dialog = Create(title, 226);
        AddHeader(dialog, title, message);

        var input = new RoundedInput(password ? Glyph.Lock : "") { Password = password, Value = defaultValue, Location = new Point(Pad, 98), Width = ContentWidth };
        dialog.Controls.Add(input);

        var ok = new PillButton(okText, "", PillStyle.Filled);
        var cancel = new PillButton("Cancel", "", PillStyle.Soft);
        PlaceButtons(dialog, ok, cancel);

        ok.Click += (_, _) => dialog.DialogResult = DialogResult.OK;
        cancel.Click += (_, _) => dialog.DialogResult = DialogResult.Cancel;
        WireKeys(dialog, ok);
        dialog.Shown += (_, _) => { input.Box.Focus(); input.Box.SelectAll(); };

        return dialog.ShowDialog(owner) == DialogResult.OK ? input.Value : null;
    }

    /// <summary>The empty popup window all dialogs share (fixed size, centered on the main window).</summary>
    private static Form Create(string title, int height) => new()
    {
        Text = title,
        ClientSize = new Size(Pad * 2 + ContentWidth, height),
        StartPosition = FormStartPosition.CenterParent,
        FormBorderStyle = FormBorderStyle.FixedDialog,
        MinimizeBox = false,
        MaximizeBox = false,
        ShowInTaskbar = false,
        BackColor = Color.White,
        Font = ModernTheme.Ui(10),
        KeyPreview = true
    };

    private static void AddHeader(Form dialog, string title, string message)
    {
        dialog.Controls.Add(new Label { Text = title, Font = ModernTheme.Ui(16, FontStyle.Bold), ForeColor = ModernTheme.Ink, Location = new Point(Pad, 20), AutoSize = true });
        dialog.Controls.Add(new Label { Text = message, Font = ModernTheme.Ui(9.5f), ForeColor = ModernTheme.Muted, Location = new Point(Pad + 2, 60), Size = new Size(ContentWidth, 30) });
    }

    /// <summary>Puts the main button at the bottom right and the cancel button just left of it.</summary>
    private static void PlaceButtons(Form dialog, PillButton ok, PillButton cancel)
    {
        foreach (var button in new[] { ok, cancel })
        {
            button.AutoFit = false;
            button.Size = new Size(104, 38);
        }
        var y = dialog.ClientSize.Height - 58;
        ok.Location = new Point(dialog.ClientSize.Width - Pad - ok.Width, y);
        cancel.Location = new Point(ok.Left - 10 - cancel.Width, y);
        dialog.Controls.Add(ok);
        dialog.Controls.Add(cancel);
    }

    /// <summary>Enter = main button, Esc = cancel.</summary>
    private static void WireKeys(Form dialog, PillButton ok)
    {
        dialog.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                ok.PerformClick();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                dialog.DialogResult = DialogResult.Cancel;
            }
        };
    }
}