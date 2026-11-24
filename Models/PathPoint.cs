namespace PlotterTool.Models
{
    // Används i en lista för att bilda en linje med plera punkter för Gcode
    public class PathPoint
    {
        public float X { get; set; }
        public float Y { get; set; }
        public bool PenChanged { get; set; }
        public bool PenDown { get; set; }
    }
}
