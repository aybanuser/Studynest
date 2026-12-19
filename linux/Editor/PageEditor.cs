using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using StudyNest.Linux.Theme;
using StudyNest.Models;

namespace StudyNest.Linux.Editor;

/// <summary>
/// The page editor: a text editor (AvaloniaEdit) inside a rounded white card. It replaces the Windows
/// RichTextBox. The page text lives in PageNote.Content as PLAIN text and the formatting lives in
/// PageNote.Marks, exactly as the shared database code expects, so notes work in both versions.
///
/// The editor keeps page.Content and page.Marks up to date by itself on every change, so there is nothing
/// to "sync" before saving.
/// </summary>
internal sealed class PageEditor : Border
{
    private readonly PageNote page;
    private readonly TextEditor editor;

    // Styles switched on with no text selected: they apply to the text typed next (like Word).
    private readonly HashSet<MarkType> pending = [];
    private int pendingOffset = -1;

    /// <summary>The text or the formatting changed: the window should schedule a save.</summary>
    public event Action? Changed;

    /// <summary>The formatting changed (the Study highlights panel may need a refresh).</summary>
    public event Action? FormattingChanged;

    /// <summary>The cursor or selection moved, or formatting changed: the B / I / U buttons should update.</summary>
    public event Action? StateChanged;

    public TextEditor Editor => editor;

    public PageEditor(PageNote page)
    {
        this.page = page;

        // The Windows editor used "\n" for new lines, so positions in saved marks count "\n" as one character.
        var text = page.Content.Replace("\r\n", "\n");

        editor = new TextEditor
        {
            Document = new TextDocument(text), // a fresh document also means a fresh undo history
            FontSize = 17,
            Foreground = Palette.Ink,
            Background = Palette.White,
            WordWrap = true,
            ShowLineNumbers = false
        };

        editor.TextArea.TextView.LineTransformers.Add(new MarkColorizer(() => this.page.Marks));
        editor.Document.Changed += OnDocumentChanged;
        editor.TextArea.SelectionChanged += (_, _) => StateChanged?.Invoke();
        editor.TextArea.Caret.PositionChanged += OnCaretMoved;
        // Tunnel = we see the key BEFORE the editor does, so Ctrl+B / I / U / H are ours.
        editor.AddHandler(KeyDownEvent, OnEditorKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        Background = Palette.White;
        BorderBrush = Palette.Line;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(22);
        Padding = new Thickness(24, 20, 20, 16);
        ClipToBounds = true;
        Child = editor;
    }

    /// <summary>Puts the cursor in the editor so typing continues (after clicking a toolbar button).</summary>
    public void FocusEditor() => editor.TextArea.Focus();

    // ------------------------------------------------------------------ formatting

    /// <summary>Is the text under the selection (or just before the cursor) in this style?</summary>
    public bool IsOn(MarkType type)
    {
        var length = editor.SelectionLength;
        if (length > 0)
            return MarkOps.IsCovered(page.Marks, type, editor.SelectionStart, length);

        if (pending.Contains(type)) return true;
        var caret = editor.CaretOffset;
        return caret > 0 && MarkOps.IsCovered(page.Marks, type, caret - 1, 1);
    }

    /// <summary>
    /// B / I / U / Highlight (button or shortcut). With text selected it switches the style on, or off if the
    /// whole selection already has it (same as Word). With nothing selected it applies to the next typed text.
    /// </summary>
    public void Toggle(MarkType type)
    {
        var length = editor.SelectionLength;
        if (length > 0)
        {
            var turnOn = !MarkOps.IsCovered(page.Marks, type, editor.SelectionStart, length);
            MarkOps.SetRange(page.Marks, type, editor.SelectionStart, length, turnOn);
            page.UpdatedAt = DateTime.Now;
            editor.TextArea.TextView.Redraw();
            Changed?.Invoke();
            FormattingChanged?.Invoke();
            StateChanged?.Invoke();
            return;
        }

        // No selection: remember the style for the next typed text (pressing the button again forgets it).
        if (!pending.Remove(type)) pending.Add(type);
        pendingOffset = editor.CaretOffset;
        StateChanged?.Invoke();
    }

    // ------------------------------------------------------------------ keeping page data in sync

    private void OnDocumentChanged(object? sender, DocumentChangeEventArgs e)
    {
        var offset = e.Offset;
        var removed = e.RemovalLength;
        var inserted = e.InsertionLength;

        // Move the marks along with the text.
        MarkOps.Shift(page.Marks, offset, removed, inserted);

        if (removed == 0 && inserted > 0 && pending.Count > 0)
        {
            // Typing with a style switched on: the new text gets that style.
            foreach (var type in pending)
                MarkOps.SetRange(page.Marks, type, offset, inserted, true);
            pendingOffset = offset + inserted; // keep it on while the user keeps typing
        }
        else
        {
            pending.Clear();
        }

        page.Content = editor.Document.Text;
        page.UpdatedAt = DateTime.Now;

        editor.TextArea.TextView.Redraw(); // later lines may need new colors because marks moved
        Changed?.Invoke();
        StateChanged?.Invoke();
    }

    private void OnCaretMoved(object? sender, EventArgs e)
    {
        // The user clicked somewhere else: forget the style that was waiting for the next typed text.
        if (pending.Count > 0 && editor.CaretOffset != pendingOffset) pending.Clear();
        StateChanged?.Invoke();
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.Control) return;

        MarkType? type = e.Key switch
        {
            Key.B => MarkType.Bold,
            Key.I => MarkType.Italic,
            Key.U => MarkType.Underline,
            Key.H => MarkType.Highlight,
            _ => null
        };

        if (type is { } mark)
        {
            Toggle(mark);
            e.Handled = true;
        }
    }
}
