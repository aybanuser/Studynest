using System.Text.RegularExpressions;
using StudyNest.Models;

namespace StudyNest.Services;

/// <summary>
/// One-time upgrade for pages written with the OLD toolbar, which typed symbols into the text:
///     **bold**   _italic_   __underline__   ==highlight==
/// It removes the symbols and turns them into real formatting (Marks).
/// NotebookService runs it once when notes are loaded; after the next save the symbols are gone for good.
/// </summary>
public static class OldMarkupConverter
{
    // Each old symbol pair and the formatting it stood for. Order matters: "__" must be handled before "_".
    // (.+?) = the text between the symbols (as little as possible, on one line).
    // The "_italic_" rule only matches a "_" that is not part of a word, so names like snake_case stay untouched.
    private static readonly (Regex Pattern, int SymbolLength, MarkType Type)[] Rules =
    [
        (new Regex(@"\*\*(.+?)\*\*"), 2, MarkType.Bold),
        (new Regex(@"==(.+?)=="), 2, MarkType.Highlight),
        (new Regex(@"__(.+?)__"), 2, MarkType.Underline),
        (new Regex(@"(?<![\w_])_(?!_)(.+?)(?<!_)_(?![\w_])"), 1, MarkType.Italic),
    ];

    /// <summary>
    /// Converts the old symbols on one page. Returns true if anything changed (so the caller knows to save).
    /// Pages that already have Marks were made with the new editor and are left alone.
    /// </summary>
    public static bool Convert(PageNote page)
    {
        if (page.Marks.Count > 0) return false;

        // The new editor uses "\n" for a new line (the old one used "\r\n"); positions must be counted the same way.
        var text = page.Content.Replace("\r\n", "\n");
        var marks = new List<Mark>();

        foreach (var (pattern, symbolLength, type) in Rules)
        {
            // Look for the next match again after every change, because removing symbols moves the text.
            var match = pattern.Match(text);
            while (match.Success)
            {
                var inner = match.Groups[1];
                var openAt = match.Index;
                var closeAt = inner.Index + inner.Length; // where the closing symbols start

                // Remove the closing symbols first, so the opening position is still correct.
                text = text.Remove(closeAt, symbolLength);
                ShiftMarks(marks, closeAt, symbolLength);
                text = text.Remove(openAt, symbolLength);
                ShiftMarks(marks, openAt, symbolLength);

                marks.Add(new Mark(type, openAt, inner.Length));
                match = pattern.Match(text, openAt + inner.Length);
            }
        }

        if (marks.Count == 0 && text == page.Content) return false;
        page.Content = text;
        page.Marks.AddRange(marks);
        return true;
    }

    /// <summary>
    /// After "count" characters were removed at "position", moves every mark that comes later
    /// to the left, and shortens marks that contained the removed characters.
    /// </summary>
    private static void ShiftMarks(List<Mark> marks, int position, int count)
    {
        for (var i = 0; i < marks.Count; i++)
        {
            var mark = marks[i];
            if (mark.Start >= position + count)
                marks[i] = mark with { Start = mark.Start - count };          // entirely after: just move it
            else if (mark.End > position)
                marks[i] = mark with { Length = Math.Max(0, mark.Length - count) }; // contains the symbols: shorten it
        }
    }
}