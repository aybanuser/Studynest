using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using StudyNest.Linux.Controls;
using StudyNest.Linux.Dialogs;
using StudyNest.Linux.Theme;
using StudyNest.Models;
using StudyNest.Services;

namespace StudyNest.Linux.Views;

/// <summary>
/// The lock screens and lock menu. It only draws and collects input; LockService makes every decision.
/// (locks and owner come from the primary constructor and are usable in every method.)
/// </summary>
internal sealed class LockUi(LockService locks, Window owner)
{
    /// <summary>
    /// A button that opens a small menu.
    /// No password yet: "Set password...". Has a password: "Lock now" and "Remove lock...".
    /// Used for both pages and notebooks, because both are ILockable.
    /// </summary>
    public PillButton CreateMenuButton(string label, string itemName, ILockable item, Action refresh)
    {
        var hasLock = locks.HasLock(item);
        var button = new PillButton(label, hasLock ? Icons.Lock : Icons.Unlock, PillStyle.Outline);

        var menu = new ContextMenu();
        AddMenuItems(menu, itemName, item, refresh);
        button.Click += (_, _) => menu.Open(button);
        return button;
    }

    public void AddMenuItems(ContextMenu menu, string itemName, ILockable item, Action refresh)
    {
        // The menu depends on the state when the screen was built. Every action refreshes it.
        var hasLock = locks.HasLock(item);
        if (!hasLock)
        {
            menu.Items.Add(MenuEntry("Set password...", () => SetPassword(item, refresh)));
        }
        else
        {
            menu.Items.Add(MenuEntry("Lock now", () => { locks.LockNow(item); refresh(); }));
            menu.Items.Add(MenuEntry("Remove lock...", () => RemoveLock(item, itemName, refresh)));
        }
    }

    /// <summary>
    /// Builds the "This page is locked" card (password box + Unlock button).
    /// Nothing from the locked item is shown, so no content can leak. The caller decides where to put the card.
    /// </summary>
    /// <param name="kind">"page" or "notebook" (used in the heading).</param>
    /// <param name="onUnlocked">Called after a correct password (the window redraws itself).</param>
    public Border CreateLockedCard(string kind, string itemName, ILockable item, Action onUnlocked)
    {
        var icon = Ui.Circle(60, Palette.Primary, Icons.Create(Icons.Lock, 28, Palette.White));

        var texts = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(Ui.Label($"This {kind} is locked", 22, true));
        var hint = Ui.Label($"Enter the password to open “{itemName}”.", 14, false, Palette.Muted);
        hint.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        texts.Children.Add(hint);

        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        top.Children.Add(icon);
        top.Children.Add(texts);

        var input = DialogWindow.InputBox(password: true, placeholder: "Password");
        var unlock = new PillButton("Unlock", null, PillStyle.Filled, 42) { Margin = new Thickness(12, 0, 0, 0) };
        Grid.SetColumn(unlock, 1);
        var inputRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        inputRow.Children.Add(input);
        inputRow.Children.Add(unlock);

        var error = Ui.Label("", 13, false, Palette.Danger);

        var stack = new StackPanel { Spacing = 18 };
        stack.Children.Add(top);
        stack.Children.Add(inputRow);
        stack.Children.Add(error);

        // Shared by the button click and the Enter key (a "local function").
        void TryUnlock()
        {
            if (locks.TryUnlock(item, input.Text ?? ""))
            {
                onUnlocked(); // right password: let the window redraw the real screen
                return;
            }
            error.Text = "Wrong password. Try again.";
            input.SelectAll(); // so the next attempt replaces the old text
            input.Focus();
        }

        unlock.Click += (_, _) => TryUnlock();
        input.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            TryUnlock();
        };

        return new Border
        {
            Background = Palette.Lavender,
            CornerRadius = new CornerRadius(26),
            Padding = new Thickness(32, 28),
            Width = 540,
            Child = stack
        };
    }

    private static MenuItem MenuEntry(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    /// <summary>Menu action: ask for a new password, then save it through LockService.</summary>
    private async void SetPassword(ILockable item, Action refresh)
    {
        var password = await AppDialogs.AskNewPasswordAsync(owner, "Set password");
        if (password is null) return; // user cancelled
        locks.SetPassword(item, password);
        refresh();
    }

    /// <summary>Menu action: ask for the current password; remove the lock only if it is correct.</summary>
    private async void RemoveLock(ILockable item, string itemName, Action refresh)
    {
        var password = await AppDialogs.AskPasswordAsync(owner, "Remove lock",
            $"Enter the password to remove the lock from {itemName}:");
        if (password is null) return; // user cancelled

        if (!locks.RemoveLock(item, password))
        {
            await AppDialogs.MessageAsync(owner, "StudyNest", "Wrong password. The lock was not removed.");
            return;
        }
        refresh();
    }
}
