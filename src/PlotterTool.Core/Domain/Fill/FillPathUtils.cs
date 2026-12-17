using SkiaSharp;
using System.Collections.Generic;

namespace PlotterTool.Core.Domain.Fill
{
    /// <summary>
    /// Hjälpmetoder för SKPath-manipulation och konturextraktion.
    /// </summary>
    internal static class FillPathUtils
    {
        private const int FlattenSteps = 8;
        private const float MinContourSize = 0.01f;
        private const float PointEpsilon = 1e-8f;

        /// <summary>
        /// Extraherar alla slutna konturer från en SKPath med korrekt winding.
        /// </summary>
        public static List<SKPoint[]> ExtractContoursFromPath(SKPath path)
        {
            var contours = new List<SKPoint[]>();
            List<SKPoint>? cur = null;

            void AddPoint(SKPoint p)
            {
                if (cur == null) return;
                if (cur.Count == 0 || SKPoint.DistanceSquared(cur[^1], p) > PointEpsilon)
                    cur.Add(p);
            }

            void Finish()
            {
                if (cur != null && cur.Count >= 3)
                {
                    float minX = cur.Min(p => p.X), maxX = cur.Max(p => p.X);
                    float minY = cur.Min(p => p.Y), maxY = cur.Max(p => p.Y);
                    if (maxX - minX > MinContourSize || maxY - minY > MinContourSize)
                    {
                        if (!IsClockwise(cur)) cur.Reverse(); // Ensure CCW for outer
                        cur.Add(cur[0]);
                        contours.Add(cur.ToArray());
                    }
                }
                cur = null;
            }

            using var it = path.CreateRawIterator();
            var pts = new SKPoint[4];
            SKPathVerb verb;

            while ((verb = it.Next(pts)) != SKPathVerb.Done)
            {
                switch (verb)
                {
                    case SKPathVerb.Move:
                        Finish();
                        cur = new List<SKPoint> { pts[0] };
                        break;
                    case SKPathVerb.Line:
                        AddPoint(pts[1]);
                        break;
                    case SKPathVerb.Quad:
                        FlattenQuad(AddPoint, pts[0], pts[1], pts[2]);
                        break;
                    case SKPathVerb.Conic:
                        {
                            var w = it.ConicWeight();
                            FlattenConic(AddPoint, pts[0], pts[1], pts[2], w);
                            break;
                        }
                    case SKPathVerb.Cubic:
                        FlattenCubic(AddPoint, pts[0], pts[1], pts[2], pts[3]);
                        break;
                    case SKPathVerb.Close:
                        Finish();
                        break;
                }
            }
            Finish();
            return contours;
        }

        /// <summary>
        /// Extraherar konturer med konsekvent CCW-winding för koncentrisk fyllning.
        /// </summary>
        public static List<List<SKPoint>> ExtractClosedPolysWithWinding(SKPath path)
        {
            var polys = new List<List<SKPoint>>();
            List<SKPoint>? cur = null;

            void AddPoint(SKPoint p)
            {
                if (cur == null) return;
                if (cur.Count == 0 || SKPoint.DistanceSquared(cur[^1], p) > PointEpsilon)
                    cur.Add(p);
            }

            void Finish()
            {
                if (cur != null)
                {
                    if (cur.Count > 1 && SKPoint.DistanceSquared(cur[0], cur[^1]) < PointEpsilon)
                        cur.RemoveAt(cur.Count - 1);

                    if (cur.Count >= 3)
                    {
                        float minX = cur.Min(p => p.X), maxX = cur.Max(p => p.X);
                        float minY = cur.Min(p => p.Y), maxY = cur.Max(p => p.Y);
                        if (maxX - minX > MinContourSize || maxY - minY > MinContourSize)
                        {
                            // Ensure consistent CCW winding for all concentric rings
                            if (!IsClockwise(cur)) cur.Reverse(); // Make CCW
                            cur.Add(cur[0]);
                            polys.Add(cur);
                        }
                    }
                }
                cur = null;
            }

            using var it = path.CreateRawIterator();
            var pts = new SKPoint[4];
            SKPathVerb verb;

            while ((verb = it.Next(pts)) != SKPathVerb.Done)
            {
                switch (verb)
                {
                    case SKPathVerb.Move:
                        Finish();
                        cur = new List<SKPoint> { pts[0] };
                        break;
                    case SKPathVerb.Line:
                        AddPoint(pts[1]);
                        break;
                    case SKPathVerb.Quad:
                        FlattenQuad(AddPoint, pts[0], pts[1], pts[2]);
                        break;
                    case SKPathVerb.Conic:
                        {
                            var w = it.ConicWeight();
                            FlattenConic(AddPoint, pts[0], pts[1], pts[2], w);
                            break;
                        }
                    case SKPathVerb.Cubic:
                        FlattenCubic(AddPoint, pts[0], pts[1], pts[2], pts[3]);
                        break;
                    case SKPathVerb.Close:
                        Finish();
                        break;
                }
            }
            Finish();
            return polys;
        }

        /// <summary>
        /// Extraherar konturer utan winding-justering (för klippning).
        /// </summary>
        public static List<List<SKPoint>> ExtractClosedPolys(SKPath path)
        {
            var polys = new List<List<SKPoint>>();
            List<SKPoint>? cur = null;

            void AddPoint(SKPoint p)
            {
                if (cur == null) return;
                if (cur.Count == 0 || SKPoint.DistanceSquared(cur[^1], p) > PointEpsilon)
                    cur.Add(p);
            }

            void Finish()
            {
                if (cur != null)
                {
                    if (cur.Count > 1 && SKPoint.DistanceSquared(cur[0], cur[^1]) < PointEpsilon)
                        cur.RemoveAt(cur.Count - 1);

                    if (cur.Count >= 3)
                    {
                        float minX = cur.Min(p => p.X), maxX = cur.Max(p => p.X);
                        float minY = cur.Min(p => p.Y), maxY = cur.Max(p => p.Y);
                        if (maxX - minX > MinContourSize || maxY - minY > MinContourSize)
                        {
                            cur.Add(cur[0]);
                            polys.Add(cur);
                        }
                    }
                }
                cur = null;
            }

            using var it = path.CreateRawIterator();
            var pts = new SKPoint[4];
            SKPathVerb verb;

            while ((verb = it.Next(pts)) != SKPathVerb.Done)
            {
                switch (verb)
                {
                    case SKPathVerb.Move:
                        Finish();
                        cur = new List<SKPoint> { pts[0] };
                        break;
                    case SKPathVerb.Line:
                        AddPoint(pts[1]);
                        break;
                    case SKPathVerb.Quad:
                        FlattenQuad(AddPoint, pts[0], pts[1], pts[2]);
                        break;
                    case SKPathVerb.Conic:
                        {
                            var w = it.ConicWeight();
                            FlattenConic(AddPoint, pts[0], pts[1], pts[2], w);
                            break;
                        }
                    case SKPathVerb.Cubic:
                        FlattenCubic(AddPoint, pts[0], pts[1], pts[2], pts[3]);
                        break;
                    case SKPathVerb.Close:
                        Finish();
                        break;
                }
            }
            Finish();
            return polys;
        }

        /// <summary>
        /// Eroderar en path med given distans (för inset/koncentrisk fyllning).
        /// Returnerar null om alla konturer är för små.
        /// </summary>
        public static SKPath? ErodePath(SKPath source, float distance)
        {
            if (distance <= 1e-4f)
                return new SKPath(source);

            // Check if any contour is too small to erode (would create full circles)
            bool hasValidContour = false;
            using var it = source.CreateRawIterator();
            var pts = new SKPoint[4];
            SKPathVerb verb;
            List<SKPoint>? cur = null;
            float minContourSize = float.MaxValue;

            while ((verb = it.Next(pts)) != SKPathVerb.Done)
            {
                switch (verb)
                {
                    case SKPathVerb.Move:
                        if (cur != null && cur.Count >= 3)
                        {
                            float size = GetContourSize(cur);
                            minContourSize = Math.Min(minContourSize, size);
                            if (size > distance * 2f) hasValidContour = true;
                        }
                        cur = new List<SKPoint> { pts[0] };
                        break;
                    case SKPathVerb.Line:
                    case SKPathVerb.Quad:
                    case SKPathVerb.Conic:
                    case SKPathVerb.Cubic:
                        if (cur != null) cur.Add(pts[pts.Length - 1]);
                        break;
                    case SKPathVerb.Close:
                        if (cur != null && cur.Count >= 3)
                        {
                            float size = GetContourSize(cur);
                            minContourSize = Math.Min(minContourSize, size);
                            if (size > distance * 2f) hasValidContour = true;
                        }
                        cur = null;
                        break;
                }
            }
            // Check final contour
            if (cur != null && cur.Count >= 3)
            {
                float size = GetContourSize(cur);
                minContourSize = Math.Min(minContourSize, size);
                if (size > distance * 2f) hasValidContour = true;
            }

            if (!hasValidContour)
                return null; // All contours too small, erosion would create artifacts

            using var strokePaint = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = distance * 2f,
                StrokeJoin = SKStrokeJoin.Round,
                StrokeCap = SKStrokeCap.Round
            };

            using var bandBuilder = new SKPathBuilder();
            if (!strokePaint.GetFillPath(source, bandBuilder))
                return null;

            using var rawBand = bandBuilder.Detach();
            if (rawBand.IsEmpty)
                return null;

            using var band = rawBand.Simplify() ?? new SKPath(rawBand);

            var eroded = source.Op(band, SKPathOp.Difference);
            if (eroded == null || eroded.IsEmpty)
            {
                eroded?.Dispose();
                return null;
            }

            var simplified = eroded.Simplify();
            if (simplified != null)
            {
                eroded.Dispose();
                return simplified;
            }

            return eroded;
        }

        private static float GetContourSize(List<SKPoint> pts)
        {
            float minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X);
            float minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);
            return Math.Max(maxX - minX, maxY - minY);
        }

        private static bool IsClockwise(List<SKPoint> pts)
        {
            float area = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                var q = pts[(i + 1) % pts.Count];
                area += (q.X - p.X) * (q.Y + p.Y);
            }
            return area > 0; // Positive = clockwise in Y-down coords
        }

        // ---- Kurv-flatning helpers ----

        private static void FlattenQuad(System.Action<SKPoint> add, SKPoint p0, SKPoint p1, SKPoint p2)
        {
            for (int i = 1; i <= FlattenSteps; i++)
            {
                float t = i / (float)FlattenSteps, u = 1 - t;
                add(new SKPoint(
                    u * u * p0.X + 2 * u * t * p1.X + t * t * p2.X,
                    u * u * p0.Y + 2 * u * t * p1.Y + t * t * p2.Y));
            }
        }

        private static void FlattenConic(System.Action<SKPoint> add, SKPoint p0, SKPoint p1, SKPoint p2, float w)
        {
            for (int i = 1; i <= FlattenSteps; i++)
            {
                float t = i / (float)FlattenSteps, u = 1 - t;
                float a = u * u, b = 2 * u * t * w, c = t * t, d = a + b + c;
                add(new SKPoint(
                    (a * p0.X + b * p1.X + c * p2.X) / d,
                    (a * p0.Y + b * p1.Y + c * p2.Y) / d));
            }
        }

        private static void FlattenCubic(System.Action<SKPoint> add, SKPoint p0, SKPoint p1, SKPoint p2, SKPoint p3)
        {
            for (int i = 1; i <= FlattenSteps; i++)
            {
                float t = i / (float)FlattenSteps, u = 1 - t;
                float a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
                add(new SKPoint(
                    a * p0.X + b * p1.X + c * p2.X + d * p3.X,
                    a * p0.Y + b * p1.Y + c * p2.Y + d * p3.Y));
            }
        }
    }
}