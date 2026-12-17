using SkiaSharp;
using System.Collections.Generic;

namespace PlotterTool.Core.Domain.Paths
{
    /// <summary>
    /// Representerar en form för plottering (olika från ShapeObject - mer low-level).
    /// </summary>
    public class PlotShape
    {
        public List<List<PathPoint>> Contours { get; } = new();
        public SKRect Bounds { get; private set; }

        public void AddContour(IEnumerable<PathPoint> points)
        {
            Contours.Add(new List<PathPoint>(points));
            UpdateBounds();
        }

        public void AddContour(params PathPoint[] points)
        {
            Contours.Add(new List<PathPoint>(points));
            UpdateBounds();
        }

        private void UpdateBounds()
        {
            if (Contours.Count == 0)
            {
                Bounds = SKRect.Empty;
                return;
            }

            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;

            foreach (var contour in Contours)
            {
                foreach (var p in contour)
                {
                    if (p.X < minX) minX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y > maxY) maxY = p.Y;
                }
            }

            Bounds = new SKRect(minX, minY, maxX, maxY);
        }

        public void Transform(SKMatrix matrix)
        {
            foreach (var contour in Contours)
            {
                for (int i = 0; i < contour.Count; i++)
                {
                    var p = contour[i];
                    var tp = matrix.MapPoint(new SKPoint(p.X, p.Y));
                    contour[i] = new PathPoint(tp.X, tp.Y, p.IsOnCurve);
                }
            }
            UpdateBounds();
        }
    }
}