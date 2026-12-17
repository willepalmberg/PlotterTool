using PlotterTool.Core.Domain.Shapes;
using PlotterTool.Core.Domain.Fill;
using SkiaSharp;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlotterTool.Core.Domain.GCode
{
    /// <summary>
    /// Genererar G-kod från former.
    /// Hanterar konturer, fyllning, text och böjning till cirkulära segment (G02/G03).
    /// </summary>
    public static class GCodeGenerator
    {
        private const int MaxLines = 4000;
        private const int CurveFlattenSteps = 8;
        private const float ArcTolerance = 0.01f; // mm

        /// <summary>
        /// Genererar fullständig G-kod för en lista av former.
        /// </summary>
        public static GCodeResult Generate(IEnumerable<ShapeObject> shapes, GCodeSettings settings)
        {
            var result = new GCodeResult();
            var allPoints = new List<GCodePoint>();
            var lines = new List<GCodeLine>();
            int lineIndex = 0;

            // Start G-code
            AddLine(lines, ref lineIndex, "G21", comment: "Units: mm");
            AddLine(lines, ref lineIndex, "G90", comment: "Absolute positioning");
            AddLine(lines, ref lineIndex, settings.PenUpCmd, comment: "Pen up");

            float currentX = 0, currentY = 0;
            bool penDown = false;

            foreach (var shape in shapes)
            {
                // Generate outline
                if (shape.DrawOutline)
                {
                    var outlinePoints = GetOutline(shape, settings);
                    if (outlinePoints.Count > 0)
                    {
                        // Travel to start
                        var start = outlinePoints[0];
                        if (!penDown || currentX != start.X || currentY != start.Y)
                        {
                            AddTravel(lines, ref lineIndex, ref currentX, ref currentY, start.X, start.Y, ref penDown, result, settings);
                        }

                        // Pen down
                        if (!penDown)
                        {
                            AddLine(lines, ref lineIndex, settings.PenDownCmd, comment: "Pen down");
                            penDown = true;
                        }

                        // Draw outline
                        for (int i = 1; i < outlinePoints.Count; i++)
                        {
                            var p = outlinePoints[i];
                            AddDraw(lines, ref lineIndex, ref currentX, ref currentY, p.X, p.Y, settings.DrawFeed, result);
                        }

                        // Close path
                        var first = outlinePoints[0];
                        if (currentX != first.X || currentY != first.Y)
                        {
                            AddDraw(lines, ref lineIndex, ref currentX, ref currentY, first.X, first.Y, settings.DrawFeed, result);
                        }
                    }
                }

                // Generate fill
                if (shape.Fill != FillMode.None)
                {
                    var fillPaths = FillEngine.GenerateFillPaths(shape);
                    foreach (var path in fillPaths)
                    {
                        if (path.Count < 2) continue;

                        var start = path[0];
                        if (!penDown || currentX != start.X || currentY != start.Y)
                        {
                            AddTravel(lines, ref lineIndex, ref currentX, ref currentY, start.X, start.Y, ref penDown, result, settings);
                        }

                        if (!penDown)
                        {
                            AddLine(lines, ref lineIndex, settings.PenDownCmd, comment: "Pen down");
                            penDown = true;
                        }

                        for (int i = 1; i < path.Count; i++)
                        {
                            var p = path[i];
                            AddDraw(lines, ref lineIndex, ref currentX, ref currentY, p.X, p.Y, settings.DrawFeed, result);
                        }
                    }
                }
            }

            // End: pen up, go home
            if (penDown)
            {
                AddLine(lines, ref lineIndex, settings.PenUpCmd, comment: "Pen up");
                penDown = false;
            }
            AddLine(lines, ref lineIndex, "G0 X0 Y0", comment: "Return to origin");

            result.Lines.Clear();
            result.Lines.AddRange(lines);
            result.TotalLines = lines.Count;

            // Calculate bounds
            if (allPoints.Count > 0)
            {
                result.BoundsMinX = allPoints.Min(p => p.X);
                result.BoundsMaxX = allPoints.Max(p => p.X);
                result.BoundsMinY = allPoints.Min(p => p.Y);
                result.BoundsMaxY = allPoints.Max(p => p.Y);
            }

            return result;
        }

        private static void AddLine(List<GCodeLine> lines, ref int index, string cmd, string comment = "")
        {
            lines.Add(new GCodeLine
            {
                Index = index++,
                Cmd = cmd,
                Comment = comment
            });
        }

        private static void AddTravel(List<GCodeLine> lines, ref int index, ref float curX, ref float curY, float targetX, float targetY, ref bool penDown, GCodeResult result, GCodeSettings settings)
        {
            if (penDown)
            {
                lines.Add(new GCodeLine { Index = index++, Cmd = settings.PenUpCmd, Comment = "Pen up" });
                penDown = false;
            }

            lines.Add(new GCodeLine
            {
                Index = index++,
                Cmd = "G0",
                XPre = "X", XNum = FormatCoord(targetX),
                YPre = "Y", YNum = FormatCoord(targetY),
                Rest = $"F{FormatFeed(settings.TravelFeed)}",
                IsTravel = true,
                X = targetX, Y = targetY, Feed = settings.TravelFeed
            });
            result.TotalTravelLength += MathF.Sqrt((targetX - curX) * (targetX - curX) + (targetY - curY) * (targetY - curY));
            curX = targetX; curY = targetY;
        }

        private static void AddDraw(List<GCodeLine> lines, ref int index, ref float curX, ref float curY, float targetX, float targetY, float feed, GCodeResult result)
        {
            lines.Add(new GCodeLine
            {
                Index = index++,
                Cmd = "G1",
                XPre = "X", XNum = FormatCoord(targetX),
                YPre = "Y", YNum = FormatCoord(targetY),
                Rest = $"F{FormatFeed(feed)}",
                IsTravel = false,
                X = targetX, Y = targetY, Feed = feed
            });
            result.TotalDrawLength += MathF.Sqrt((targetX - curX) * (targetX - curX) + (targetY - curY) * (targetY - curY));
            curX = targetX; curY = targetY;
        }

        private static string FormatCoord(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private static string FormatFeed(float v) => v.ToString("0", CultureInfo.InvariantCulture);

        /// <summary>
        /// Hämtar outline-punkter för en form (hanterar text, böjar, etc).
        /// </summary>
        public static List<SKPoint> GetOutline(ShapeObject shape, GCodeSettings settings)
        {
            var pts = new List<SKPoint>();

            if (shape.ShapeType == ShapeType.Text && !string.IsNullOrEmpty(shape.Text))
            {
                // Text path
                var typeface = SKTypeface.FromFamilyName(shape.FontFamily) ?? SKTypeface.Default;
                using var font = new SKFont(typeface, shape.FontSize);
                var textPath = font.GetTextPath(shape.Text);
                var bounds = new SKRect();
                textPath.GetBounds(out bounds);
                var offsetX = shape.X + shape.Width / 2f - bounds.MidX;
                var offsetY = shape.Y + shape.Height / 2f - bounds.MidY;

                using var builder = new SKPathBuilder();
                builder.AddPath(textPath, offsetX, offsetY);
                using var path = builder.Detach();
                if (shape.Rotation != 0f)
                    path.Transform(SKMatrix.CreateRotationDegrees(shape.Rotation, shape.Center.X, shape.Center.Y));

                FlattenPathToPoints(path, pts);
            }
            else
            {
                // Regular shape
                var path = shape.GetRawPath();
                if (path != null)
                {
                    if (shape.Rotation != 0f)
                        path.Transform(SKMatrix.CreateRotationDegrees(shape.Rotation, shape.Center.X, shape.Center.Y));
                    FlattenPathToPoints(path, pts);
                }
            }

            // Apply origin transform
            TransformPoints(pts, settings);
            return pts;
        }

        private static void FlattenPathToPoints(SKPath path, List<SKPoint> pts)
        {
            using var it = path.CreateRawIterator();
            var verbPts = new SKPoint[4];
            SKPathVerb verb;
            SKPoint? contourStart = null;

            while ((verb = it.Next(verbPts)) != SKPathVerb.Done)
            {
                switch (verb)
                {
                    case SKPathVerb.Move:
                        if (contourStart.HasValue)
                            pts.Add(contourStart.Value);
                        contourStart = verbPts[0];
                        pts.Add(verbPts[0]);
                        break;
                    case SKPathVerb.Line:
                        pts.Add(verbPts[1]);
                        break;
                    case SKPathVerb.Quad:
                        FlattenQuadToPoints(pts, verbPts[0], verbPts[1], verbPts[2]);
                        break;
                    case SKPathVerb.Cubic:
                        FlattenCubicToPoints(pts, verbPts[0], verbPts[1], verbPts[2], verbPts[3]);
                        break;
                    case SKPathVerb.Conic:
                        {
                            float w = it.ConicWeight();
                            FlattenConicToPoints(pts, verbPts[0], verbPts[1], verbPts[2], w);
                            break;
                        }
                    case SKPathVerb.Close:
                        if (contourStart.HasValue)
                            pts.Add(contourStart.Value);
                        contourStart = null;
                        break;
                }
            }
        }

        private static void TransformPoints(List<SKPoint> pts, GCodeSettings settings)
        {
            bool flipX = settings.Origin == OriginCorner.TopRight || settings.Origin == OriginCorner.BottomRight;
            bool flipY = settings.Origin == OriginCorner.TopLeft || settings.Origin == OriginCorner.TopRight;

            for (int i = 0; i < pts.Count; i++)
            {
                float x = pts[i].X;
                float y = pts[i].Y;

                if (flipX) x = settings.BedWidth - x;
                if (flipY) y = settings.BedHeight - y;

                pts[i] = new SKPoint(x, y);
            }
        }

        // ---- Kurvflatning med adaptiv subdivision ----

        private static void FlattenQuadToPoints(List<SKPoint> pts, SKPoint p0, SKPoint p1, SKPoint p2)
        {
            FlattenQuadRecursive(pts, p0, p1, p2, 0);
        }

        private static void FlattenQuadRecursive(List<SKPoint> pts, SKPoint p0, SKPoint p1, SKPoint p2, int depth)
        {
            if (depth > 10) { pts.Add(p2); return; }

            float midX = (p0.X + 2 * p1.X + p2.X) / 4f;
            float midY = (p0.Y + 2 * p1.Y + p2.Y) / 4f;
            var mid = new SKPoint(midX, midY);

            float chordDev = PointLineDistance(mid, p0, p2);
            if (chordDev < ArcTolerance)
            {
                pts.Add(p2);
            }
            else
            {
                var q0 = new SKPoint((p0.X + p1.X) / 2f, (p0.Y + p1.Y) / 2f);
                var q1 = new SKPoint((p1.X + p2.X) / 2f, (p1.Y + p2.Y) / 2f);
                var qMid = new SKPoint((q0.X + q1.X) / 2f, (q0.Y + q1.Y) / 2f);
                FlattenQuadRecursive(pts, p0, q0, qMid, depth + 1);
                FlattenQuadRecursive(pts, qMid, q1, p2, depth + 1);
            }
        }

        private static void FlattenCubicToPoints(List<SKPoint> pts, SKPoint p0, SKPoint p1, SKPoint p2, SKPoint p3)
        {
            FlattenCubicRecursive(pts, p0, p1, p2, p3, 0);
        }

        private static void FlattenCubicRecursive(List<SKPoint> pts, SKPoint p0, SKPoint p1, SKPoint p2, SKPoint p3, int depth)
        {
            if (depth > 10) { pts.Add(p3); return; }

            // de Casteljau subdivision at t=0.5
            var q0 = Lerp(p0, p1, 0.5f);
            var q1 = Lerp(p1, p2, 0.5f);
            var q2 = Lerp(p2, p3, 0.5f);
            var r0 = Lerp(q0, q1, 0.5f);
            var r1 = Lerp(q1, q2, 0.5f);
            var mid = Lerp(r0, r1, 0.5f);

            float chordDev = PointLineDistance(mid, p0, p3);
            if (chordDev < ArcTolerance)
            {
                pts.Add(p3);
            }
            else
            {
                FlattenCubicRecursive(pts, p0, q0, r0, mid, depth + 1);
                FlattenCubicRecursive(pts, mid, r1, q2, p3, depth + 1);
            }
        }

        private static void FlattenConicToPoints(List<SKPoint> pts, SKPoint p0, SKPoint p1, SKPoint p2, float w)
        {
            // Rational quadratic - use fixed steps for simplicity
            for (int i = 1; i <= CurveFlattenSteps; i++)
            {
                float t = i / (float)CurveFlattenSteps, u = 1 - t;
                float a = u * u, b = 2 * u * t * w, c = t * t, d = a + b + c;
                pts.Add(new SKPoint(
                    (a * p0.X + b * p1.X + c * p2.X) / d,
                    (a * p0.Y + b * p1.Y + c * p2.Y) / d));
            }
        }

        private static SKPoint Lerp(SKPoint a, SKPoint b, float t)
            => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

        private static float PointLineDistance(SKPoint p, SKPoint a, SKPoint b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            if (dx == 0 && dy == 0) return SKPoint.Distance(p, a);
            float t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / (dx * dx + dy * dy);
            t = MathF.Max(0, MathF.Min(1, t));
            float projX = a.X + t * dx, projY = a.Y + t * dy;
            return SKPoint.Distance(p, new SKPoint(projX, projY));
        }
    }
}