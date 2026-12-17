using PlotterTool.Core.Domain.Fill;
using SkiaSharp;
using System.Collections.Generic;
using System.Linq;

namespace PlotterTool.Core.Domain.Shapes
{
    /// <summary>
    /// Geometriska operationer på former: booleska operationer, förenkling, konturextraktion.
    /// </summary>
    public static class ShapeGeometry
    {
        private const int ContourFlattenSteps = 8;
        private const float MinContourArea = 0.01f;
        private const float PointEpsilon = 1e-4f;

        /// <summary>
        /// Utför boolesk operation på två former.
        /// </summary>
        public static ShapeObject? BooleanOperation(ShapeObject a, ShapeObject b, SKPathOp op)
        {
            using var pathA = BuildOpPath(a);
            using var pathB = BuildOpPath(b);

            if (pathA == null || pathB == null) return null;

            var resultPath = pathA.Op(pathB, op);
            if (resultPath == null || resultPath.IsEmpty) return null;

            using var simple = resultPath.Simplify() ?? new SKPath(resultPath);
            var contours = ExtractContoursFromPath(simple);

            if (contours.Count == 0) return null;

            // Clean up degenerate contours
            var cleaned = CleanContours(contours);
            if (cleaned.Count == 0) return null;

            var result = new ShapeObject
            {
                ShapeType = ShapeType.Path,
                IsPath = true,
                PenWidth = a.PenWidth,
                Fill = a.Fill,
                FillSpacing = a.FillSpacing,
                FillAngle = a.FillAngle,
                InsetCount = a.InsetCount,
                DrawOutline = a.DrawOutline,
                Radius = 0
            };

            // Use the first (largest) contour as bounds
            var largest = cleaned.OrderByDescending(c => PolygonArea(c)).First();
            var bounds = GetBounds(largest);
            result.X = bounds.Left;
            result.Y = bounds.Top;
            result.Width = bounds.Width;
            result.Height = bounds.Height;

            // Store full path data for complex shapes
            using var builder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            foreach (var c in cleaned)
                builder.AddPoly(c.Select(p => (SKPoint)p).ToArray());
            result.SetPathData(builder.Detach());

            return result;
        }

        /// <summary>
        /// Union av två former.
        /// </summary>
        public static ShapeObject? Union(ShapeObject a, ShapeObject b) => BooleanOperation(a, b, SKPathOp.Union);

        /// <summary>
        /// Differens (a - b).
        /// </summary>
        public static ShapeObject? Difference(ShapeObject a, ShapeObject b) => BooleanOperation(a, b, SKPathOp.Difference);

        /// <summary>
        /// Intersection av två former.
        /// </summary>
        public static ShapeObject? Intersect(ShapeObject a, ShapeObject b) => BooleanOperation(a, b, SKPathOp.Intersect);

        /// <summary>
        /// Bygger en SKPath för boolesk operation, bevarar ellipser där möjligt.
        /// </summary>
        private static SKPath? BuildOpPath(ShapeObject s)
        {
            if (s.IsPath && s.PathData != null)
                return new SKPath(s.PathData);

            var r = s.ToSKRect();
            using var builder = new SKPathBuilder();

            // Try to detect if it's a perfect ellipse/circle to preserve curves
            if (s.ShapeType == ShapeType.Circle || (s.ShapeType == ShapeType.RoundRect && s.Radius >= System.Math.Min(r.Width, r.Height) / 2f))
            {
                builder.AddOval(r);
            }
            else if (s.ShapeType == ShapeType.RoundRect)
            {
                var rad = System.Math.Min(s.Radius, System.Math.Min(r.Width, r.Height) / 2f);
                builder.AddRoundRect(r, rad, rad);
            }
            else
            {
                switch (s.ShapeType)
                {
                    case ShapeType.Rect:
                        builder.AddRect(r);
                        break;
                    case ShapeType.Triangle:
                        builder.MoveTo(r.Left, r.Bottom);
                        builder.LineTo(r.Right, r.Bottom);
                        builder.LineTo(r.MidX, r.Top);
                        builder.Close();
                        break;
                    default:
                        builder.AddRect(r);
                        break;
                }
            }

            var path = builder.Detach();
            if (s.Rotation != 0f)
                path.Transform(SKMatrix.CreateRotationDegrees(s.Rotation, s.Center.X, s.Center.Y));
            return path;
        }

        /// <summary>
        /// Rensar konturer: tar bort degenererade, fixar self-intersections.
        /// </summary>
        public static List<List<PathPoint>> CleanContours(List<List<PathPoint>> contours)
        {
            var cleaned = new List<List<PathPoint>>();

            foreach (var contour in contours)
            {
                if (contour.Count < 3) continue;

                // Ensure closed
                var pts = new List<PathPoint>(contour);
                if (pts.Count > 0)
                {
                    var first = pts[0];
                    var last = pts[^1];
                    if (MathF.Abs(first.X - last.X) > PointEpsilon || MathF.Abs(first.Y - last.Y) > PointEpsilon)
                        pts.Add(new PathPoint { X = first.X, Y = first.Y });
                }

                // Use SKPath to simplify and fix self-intersections
                using var builder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
                if (pts.Count >= 2)
                {
                    builder.MoveTo(pts[0].X, pts[0].Y);
                    for (int i = 1; i < pts.Count; i++)
                        builder.LineTo(pts[i].X, pts[i].Y);
                }
                using var path = builder.Detach();

                using var simple = path.Simplify();
                if (simple != null && !simple.IsEmpty)
                {
                    var simpleContours = ExtractContoursFromPath(simple);
                    foreach (var sc in simpleContours)
                        if (sc.Count >= 4)
                            cleaned.Add(sc);
                }
                else if (pts.Count >= 4)
                {
                    cleaned.Add(pts);
                }
            }

            return cleaned;
        }

        /// <summary>
        /// Extraherar konturer från SKPath med adaptiv kurvflatning.
        /// </summary>
        public static List<List<PathPoint>> ExtractContoursFromPath(SKPath path)
        {
            var contours = new List<List<PathPoint>>();
            List<PathPoint>? cur = null;

            void AddPoint(SKPoint p)
            {
                if (cur == null) return;
                if (cur.Count == 0 || SKPoint.DistanceSquared(cur[^1], p) > 1e-8f)
                    cur.Add(p);
            }

            void Finish()
            {
                if (cur != null)
                {
                    if (cur.Count > 1 && SKPoint.DistanceSquared(cur[0], cur[^1]) < 1e-8f)
                        cur.RemoveAt(cur.Count - 1);

                    if (cur.Count >= 3)
                    {
                        float minX = cur.Min(p => p.X), maxX = cur.Max(p => p.X);
                        float minY = cur.Min(p => p.Y), maxY = cur.Max(p => p.Y);
                        if (maxX - minX > MinContourArea || maxY - minY > MinContourArea)
                        {
                            // Ensure CCW winding
                            if (!IsClockwise(cur)) cur.Reverse();
                            cur.Add(cur[0]);
                            contours.Add(cur);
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
                        cur = new List<PathPoint> { pts[0] };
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

        private static bool IsClockwise(List<PathPoint> pts)
        {
            float area = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                var q = pts[(i + 1) % pts.Count];
                area += (q.X - p.X) * (q.Y + p.Y);
            }
            return area > 0;
        }

        private static float PolygonArea(List<PathPoint> pts)
        {
            float area = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                var q = pts[(i + 1) % pts.Count];
                area += p.X * q.Y - q.X * p.Y;
            }
            return MathF.Abs(area) / 2f;
        }

        private static SKRect GetBounds(List<PathPoint> pts)
        {
            float minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X);
            float minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);
            return new SKRect(minX, minY, maxX, maxY);
        }

        // ---- Kurvflatning helpers ----

        private static void FlattenQuad(System.Action<SKPoint> add, SKPoint p0, SKPoint p1, SKPoint p2)
        {
            for (int i = 1; i <= ContourFlattenSteps; i++)
            {
                float t = i / (float)ContourFlattenSteps, u = 1 - t;
                add(new SKPoint(
                    u * u * p0.X + 2 * u * t * p1.X + t * t * p2.X,
                    u * u * p0.Y + 2 * u * t * p1.Y + t * t * p2.Y));
            }
        }

        private static void FlattenConic(System.Action<SKPoint> add, SKPoint p0, SKPoint p1, SKPoint p2, float w)
        {
            for (int i = 1; i <= ContourFlattenSteps; i++)
            {
                float t = i / (float)ContourFlattenSteps, u = 1 - t;
                float a = u * u, b = 2 * u * t * w, c = t * t, d = a + b + c;
                add(new SKPoint(
                    (a * p0.X + b * p1.X + c * p2.X) / d,
                    (a * p0.Y + b * p1.Y + c * p2.Y) / d));
            }
        }

        private static void FlattenCubic(System.Action<SKPoint> add, SKPoint p0, SKPoint p1, SKPoint p2, SKPoint p3)
        {
            for (int i = 1; i <= ContourFlattenSteps; i++)
            {
                float t = i / (float)ContourFlattenSteps, u = 1 - t;
                float a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
                add(new SKPoint(
                    a * p0.X + b * p1.X + c * p2.X + d * p3.X,
                    a * p0.Y + b * p1.Y + c * p2.Y + d * p3.Y));
            }
        }
    }
}