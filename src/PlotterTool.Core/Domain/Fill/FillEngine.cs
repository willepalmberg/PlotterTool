using PlotterTool.Core.Domain.Shapes;
using SkiaSharp;
using System.Collections.Generic;

namespace PlotterTool.Core.Domain.Fill
{
    /// <summary>
    /// Huvudmotor för fyllningsgenerering - konverterar former till fyllningsbanor.
    /// </summary>
    public static class FillEngine
    {
        // Keeps G-code size sane if someone sets a tiny spacing on a huge shape
        internal const int MaxLines = 4000;

        /// <summary>
        /// Genererar fyllningsbanor för en form.
        /// </summary>
        public static List<List<SKPoint>> GenerateFillPaths(ShapeObject s)
        {
            if (s.Fill == FillMode.None)
                return new List<List<SKPoint>>();

            // Flattened closed contours (outer + holes) in world space
            var contours = GetWorldContours(s);
            if (contours.Count == 0) return new List<List<SKPoint>>();

            float minX = contours.Min(c => c.Min(p => p.X)), maxX = contours.Max(c => c.Max(p => p.X));
            float minY = contours.Min(c => c.Min(p => p.Y)), maxY = contours.Max(c => c.Max(p => p.Y));
            var diag = MathF.Sqrt((maxX - minX) * (maxX - minX) + (maxY - minY) * (maxY - minY));

            var pen = Math.Max(s.PenWidth, 0.05f);
            var spacing = Math.Max(Math.Max(s.FillSpacing, 0.05f), diag / MaxLines);

            try
            {
                return s.Fill switch
                {
                    FillMode.Scanline => FillPatterns.GenerateScanlines(contours, spacing, s.FillAngle, pen),
                    FillMode.Crosshatch => FillPatterns.GenerateScanlines(contours, spacing, s.FillAngle, pen)
                        .Concat(FillPatterns.GenerateScanlines(contours, spacing, s.FillAngle + 90f, pen))
                        .ToList(),
                    FillMode.Concentric => FillPatterns.GenerateConcentric(contours, spacing, pen, MaxLines),
                    FillMode.Inset => FillPatterns.GenerateConcentric(contours, spacing, pen, Math.Max(1, s.InsetCount)),
                    FillMode.Triangles => FillPatterns.GenerateScanlines(contours, spacing, s.FillAngle, pen)
                        .Concat(FillPatterns.GenerateScanlines(contours, spacing, s.FillAngle + 60f, pen))
                        .Concat(FillPatterns.GenerateScanlines(contours, spacing, s.FillAngle + 120f, pen))
                        .ToList(),
                    FillMode.Wave or FillMode.Zigzag or FillMode.Dots or FillMode.Stipple or
                    FillMode.Honeycomb or FillMode.Spiral or FillMode.Radial or FillMode.Hilbert
                        => FillPatterns.GeneratePattern(s.Fill, contours, spacing, s.FillAngle, pen),
                    _ => new List<List<SKPoint>>()
                };
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Fill failed: " + ex);
                return new List<List<SKPoint>>();
            }
        }

        /// <summary>
        /// Hämtar världskonturer för en form (med rotation applicerad).
        /// </summary>
        internal static List<SKPoint[]> GetWorldContours(ShapeObject s)
        {
            var result = new List<SKPoint[]>();
            var m = SKMatrix.CreateRotationDegrees(s.Rotation, s.Center.X, s.Center.Y);

            static SKPoint[] CleanContour(System.Collections.Generic.IEnumerable<SKPoint> raw, SKMatrix mat)
            {
                var cleaned = new List<SKPoint>();
                foreach (var p in raw)
                {
                    var wp = mat.MapPoint(p);
                    if (cleaned.Count == 0 || SKPoint.DistanceSquared(cleaned[^1], wp) > 1e-8f)
                        cleaned.Add(wp);
                }

                if (cleaned.Count > 1 && SKPoint.DistanceSquared(cleaned[0], cleaned[^1]) < 1e-8f)
                    cleaned.RemoveAt(cleaned.Count - 1);

                return cleaned.ToArray();
            }

            if (s.IsPath)
            {
                foreach (var c in s.ToSKContours())
                {
                    var pts = CleanContour(c, m);
                    if (pts.Length >= 3)
                        result.Add(pts);
                }
            }
            else
            {
                var r = s.ToSKRect();
                // Use true SKPath for shapes with curves (roundrect, circle)
                using var builder = new SKPathBuilder();
                switch (s.ShapeType)
                {
                    case ShapeType.Rect:
                        builder.AddRect(r);
                        break;
                    case ShapeType.RoundRect:
                        var rad = System.Math.Min(s.Radius, System.Math.Min(r.Width, r.Height) / 2f);
                        builder.AddRoundRect(r, rad, rad);
                        break;
                    case ShapeType.Circle:
                        builder.AddOval(r);
                        break;
                    case ShapeType.Triangle:
                        builder.MoveTo(r.Left, r.Bottom);
                        builder.LineTo(r.Right, r.Bottom);
                        builder.LineTo(r.MidX, r.Top);
                        builder.Close();
                        break;
                }
                using var path = builder.Detach();
                if (s.Rotation != 0f)
                    path.Transform(m);
                result.AddRange(FillPathUtils.ExtractContoursFromPath(path));
            }

            return result;
        }
    }
}