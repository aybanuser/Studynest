using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using StudyNest.Linux.Theme;
using StudyNest.Models;

namespace StudyNest.Linux.Editor;

/// <summary>
/// Tells the editor how to DRAW the page's marks: bold and italic change the font, underline adds a line,
/// highlight paints its saved background color. The text stays plain; marks only change how it looks.
/// </summary>
internal sealed class MarkColorizer : DocumentColorizingTransformer
{
    private readonly Func<IReadOnlyList<Mark>> getMarks;

    public MarkColorizer(Func<IReadOnlyList<Mark>> getMarks)
    {
        this.getMarks = getMarks;
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        var lineStart = line.Offset;
        var lineEnd = line.EndOffset;

        foreach (var mark in getMarks())
        {
            // Only the part of the mark that lies on this line.
            var start = Math.Max(mark.Start, lineStart);
            var end = Math.Min(mark.End, lineEnd);
            if (end <= start) continue;

            var type = mark.Type;
            ChangeLinePart(start, end, element => Apply(element, type, mark.ColorArgb));
        }
    }

    private static void Apply(VisualLineElement element, MarkType type, int? colorArgb)
    {
        var properties = element.TextRunProperties;
        switch (type)
        {
            case MarkType.Bold:
            {
                // Keep whatever style is already there (e.g. italic), only add bold.
                var face = properties.Typeface;
                properties.SetTypeface(new Typeface(face.FontFamily, face.Style, FontWeight.Bold, face.Stretch));
                break;
            }
            case MarkType.Italic:
            {
                var face = properties.Typeface;
                properties.SetTypeface(new Typeface(face.FontFamily, FontStyle.Italic, face.Weight, face.Stretch));
                break;
            }
            case MarkType.Underline:
                properties.SetTextDecorations(TextDecorations.Underline);
                break;
            case MarkType.Highlight:
                var color = colorArgb is { } argb
                    ? Avalonia.Media.Color.FromUInt32(unchecked((uint)argb))
                    : Palette.HighlightColor;
                properties.SetBackgroundBrush(new SolidColorBrush(color));
                break;
        }
    }
}
