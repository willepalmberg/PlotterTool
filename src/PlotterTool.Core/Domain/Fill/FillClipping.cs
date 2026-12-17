using SkiaSharp;
using System.Collections.Generic;

namespace PlotterTool.Core.Domain.Fill
{
    /// <summary>
    /// Klippningshjälpare för fyllningsmönster (exporterade för testbarhet).
    /// </summary>
    public static class FillClipping
    {
        /// <summary>
        /// Inskrinker konturer med pen/2 så att yttersta bläck stannar inom konturen.
        /// Fallback till originalkonturer om formen är tyngre än pennan.
        /// </summary>
        public static List<SKPoint[]> InsetContours(List<SKPoint[]> contours, float pen)
        {
            using var rawBuilder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            foreach (var c in contours)
                rawBuilder.AddPoly(c);

            using var raw = rawBuilder.Detach();
            using var simple = raw.Simplify() ?? new SKPath(raw);
            using var eroded = FillPathUtils.ErodePath(simple, pen / 2f);
            if (eroded == null) return contours;

            var polys = FillPathUtils.ExtractClosedPolys(eroded);
            if (polys.Count == 0) return contours;

            return polys.Select(p => p.GetRange(0, p.Count - 1).ToArray()).ToList();
        }

        /// <summary>
        /// Bygger kantlista från polygontregion.
        /// </summary>
        public static List<(SKPoint a, SKPoint b)> BuildEdges(List<SKPoint[]> region)
        {
            var edges = new List<(SKPoint a, SKPoint b)>();
            foreach (var poly in region)
                for (int i = 0; i < poly.Length; i++)
                {
                    var a = poly[i];
                    var b = poly[(i + 1) % poly.Length];
                    if (SKPoint.DistanceSquared(a, b) > 1e-10f)
                        edges.Add((a, b));
                }

            return edges;
        }

        /// <summary>
        /// Even-odd punkt-i-polygon test.
        /// </summary>
        public static bool InsideEvenOdd(List<(SKPoint a, SKPoint b)> edges, float px, float py)
        {
            bool inside = false;
            foreach (var (a, b) in edges)
                if ((a.Y > py) != (b.Y > py) &&
                    px < a.X + (py - a.Y) * (b.X - a.X) / (b.Y - a.Y))
                    inside = !inside;

            return inside;
        }

        /// <summary>
        /// Klipper en polylin mot kanter, håller segment vars mittenpunkter ligger inom.
        /// Sammanfogar på varandra följande segment så pennan stannar nere.
        /// </summary>
        public static void ClipPolyline(
            List<SKPoint> line, List<(SKPoint a, SKPoint b)> edges, List<List<SKPoint>> output)
        {
            List<SKPoint>? cur = null;
            var ts = new List<float>();

            void Flush()
            {
                if (cur != null && cur.Count >= 2) output.Add(cur);
                cur = null;
            }

            for (int i = 0; i + 1 < line.Count; i++)
            {
                var p = line[i];
                var q = line[i + 1];
                float dx = q.X - p.X, dy = q.Y - p.Y;
                float sMinX = System.Math.Min(p.X, q.X), sMaxX = System.Math.Max(p.X, q.X);
                float sMinY = System.Math.Min(p.Y, q.Y), sMaxY = System.Math.Max(p.Y, q.Y);

                ts.Clear();
                ts.Add(0f);

                foreach (var (a, b) in edges)
                {
                    if (System.Math.Max(a.X, b.X) < sMinX || System.Math.Min(a.X, b.X) > sMaxX ||
                        System.Math.Max(a.Y, b.Y) < sMinY || System.Math.Min(a.Y, b.Y) > sMaxY)
                        continue;

                    float ex = b.X - a.X, ey = b.Y - a.Y;
                    float den = dx * ey - dy * ex;
                    if (MathF.Abs(den) < 1e-12f) continue;

                    float t = ((a.X - p.X) * ey - (a.Y - p.Y) * ex) / den;
                    float u = ((a.X - p.X) * dy - (a.Y - p.Y) * dx) / den;
                    if (t > 0f && t < 1f && u >= 0f && u < 1f)
                        ts.Add(t);
                }

                ts.Add(1f);
                ts.Sort();

                for (int k = 0; k + 1 < ts.Count; k++)
                {
                    float t0 = ts[k], t1 = ts[k + 1];
                    if (t1 - t0 < 1e-6f) continue;

                    float tm = (t0 + t1) / 2f;
                    if (!InsideEvenOdd(edges, p.X + dx * tm, p.Y + dy * tm))
                    {
                        Flush();
                        continue;
                    }

                    var s0 = new SKPoint(p.X + dx * t0, p.Y + dy * t0);
                    var s1 = new SKPoint(p.X + dx * t1, p.Y + dy * t1);

                    if (cur != null && SKPoint.DistanceSquared(cur[^1], s0) > 1e-6f)
                        Flush();

                    cur ??= new List<SKPoint> { s0 };
                    cur.Add(s1);
                }
            }

            Flush();
        }
    }
}