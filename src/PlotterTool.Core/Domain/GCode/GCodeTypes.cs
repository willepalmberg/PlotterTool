using System.Collections.Generic;

namespace PlotterTool.Core.Domain.GCode
{
    /// <summary>
    /// Ursprungs hörn för G-kod koordinatsystem.
    /// </summary>
    public enum OriginCorner
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight
    }

    /// <summary>
    /// Inställningar för G-kod generering.
    /// </summary>
    public class GCodeSettings
    {
        public float BedWidth { get; set; } = 200;
        public float BedHeight { get; set; } = 200;
        public float DrawFeed { get; set; } = 1000;
        public float TravelFeed { get; set; } = 3000;
        public string PenUpCmd { get; set; } = "M3 S0";
        public string PenDownCmd { get; set; } = "M3 S1000";
        public OriginCorner Origin { get; set; } = OriginCorner.BottomLeft;
    }

    /// <summary>
    /// En enskild G-code-rad med metadata för visning.
    /// </summary>
    public class GCodeLine
    {
        public int Index { get; set; }
        public string Cmd { get; set; } = "";
        public string XPre { get; set; } = "";
        public string XNum { get; set; } = "";
        public string YPre { get; set; } = "";
        public string YNum { get; set; } = "";
        public string Rest { get; set; } = "";
        public string Comment { get; set; } = "";
        public bool IsSelected { get; set; }
        public bool IsTravel { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Z { get; set; }
        public float Feed { get; set; }

        // Brush properties for syntax highlighting (UI only, not serialized)
        public string CmdBrush { get; set; } = "White";
        public string XBrush { get; set; } = "White";
        public string YBrush { get; set; } = "White";
        public string RestBrush { get; set; } = "White";
        public string FeedBrush { get; set; } = "White";
        public string CommentBrush { get; set; } = "Gray";
    }

    /// <summary>
    /// Statistik för genererad G-kod.
    /// </summary>
    public class GCodeStats
    {
        public string Icon { get; set; } = "";
        public string Label { get; set; } = "";
        public string Value { get; set; } = "";
    }

    /// <summary>
    /// En punkt i G-kod banan (för visualisering).
    /// </summary>
    public readonly record struct GCodePoint(float X, float Y, bool IsDraw, float Feed)
    {
        public static implicit operator (float X, float Y)(GCodePoint p) => (p.X, p.Y);
    }

    /// <summary>
    /// Samling av G-kod segment (draw/travel).
    /// </summary>
    public class GCodeSegment
    {
        public List<GCodePoint> Points { get; } = new();
        public bool IsDraw { get; set; }
        public float Feed { get; set; }
    }

    /// <summary>
    /// Hela G-kod resultatet med segment och statistik.
    /// </summary>
    public class GCodeResult
    {
        public List<GCodeSegment> DrawSegments { get; } = new();
        public List<GCodeSegment> TravelSegments { get; } = new();
        public List<GCodeLine> Lines { get; set; } = new();
        public float TotalDrawLength { get; set; }
        public float TotalTravelLength { get; set; }
        public float EstimatedTime { get; set; }
        public int TotalLines { get; set; }
        public float BoundsMinX { get; set; }
        public float BoundsMinY { get; set; }
        public float BoundsMaxX { get; set; }
        public float BoundsMaxY { get; set; }
    }
}