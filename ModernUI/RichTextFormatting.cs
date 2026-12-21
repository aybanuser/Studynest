using System.Runtime.InteropServices;
using StudyNest.Models;

namespace StudyNest.ModernUI;

/// <summary>
/// Bold / italic / underline / highlight for the page editor (a RichTextBox), plus converting
/// between what the editor shows and the page's list of Marks.
///
/// Why talk to Windows directly (the "SendMessage" calls)? The normal RichTextBox properties
/// (SelectionFont) can only set ALL font styles at once. If you select text that is half bold and half
/// italic and press Underline, SelectionFont would wipe out the bold and italic. These Windows messages
/// change ONE style and leave the others alone, which is how real editors (WordPad, Word) behave.
/// You can use this class without understanding the details: call the public methods.
/// </summary>
internal static class RichTextFormatting
{
    /// <summary>The highlighter color (soft marker yellow, easy to read dark text on).</summary>
    public static readonly Color HighlightColor = Color.FromArgb(255, 236, 153);

    /// <summary>
    /// True while ReadMarks is busy. ReadMarks moves the selection around many times;
    /// the editor's SelectionChanged handler checks this and ignores those moves.
    /// </summary>
    public static bool IsReading { get; private set; }

    // ------------------------------------------------------------------ public methods

    /// <summary>Is the WHOLE selection already this style? (false when only part of it is.)</summary>
    public static bool IsOn(RichTextBox box, MarkType type)
    {
        var format = GetSelectionFormat(box);
        return IsUniform(format, type) && HasStyle(format, type);
    }

    /// <summary>
    /// The B / I / U / Highlight buttons: turns the style ON for the selection, or OFF if the whole
    /// selection already has it (same as Word). With no selection, it applies to the next typed text.
    /// </summary>
    public static void Toggle(RichTextBox box, MarkType type, int? highlightColorArgb = null) =>
        SetStyle(box, type, !IsOn(box, type), highlightColorArgb);

    public static void SetHighlightColor(RichTextBox box, int colorArgb) =>
        SetStyle(box, MarkType.Highlight, true, colorArgb);

    /// <summary>Shows a page's saved Marks in the editor. Call right after putting the page text in.</summary>
    public static void ApplyMarks(RichTextBox box, IEnumerable<Mark> marks)
    {
        _ = box.Handle; // the editor must exist in Windows before we can send it messages
        var length = box.TextLength;
        foreach (var mark in marks)
        {
            // Skip marks that don't fit the text (should not happen, but never crash over formatting).
            if (mark.Start < 0 || mark.Length <= 0 || mark.Start >= length) continue;
            box.Select(mark.Start, Math.Min(mark.Length, length - mark.Start));
            SetStyle(box, mark.Type, true, mark.ColorArgb);
        }
        box.Select(0, 0); // put the cursor at the start, nothing selected
    }

    /// <summary>
    /// Reads the formatting that is in the editor right now and returns it as a list of Marks (for saving).
    ///
    /// How: ask Windows "is this whole range formatted the same way?". If yes, we know the formatting of
    /// every character in it at once. If not, split the range in half and ask about each half.
    /// So a long page with a few bold words needs only a few dozen questions, not one per character.
    /// </summary>
    public static List<Mark> ReadMarks(RichTextBox box)
    {
        var marks = new List<Mark>();
        if (box.TextLength == 0 || !box.IsHandleCreated) return marks;

        // FLICKER FIX: we used to do all the selecting below inside the editor the user is looking at,
        // then repaint the whole editor. Auto-save runs this 1.5 seconds after every pause in typing,
        // so the page text blinked again and again. Now we copy the page into an invisible RichTextBox
        // and read the formatting from the copy. The real editor is never touched, so nothing repaints,
        // and the user's cursor, selection and scroll position stay exactly where they were.
        using var copy = new RichTextBox();
        _ = copy.Handle;    // creates the hidden editor window so Windows can answer formatting questions
        copy.Rtf = box.Rtf; // Rtf = the text WITH its formatting (bold, highlight, ...)
        var length = copy.TextLength;
        if (length == 0) return marks;

        IsReading = true;
        try
        {
            var runs = new List<(int Start, int End, CHARFORMAT2 Format)>();
            CollectRuns(copy, 0, length, runs);

            // Turn the runs into one Mark per continuous stretch of each style.
            foreach (var type in Enum.GetValues<MarkType>())
            {
                var start = -1;
                int? colorArgb = null;
                foreach (var run in runs)
                {
                    var on = HasStyle(run.Format, type);
                    int? runColor = type == MarkType.Highlight && on
                        ? ColorTranslator.FromWin32(run.Format.crBackColor).ToArgb()
                        : null;
                    if (on && start < 0)
                    {
                        start = run.Start;
                        colorArgb = runColor;
                    }
                    else if (on && type == MarkType.Highlight && colorArgb != runColor)
                    {
                        marks.Add(new Mark(type, start, run.Start - start, colorArgb));
                        start = run.Start;
                        colorArgb = runColor;
                    }
                    if (!on && start >= 0)
                    {
                        marks.Add(new Mark(type, start, run.Start - start, colorArgb));
                        start = -1;
                        colorArgb = null;
                    }
                }
                if (start >= 0) marks.Add(new Mark(type, start, length - start, colorArgb)); // runs to the end of the text
            }
        }
        finally
        {
            IsReading = false; // "finally" runs even if something above fails
        }
        return marks;
    }

    // ------------------------------------------------------------------ how it works inside

    /// <summary>Finds the stretches of identically formatted text between start and end (see ReadMarks).</summary>
    private static void CollectRuns(RichTextBox box, int start, int end, List<(int, int, CHARFORMAT2)> runs)
    {
        box.Select(start, end - start);
        var format = GetSelectionFormat(box);
        var allSame = Enum.GetValues<MarkType>().All(type => IsUniform(format, type));
        if (allSame || end - start == 1) // one character is always "all the same"
        {
            runs.Add((start, end, format));
            return;
        }
        var middle = (start + end) / 2;
        CollectRuns(box, start, middle, runs); // left half first, so the runs stay in text order
        CollectRuns(box, middle, end, runs);
    }

    /// <summary>Turns one style on or off for the current selection, without touching the other styles.</summary>
    private static void SetStyle(RichTextBox box, MarkType type, bool on, int? highlightColorArgb = null)
    {
        var format = NewFormat();
        switch (type)
        {
            case MarkType.Bold:
                format.dwMask = CFM_BOLD;
                format.dwEffects = on ? CFE_BOLD : 0;
                break;
            case MarkType.Italic:
                format.dwMask = CFM_ITALIC;
                format.dwEffects = on ? CFE_ITALIC : 0;
                break;
            case MarkType.Underline:
                format.dwMask = CFM_UNDERLINE;
                format.dwEffects = on ? CFE_UNDERLINE : 0;
                break;
            case MarkType.Highlight:
                format.dwMask = CFM_BACKCOLOR;
                var highlightColor = highlightColorArgb is { } argb
                    ? Color.FromArgb(argb)
                    : HighlightColor;
                format.crBackColor = ColorTranslator.ToWin32(highlightColor);
                format.dwEffects = on ? 0 : CFE_AUTOBACKCOLOR; // "auto" background = no highlight
                break;
        }
        SendMessage(box.Handle, EM_SETCHARFORMAT, (IntPtr)SCF_SELECTION, ref format);
    }

    /// <summary>Does this format have the style switched on?</summary>
    private static bool HasStyle(CHARFORMAT2 format, MarkType type) => type switch
    {
        MarkType.Bold => (format.dwEffects & CFE_BOLD) != 0,
        MarkType.Italic => (format.dwEffects & CFE_ITALIC) != 0,
        MarkType.Underline => (format.dwEffects & CFE_UNDERLINE) != 0,
        // Highlighted = a background color is set and it isn't plain white.
        _ => (format.dwEffects & CFE_AUTOBACKCOLOR) == 0 && (format.crBackColor & 0xFFFFFF) != 0xFFFFFF,
    };

    /// <summary>
    /// Is this style the same for EVERY character in the selection?
    /// Windows tells us by switching the style's "mask" bit OFF when the selection is mixed.
    /// </summary>
    private static bool IsUniform(CHARFORMAT2 format, MarkType type) => type switch
    {
        MarkType.Bold => (format.dwMask & CFM_BOLD) != 0,
        MarkType.Italic => (format.dwMask & CFM_ITALIC) != 0,
        MarkType.Underline => (format.dwMask & CFM_UNDERLINE) != 0,
        _ => (format.dwMask & CFM_BACKCOLOR) != 0,
    };

    private static CHARFORMAT2 GetSelectionFormat(RichTextBox box)
    {
        var format = NewFormat();
        SendMessage(box.Handle, EM_GETCHARFORMAT, (IntPtr)SCF_SELECTION, ref format);
        return format;
    }

    private static CHARFORMAT2 NewFormat() => new() { cbSize = Marshal.SizeOf<CHARFORMAT2>(), szFaceName = "" };

    private static Point GetScrollPosition(RichTextBox box)
    {
        var point = Point.Empty;
        SendMessage(box.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref point);
        return point;
    }

    private static void SetScrollPosition(RichTextBox box, Point point) =>
        SendMessage(box.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref point);

    // ------------------------------------------------------------------ Windows definitions
    // Names and numbers below come from the Windows documentation for the Rich Edit control.

    private const int WM_USER = 0x0400;
    private const int EM_GETCHARFORMAT = WM_USER + 58;
    private const int EM_SETCHARFORMAT = WM_USER + 68;
    private const int EM_GETSCROLLPOS = WM_USER + 221;
    private const int EM_SETSCROLLPOS = WM_USER + 222;
    private const int SCF_SELECTION = 0x0001;

    private const uint CFM_BOLD = 0x00000001;
    private const uint CFM_ITALIC = 0x00000002;
    private const uint CFM_UNDERLINE = 0x00000004;
    private const uint CFM_BACKCOLOR = 0x04000000;
    private const uint CFE_BOLD = 0x00000001;
    private const uint CFE_ITALIC = 0x00000002;
    private const uint CFE_UNDERLINE = 0x00000004;
    private const uint CFE_AUTOBACKCOLOR = 0x04000000;

    /// <summary>Windows' description of character formatting (only a few fields are used here).</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CHARFORMAT2
    {
        public int cbSize;
        public uint dwMask;
        public uint dwEffects;
        public int yHeight;
        public int yOffset;
        public int crTextColor;
        public byte bCharSet;
        public byte bPitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szFaceName;
        public short wWeight;
        public short sSpacing;
        public int crBackColor;
        public int lcid;
        public int dwReserved;
        public short sStyle;
        public short wKerning;
        public byte bUnderlineType;
        public byte bAnimation;
        public byte bRevAuthor;
        public byte bReserved1;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref CHARFORMAT2 format);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref Point point);
}