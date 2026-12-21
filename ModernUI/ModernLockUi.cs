using StudyNest.Models;
using StudyNest.Services;

namespace StudyNest.ModernUI;

/// <summary>
/// The ModernUI version of LockUi. It only draws and collects input. LockService makes every decision.
/// (locks and owner come from the primary constructor and are usable in every method.)
/// </summary>
internal sealed class ModernLockUi(LockService locks, Form owner)
{
    /// <summary>
    /// A pill button that opens a small menu.
    /// No password yet: "Set password...". Has a password: "Lock now" and "Remove lock...".
    /// Used for both pages and notebooks, because both are ILockable.
    /// </summary>
    public PillButton CreateMenuButton(string label, string itemName, ILockable item, Action refresh)
    {
        var hasLock = locks.HasLock(item);
        var button = new PillButton(label, hasLock ? Glyph.Lock : Glyph.Unlock, PillStyle.Outline)
        {
            Margin = new Padding(0, 0, 8, 0)
        };

        // The menu's items depend on the state when the screen was built.
        // That is fine because every action calls refresh(), which rebuilds the screen.
        var menu = new ContextMenuStrip { Font = ModernTheme.Ui(10), ShowImageMargin = false };
        AddMenuItems(menu, itemName, item, refresh);
        ModernTheme.StyleContextMenu(menu);

        button.Click += (_, _) => menu.Show(button, new Point(0, button.Height + 4)); // open just below the button
        button.Disposed += (_, _) => menu.Dispose(); // free the menu with the button
        return button;
    }

    public void AddMenuItems(ContextMenuStrip menu, string itemName, ILockable item, Action refresh)
    {
        var hasLock = locks.HasLock(item);
        if (!hasLock)
        {
            menu.Items.Add("Set password...", null, (_, _) => SetPassword(item, refresh));
        }
        else
        {
            menu.Items.Add("Lock now", null, (_, _) => { locks.LockNow(item); refresh(); });
            menu.Items.Add("Remove lock...", null, (_, _) => RemoveLock(item, itemName, refresh));
        }
    }

    /// <summary>
    /// Builds the "This page is locked" card (password box + Unlock button).
    /// Nothing from the locked item is shown, so no content can leak. The caller decides where to put the card.
    /// </summary>
    /// <param name="kind">"page" or "notebook" (used in the heading).</param>
    /// <param name="onUnlocked">Called after a correct password (the form redraws itself).</param>
    public RoundedPanel CreateLockedCard(string kind, string itemName, ILockable item, Action onUnlocked)
    {
        var card = new RoundedPanel { Fill = ModernTheme.Lavender, Radius = 26, Size = new Size(540, 224) };

        var icon = new Avatar(60) { IconText = Glyph.Lock, Location = new Point(32, 30) };
        var heading = new Label
        {
            Text = $"This {kind} is locked",
            Font = ModernTheme.Ui(18, FontStyle.Bold),
            ForeColor = ModernTheme.Ink,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(106, 30)
        };
        var hint = new Label
        {
            Text = $"Enter the password to open \u201C{itemName}\u201D.",
            Font = ModernTheme.Ui(10),
            ForeColor = ModernTheme.Muted,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(108, 70)
        };
        var input = new RoundedInput { Password = true, PlaceholderText = "Password", Fill = Color.White, Location = new Point(32, 124), Width = 326 };
        var unlock = new PillButton("Unlock", "", PillStyle.Filled) { AutoFit = false, Size = new Size(116, 42), Location = new Point(372, 124) };
        var error = new Label { ForeColor = ModernTheme.Danger, BackColor = Color.Transparent, Font = ModernTheme.Ui(9.5f), Location = new Point(38, 176), AutoSize = true };
        card.Controls.AddRange([icon, heading, hint, input, unlock, error]);

        // Shared by the button click and the Enter key (a "local function").
        void TryUnlock()
        {
            if (locks.TryUnlock(item, input.Value))
            {
                onUnlocked(); // right password: let the form redraw the real screen
                return;
            }
            error.Text = "Wrong password. Try again.";
            input.Box.SelectAll(); // so the next attempt replaces the old text
            input.Box.Focus();
        }

        unlock.Click += (_, _) => TryUnlock();
        input.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true; // stops the "ding" sound
            TryUnlock();
        };
        return card;
    }

    /// <summary>Menu action: ask for a new password, then save it through LockService.</summary>
    private void SetPassword(ILockable item, Action refresh)
    {
        var password = ModernDialogs.AskNewPassword(owner, "Set password");
        if (password is null) return; // user cancelled
        locks.SetPassword(item, password);
        refresh();
    }

    /// <summary>Menu action: ask for the current password; remove the lock only if it is correct.</summary>
    private void RemoveLock(ILockable item, string itemName, Action refresh)
    {
        var password = ModernDialogs.AskPassword(owner, "Remove lock", $"Enter the password to remove the lock from {itemName}:");
        if (password is null) return; // user cancelled
        if (!locks.RemoveLock(item, password))
        {
            MessageBox.Show(owner, "Wrong password. The lock was not removed.", "StudyNest", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        refresh();
    }
}
