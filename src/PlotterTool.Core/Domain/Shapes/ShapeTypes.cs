using SkiaSharp;
using System.Collections.Generic;

namespace PlotterTool.Core.Domain.Shapes
{
    /// <summary>
    /// Formtyper som stöds av editorn.
    /// </summary>
    public enum ShapeType
    {
        Rect,
        RoundRect,
        Circle,
        Triangle,
        Path,
        Text
    }

    /// <summary>
    /// Fyllningslägen för former.
    /// </summary>
    public enum FillMode
    {
        None,
        Scanline,
        Crosshatch,
        Concentric,
        Inset,
        Triangles,
        Wave,
        Zigzag,
        Dots,
        Stipple,
        Honeycomb,
        Spiral,
        Radial,
        Hilbert
    }

    /// <summary>
    /// En punkt i en banbana (för G-code och sökvägar).
    /// </summary>
    public readonly record struct PathPoint(float X, float Y)
    {
        public static implicit operator SKPoint(PathPoint p) => new(p.X, p.Y);
        public static implicit operator PathPoint(SKPoint p) => new(p.X, p.Y);
    }

    /// <summary>
    /// Justeringstyper för formautlinjering.
    /// </summary>
    public enum AlignType
    {
        Left,
        CenterHorizontal,
        Right,
        Top,
        CenterVertical,
        Bottom
    }

    /// <summary>
    /// Fördelnings typer.
    /// </summary>
    public enum DistributeType
    {
        Horizontal,
        Vertical
    }

    /// <summary>
    /// Ordningstyper (Z-index).
    /// </summary>
    public enum OrderType
    {
        BringToFront,
        BringForward,
        SendBackward,
        SendToBack
    }

    /// <summary>
    /// Matchstorlekstyper.
    /// </summary>
    public enum MatchSizeType
    {
        Width,
        Height,
        Both
    }

    /// <summary>
    /// Böjningstyp för text på bana.
    /// </summary>
    public enum TextPathMode
    {
        None,
        AlongPath
    }

    /// <summary>
    /// Editor-läge: Editor eller G-code.
    /// </summary>
    public enum EditorMode
    {
        Editor,
        GCode
    }
}