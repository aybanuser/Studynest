using Avalonia;
using Avalonia.Media;

namespace StudyNest.Linux.Theme;

/// <summary>
/// The app's colors in one place (same purple family as the Windows version's ModernTheme).
/// NOTE: "Color" alone means System.Drawing.Color in this project (see the csproj), so Avalonia's
/// color type is always written as Avalonia.Media.Color.
/// </summary>
internal static class Palette
{
    public static Avalonia.Media.Color Rgb(byte r, byte g, byte b, byte a = 255) =>
        Avalonia.Media.Color.FromArgb(a, r, g, b);

    private static SolidColorBrush Solid(Avalonia.Media.Color color) => new(color);

    // ---- colors (used for gradients) ----
    public static readonly Avalonia.Media.Color InkColor = Rgb(46, 42, 82);
    public static readonly Avalonia.Media.Color PrimaryColor = Rgb(94, 81, 183);
    public static readonly Avalonia.Media.Color LavenderColor = Rgb(245, 242, 255);
    public static readonly Avalonia.Media.Color HighlightColor = Rgb(255, 236, 153);

    public static readonly Avalonia.Media.Color[] CardTopColors =
        [Rgb(241, 238, 255), Rgb(247, 236, 255), Rgb(255, 239, 244)];
    public static readonly Avalonia.Media.Color[] CardBottomColors =
        [Rgb(229, 225, 252), Rgb(236, 223, 252), Rgb(251, 224, 235)];
    public static readonly Avalonia.Media.Color[] CardAccentColors =
        [Rgb(94, 81, 183), Rgb(171, 104, 214), Rgb(232, 96, 134)];

    // ---- brushes ----
    public static readonly IBrush Ink = Solid(InkColor);
    public static readonly IBrush Muted = Solid(Rgb(128, 124, 156));
    public static readonly IBrush Primary = Solid(PrimaryColor);
    public static readonly IBrush PrimaryHover = Solid(Rgb(112, 99, 200));
    public static readonly IBrush Shell = Solid(Rgb(91, 78, 177));
    public static readonly IBrush Lavender = Solid(LavenderColor);
    public static readonly IBrush LavenderDeep = Solid(Rgb(236, 231, 252));
    public static readonly IBrush LavenderPressed = Solid(Rgb(226, 220, 248));
    public static readonly IBrush Line = Solid(Rgb(232, 227, 246));
    public static readonly IBrush SidebarText = Solid(Rgb(214, 210, 240));
    public static readonly IBrush SidebarHover = Solid(Rgb(255, 255, 255, 30));
    public static readonly IBrush SidebarActive = Solid(Rgb(255, 255, 255, 52));
    public static readonly IBrush Glass = Solid(Rgb(255, 255, 255, 56));
    public static readonly IBrush GlassHover = Solid(Rgb(255, 255, 255, 84));
    public static readonly IBrush Danger = Solid(Rgb(200, 70, 100));
    public static readonly IBrush DangerHover = Solid(Rgb(180, 55, 85));
    public static readonly IBrush White = Brushes.White;
    public static readonly IBrush Transparent = Brushes.Transparent;
    public static readonly IBrush CanvasBackground = Solid(Rgb(252, 253, 255));
    public static readonly IBrush ToastLink = Solid(Rgb(196, 181, 253));

    /// <summary>The yellow marker color behind highlighted text.</summary>
    public static readonly IBrush Highlight = Solid(HighlightColor);

    public static readonly IBrush[] CardAccents = CardAccentColors.Select(c => (IBrush)Solid(c)).ToArray();
    public static readonly IBrush[] CardSoft = CardBottomColors.Select(c => (IBrush)Solid(c)).ToArray();

    /// <summary>Soft purple shadow around the big purple shell.</summary>
    public static readonly BoxShadows ShellShadow = new(new BoxShadow
    {
        OffsetX = 0,
        OffsetY = 12,
        Blur = 32,
        Spread = 0,
        Color = Rgb(46, 42, 82, 70)
    });

    /// <summary>Top-to-bottom gradient between two colors (page cards, study cards).</summary>
    public static IBrush Gradient(Avalonia.Media.Color top, Avalonia.Media.Color bottom)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative)
        };
        brush.GradientStops.Add(new GradientStop { Color = top, Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = bottom, Offset = 1 });
        return brush;
    }

    /// <summary>The lavender-to-pink gradient behind the purple shell.</summary>
    public static IBrush WindowBackground()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative)
        };
        brush.GradientStops.Add(new GradientStop { Color = Rgb(236, 231, 255), Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = Rgb(226, 214, 250), Offset = 0.55 });
        brush.GradientStops.Add(new GradientStop { Color = Rgb(246, 222, 243), Offset = 1 });
        return brush;
    }
}
