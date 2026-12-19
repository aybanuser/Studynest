using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using StudyNest.Linux.Controls;
using StudyNest.Linux.Theme;

namespace StudyNest.Linux.Dialogs;

/// <summary>
/// Popup window for drawing. Show it with ShowDialog&lt;bool&gt;; if the result is true, read Strokes.
/// The window works on a COPY of the strokes, so "Save" decides whether the changes are kept.
/// </summary>
internal sealed class DrawingDialog : Window
{
    private readonly DrawingCanvas canvas;

    /// <summary>The strokes the user chose to keep (only changes when Save is pressed).</summary>
    public List<List<System.Drawing.Point>> Strokes { get; private set; }

    public DrawingDialog(List<List<System.Drawing.Point>> existingStrokes)
    {
        Strokes = existingStrokes;

        Title = "Drawing block";
        Width = 700;
        Height = 540;
        MinWidth = 480;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Palette.White;

        var copy = existingStrokes.Select(stroke => new List<System.Drawing.Point>(stroke)).ToList();
                canvas = new DrawingCanvas(copy);
        var frame = new Border
        {
            CornerRadius = new CornerRadius(16),
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(16, 16, 16, 8),
            ClipToBounds = true,
            Child = canvas
        };

        var save = new PillButton("Save", null, PillStyle.Filled, 36);
        var undo = new PillButton("Undo line", null, PillStyle.Soft, 36);
        var clear = new PillButton("Clear drawing", null, PillStyle.Soft, 36);
        var export = new PillButton("Save as PNG", null, PillStyle.Soft, 36);
        var cancel = new PillButton("Cancel", null, PillStyle.Outline, 36);

        save.Click += (_, _) =>
        {
            Strokes = canvas.Strokes.Where(stroke => stroke.Count > 0)
                .Select(stroke => new List<System.Drawing.Point>(stroke)).ToList();
            Close(true);
        };
        undo.Click += (_, _) => canvas.UndoLine();
        clear.Click += (_, _) => canvas.Clear();
        export.Click += (_, _) => ExportPng();
        cancel.Click += (_, _) => Close(false);

        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(16, 4, 16, 16)
        };
        bar.Children.Add(save);
        bar.Children.Add(undo);
        bar.Children.Add(clear);
        bar.Children.Add(export);
        bar.Children.Add(cancel);
        Grid.SetRow(bar, 1);

        var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        root.Children.Add(canvas);
        root.Children.Add(bar);
        Content = root;
    }

    /// <summary>"Save as PNG": picks a file and writes the canvas as an image.</summary>
    private async void ExportPng()
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save drawing as PNG",
                SuggestedFileName = "drawing",
                DefaultExtension = "png",
                FileTypeChoices = [new FilePickerFileType("PNG image") { Patterns = ["*.png"] }]
            });
            if (file is null) return; // cancelled

            var path = file.Path.LocalPath;
            if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) path += ".png";

            var width = Math.Max(1, (int)canvas.Bounds.Width);
            var height = Math.Max(1, (int)canvas.Bounds.Height);
            using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
            bitmap.Render(canvas);
            bitmap.Save(path);
        }
        catch (Exception ex)
        {
            await AppDialogs.MessageAsync(this, "Couldn't save the image", ex.Message);
        }
    }
}
