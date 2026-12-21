namespace StudyNest.Models;

/// <summary>The kinds of formatting a piece of page text can have.</summary>
public enum MarkType
{
    Bold,
    Italic,
    Underline,
    Highlight
}

/// <summary>
/// One piece of formatting on a page: "characters Start .. Start+Length-1 are bold" (or italic, etc.).
/// The page text itself stays plain (no ** or == symbols); the formatting lives next to it in a list of Marks.
/// Highlight marks can also store a background color. Saved in the Marks table of the database.
/// "record" = a small class whose values never change after it is created (perfect for plain data like this).
/// </summary>
public sealed record Mark(MarkType Type, int Start, int Length, int? ColorArgb = null)
{
    /// <summary>The position just after the last character of the mark.</summary>
    public int End => Start + Length;
}