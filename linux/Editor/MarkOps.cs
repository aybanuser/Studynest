using StudyNest.Models;

namespace StudyNest.Linux.Editor;

/// <summary>
/// The rules for a page's formatting marks (bold, italic, underline, highlight). Pure logic with no UI,
/// so it is easy to reason about. A Mark says "characters Start .. Start+Length-1 have this style".
/// </summary>
internal static class MarkOps
{
    /// <summary>Is the WHOLE range [start, start+length) already in this style (possibly by several touching marks)?</summary>
    public static bool IsCovered(IEnumerable<Mark> marks, MarkType type, int start, int length)
    {
        if (length <= 0) return false;
        var position = start;
        var target = start + length;
        foreach (var mark in marks.Where(m => m.Type == type && m.Length > 0).OrderBy(m => m.Start))
        {
            if (mark.Start > position) break; // a gap: some characters are not in this style
            if (mark.End > position) position = mark.End;
            if (position >= target) return true;
        }
        return position >= target;
    }

    /// <summary>Switches the style ON or OFF for the range, splitting and merging marks as needed.</summary>
    public static void SetRange(List<Mark> marks, MarkType type, int start, int length, bool on, int? colorArgb = null)
    {
        if (length <= 0) return;
        var end = start + length;
        var result = new List<Mark>();

        foreach (var mark in marks)
        {
            if (mark.Type != type || mark.End <= start || mark.Start >= end)
            {
                result.Add(mark); // not touched by this range
                continue;
            }
            // Keep the parts of the mark that stick out on the left and on the right of the range.
            if (mark.Start < start) result.Add(mark with { Length = start - mark.Start });
            if (mark.End > end) result.Add(mark with { Start = end, Length = mark.End - end });
        }

        if (on) result.Add(new Mark(type, start, length, colorArgb));
        Replace(marks, Normalize(result));
    }

    /// <summary>
    /// Keeps the marks in the right place after the text changed: at "offset", "removed" characters were
    /// deleted and "inserted" characters were typed in (a replacement is both at once).
    /// Typing inside a styled word makes the new letters styled too; typing right after the word does not.
    /// </summary>
    public static void Shift(List<Mark> marks, int offset, int removed, int inserted)
    {
        if (removed == 0 && inserted == 0) return;
        var end = offset + removed;
        var result = new List<Mark>();

        foreach (var mark in marks)
        {
            var start = mark.Start;
            var stop = mark.End;

            int newStart;
            if (start < offset) newStart = start;                                   // before the change
            else if (start > end) newStart = start - removed + inserted;            // after the change
            else if (removed == 0) newStart = start + inserted;                     // typed right in front of the mark
            else if (start == offset) newStart = start;                             // the mark starts where the deletion starts
            else newStart = offset + inserted;                                      // the mark started inside the deleted text

            int newEnd;
            if (stop <= offset) newEnd = stop;                                      // ends before the change
            else if (stop > end) newEnd = stop - removed + inserted;                // ends after the change
            else if (stop == end && start <= offset) newEnd = stop - removed + inserted; // the whole deleted text was styled: keep the new text styled
            else newEnd = offset;                                                   // ends inside the deleted text

            if (newEnd > newStart) result.Add(mark with { Start = newStart, Length = newEnd - newStart });
        }

        Replace(marks, Normalize(result));
    }

    /// <summary>Drops empty marks and joins marks of the same style that touch or overlap.</summary>
    public static List<Mark> Normalize(IEnumerable<Mark> marks)
    {
        var result = new List<Mark>();
        foreach (var group in marks.Where(m => m.Length > 0 && m.Start >= 0).GroupBy(m => (m.Type, m.ColorArgb)))
        {
            Mark? current = null;
            foreach (var mark in group.OrderBy(m => m.Start))
            {
                if (current is null)
                {
                    current = mark;
                }
                else if (mark.Start <= current.End)
                {
                    current = current with { Length = Math.Max(current.End, mark.End) - current.Start };
                }
                else
                {
                    result.Add(current);
                    current = mark;
                }
            }
            if (current is not null) result.Add(current);
        }
        return result.OrderBy(m => m.Start).ThenBy(m => m.Type).ToList();
    }

    private static void Replace(List<Mark> marks, List<Mark> items)
    {
        marks.Clear();
        marks.AddRange(items);
    }
}
