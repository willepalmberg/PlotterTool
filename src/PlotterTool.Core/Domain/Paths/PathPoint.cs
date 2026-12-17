namespace PlotterTool.Core.Domain.Paths
{
    /// <summary>
    /// En punkt i en banbana med metadata.
    /// </summary>
    public readonly record struct PathPoint(float X, float Y, bool IsOnCurve = true)
    {
        public static implicit operator (float X, float Y)(PathPoint p) => (p.X, p.Y);
    }
}