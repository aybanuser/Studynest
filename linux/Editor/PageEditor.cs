using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using StudyNest.Linux.Controls;
using StudyNest.Linux.Dialogs;
using StudyNest.Linux.Theme;
using StudyNest.Models;

namespace StudyNest.Linux.Editor;

/// <summary>The note editor with a transparent drawing layer over the text area.</summary>
internal sealed class PageEditor : Border
{
    private const char LegacyDrawingPlaceholder = '\u200B';

    private readonly PageNote page;
    private readonly TextEditor editor;
    private readonly DrawingCanvas drawingCanvas;
    private List<List<System.Drawing.Point>> originalStrokes = [];
    private List<DrawingStrokeStyle> originalStrokeStyles = [];
    private bool isDrawingMode;
    private int pendingOffset = -1;
    private readonly HashSet<MarkType> pending = [];
    private int highlightColorArgb = unchecked((int)0xFFFFEC99);
    private int pendingHighlightColorArgb = unchecked((int)0xFFFFEC99);

    public event Action? Changed;
    public event Action? FormattingChanged;
    public event Action? StateChanged;
    public event Action<bool>? DrawingModeChanged;
    public event Action<DrawingToolType>? DrawingToolChanged;

    public TextEditor Editor => editor;

    public PageEditor(PageNote page)
    {
        this.page = page;
        var text = RemoveLegacyDrawingPlaceholders(page.Content.Replace("\r\n", "\n"));
        page.Content = text;

        editor = new TextEditor
        {
            Document = new TextDocument(text),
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
        editor.AddHandler(KeyDownEvent, OnEditorKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        var drawings = FlattenDrawings(page.Drawings);
        drawingCanvas = new DrawingCanvas(drawings.Strokes, drawings.Styles)
        {
            TransparentBackground = true,
            IsDrawingEnabled = false,
            IsHitTestVisible = false,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch
        };
        drawingCanvas.Changed += (_, _) =>
        {
            SaveOverlayStrokes();
            page.UpdatedAt = DateTime.Now;
            Changed?.Invoke();
        };

        var layers = new Grid();
        layers.Children.Add(editor);
        layers.Children.Add(drawingCanvas);

        Background = Palette.White;
        BorderBrush = Palette.Line;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(22);
        Padding = new Thickness(24, 20, 20, 16);
        ClipToBounds = true;
        Child = layers;
    }

    public void FocusEditor() => editor.TextArea.Focus();

    public void BeginDrawing()
    {
        if (isDrawingMode) return;
        originalStrokes = CloneStrokes(drawingCanvas.Strokes);
        originalStrokeStyles = drawingCanvas.StrokeStyles.ToList();
        SetDrawingMode(true);
    }

    public int HighlightColorArgb => highlightColorArgb;
    public DrawingToolType ActiveDrawingTool => drawingCanvas.ActiveTool;

    public void SetDrawingTool(DrawingToolType tool)
    {
        drawingCanvas.ActiveTool = tool;
        DrawingToolChanged?.Invoke(tool);
    }

    public void SetPenColor(int colorArgb) => drawingCanvas.PenColorArgb = colorArgb;

    public void SetPenThickness(double thickness) =>
        drawingCanvas.PenThickness = Math.Clamp(thickness, 1, 24);

    public void SetHighlightColor(int colorArgb)
    {
        highlightColorArgb = colorArgb;
        pendingHighlightColorArgb = colorArgb;

        var start = editor.SelectionLength > 0
            ? editor.SelectionStart
            : Math.Max(0, editor.CaretOffset - 1);
        var length = editor.SelectionLength > 0 ? editor.SelectionLength : 1;
        if (start >= editor.Document.TextLength ||
            !MarkOps.IsCovered(page.Marks, MarkType.Highlight, start, length))
        {
            StateChanged?.Invoke();
            return;
        }

        MarkOps.SetRange(page.Marks, MarkType.Highlight, start, length, true, colorArgb);
        page.UpdatedAt = DateTime.Now;
        editor.TextArea.TextView.Redraw();
        Changed?.Invoke();
        FormattingChanged?.Invoke();
        StateChanged?.Invoke();
    }

    public bool IsOn(MarkType type)
    {
        var length = editor.SelectionLength;
        if (length > 0)
            return MarkOps.IsCovered(page.Marks, type, editor.SelectionStart, length);

        if (pending.Contains(type)) return true;
        var caret = editor.CaretOffset;
        return caret > 0 && MarkOps.IsCovered(page.Marks, type, caret - 1, 1);
    }

    public void Toggle(MarkType type)
    {
        var length = editor.SelectionLength;
        if (length > 0)
        {
            var turnOn = !MarkOps.IsCovered(page.Marks, type, editor.SelectionStart, length);
            MarkOps.SetRange(page.Marks, type, editor.SelectionStart, length, turnOn,
                type == MarkType.Highlight ? highlightColorArgb : null);
            page.UpdatedAt = DateTime.Now;
            editor.TextArea.TextView.Redraw();
            Changed?.Invoke();
            FormattingChanged?.Invoke();
            StateChanged?.Invoke();
            return;
        }

        if (!pending.Remove(type))
        {
            pending.Add(type);
            if (type == MarkType.Highlight) pendingHighlightColorArgb = highlightColorArgb;
        }
        pendingOffset = editor.CaretOffset;
        StateChanged?.Invoke();
    }

    private void SetDrawingMode(bool active)
    {
        isDrawingMode = active;
        drawingCanvas.IsDrawingEnabled = active;
        drawingCanvas.IsHitTestVisible = active;
        DrawingModeChanged?.Invoke(active);
        if (active) drawingCanvas.Focus();
        else editor.TextArea.Focus();
    }

    public void FinishDrawing()
    {
        SaveOverlayStrokes();
        page.UpdatedAt = DateTime.Now;
        SetDrawingMode(false);
        Changed?.Invoke();
    }

    public void CancelDrawing()
    {
        drawingCanvas.Strokes.Clear();
        drawingCanvas.Strokes.AddRange(CloneStrokes(originalStrokes));
        drawingCanvas.StrokeStyles.Clear();
        drawingCanvas.StrokeStyles.AddRange(originalStrokeStyles);
        drawingCanvas.Redraw();
        SaveOverlayStrokes();
        page.UpdatedAt = DateTime.Now;
        SetDrawingMode(false);
        Changed?.Invoke();
    }

    private void SaveOverlayStrokes()
    {
        var savedPairs = drawingCanvas.Strokes
            .Select((stroke, index) => (stroke, index))
            .Where(pair => pair.stroke.Count > 0)
            .ToList();
        var strokes = savedPairs
            .Select(pair => new List<System.Drawing.Point>(pair.stroke))
            .ToList();
        if (strokes.Count == 0)
        {
            page.Drawings.Clear();
            return;
        }

        var drawing = page.Drawings.FirstOrDefault() ?? new DrawingBlock();
        drawing.Strokes = strokes;
        drawing.StrokeStyles = savedPairs
            .Select(pair => drawingCanvas.StrokeStyles[pair.index])
            .ToList();
        drawing.Location = new System.Drawing.Point(0, 0);
        drawing.Size = new System.Drawing.Size(
            Math.Max(1, (int)drawingCanvas.Bounds.Width),
            Math.Max(1, (int)drawingCanvas.Bounds.Height));
        page.Drawings.Clear();
        page.Drawings.Add(drawing);
    }

    private static (List<List<System.Drawing.Point>> Strokes, List<DrawingStrokeStyle> Styles) FlattenDrawings(
        IEnumerable<DrawingBlock> drawings)
    {
        var strokes = new List<List<System.Drawing.Point>>();
        var styles = new List<DrawingStrokeStyle>();
        foreach (var drawing in drawings)
        {
            for (var index = 0; index < drawing.Strokes.Count; index++)
            {
                var stroke = drawing.Strokes[index];
                if (stroke.Count == 0) continue;
                strokes.Add(new List<System.Drawing.Point>(stroke));
                styles.Add(index < drawing.StrokeStyles.Count
                    ? drawing.StrokeStyles[index]
                    : DefaultStrokeStyle);
            }
        }
        return (strokes, styles);
    }

    private static DrawingStrokeStyle DefaultStrokeStyle =>
        new(System.Drawing.Color.FromArgb(75, 92, 207).ToArgb(), 3);

    private string RemoveLegacyDrawingPlaceholders(string content)
    {
        var clean = new StringBuilder(content.Length);
        foreach (var character in content)
        {
            if (character == LegacyDrawingPlaceholder)
                MarkOps.Shift(page.Marks, clean.Length, 1, 0);
            else
                clean.Append(character);
        }
        return clean.ToString();
    }

    public async void ExportDrawing()
    {
        if (TopLevel.GetTopLevel(this) is not Window window)
            throw new InvalidOperationException("The drawing layer is not attached to a window.");

        try
        {
            var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save drawing as PNG",
                SuggestedFileName = "drawing",
                DefaultExtension = "png",
                FileTypeChoices = [new FilePickerFileType("PNG image") { Patterns = ["*.png"] }]
            });
            if (file is null) return;

            var path = file.Path.LocalPath;
            if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) path += ".png";

            var width = Math.Max(1, (int)drawingCanvas.Bounds.Width);
            var height = Math.Max(1, (int)drawingCanvas.Bounds.Height);
            using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
            bitmap.Render(drawingCanvas);
            bitmap.Save(path);
        }
        catch (Exception ex)
        {
            await AppDialogs.MessageAsync(window, "Couldn't save the image", ex.Message);
        }
    }

    public void UndoDrawingLine() => drawingCanvas.UndoLine();

    public void ClearDrawing() => drawingCanvas.Clear();

    private void OnDocumentChanged(object? sender, DocumentChangeEventArgs e)
    {
        MarkOps.Shift(page.Marks, e.Offset, e.RemovalLength, e.InsertionLength);

        if (e.RemovalLength == 0 && e.InsertionLength > 0 && pending.Count > 0)
        {
            foreach (var type in pending)
                MarkOps.SetRange(page.Marks, type, e.Offset, e.InsertionLength, true,
                    type == MarkType.Highlight ? pendingHighlightColorArgb : null);
            pendingOffset = e.Offset + e.InsertionLength;
        }
        else
        {
            pending.Clear();
        }

        page.Content = editor.Document.Text;
        page.UpdatedAt = DateTime.Now;
        editor.TextArea.TextView.Redraw();
        Changed?.Invoke();
        StateChanged?.Invoke();
    }

    private void OnCaretMoved(object? sender, EventArgs e)
    {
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
        if (type is not { } mark) return;

        Toggle(mark);
        e.Handled = true;
    }

    private static List<List<System.Drawing.Point>> CloneStrokes(IEnumerable<List<System.Drawing.Point>> strokes) =>
        strokes.Select(stroke => new List<System.Drawing.Point>(stroke)).ToList();
}
