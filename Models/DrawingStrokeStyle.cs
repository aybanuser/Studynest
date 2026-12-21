namespace StudyNest.Models;

public enum DrawingToolType
{
    Pen,
    Marker,
    Highlighter,
    Eraser
}

public sealed record DrawingStrokeStyle(
    int ColorArgb,
    double Thickness,
    DrawingToolType Type = DrawingToolType.Pen);
