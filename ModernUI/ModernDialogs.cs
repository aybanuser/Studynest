using StudyNest.Services;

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
