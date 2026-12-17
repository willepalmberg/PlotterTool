using PlotterTool.Core.Domain.Shapes;
using PlotterTool.Core.Domain.GCode;
using PlotterTool.Core.Domain.Fill;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PlotterTool.Core.Domain.GCode
{
    /// <summary>
    /// Asynkron G-kod generering med progress-rapportering.
    /// </summary>
    public static class GCodeAsync
    {
        /// <summary>
        /// Genererar G-kod i bakgrundstråd med progress callback.
        /// </summary>
        public static async Task<GCodeResult> GenerateAsync(
            IEnumerable<ShapeObject> shapes,
            GCodeSettings settings,
            IProgress<float>? progress = null,
            CancellationToken cancellationToken = default)
        {
            return await Task.Run(() =>
            {
                var result = new GCodeResult();
                var allPoints = new List<GCodePoint>();
                var lines = new List<GCodeLine>();
                int lineIndex = 0;

                // Apply settings
                float drawFeed = settings.DrawFeed;
                float travelFeed = settings.TravelFeed;
                string penUpCmd = settings.PenUpCmd;
                string penDownCmd = settings.PenDownCmd;
                float bedWidth = settings.BedWidth;
                float bedHeight = settings.BedHeight;
                var origin = settings.Origin;

                // Start G-code
                AddLine(lines, ref lineIndex, "G21", "Units: mm");
                AddLine(lines, ref lineIndex, "G90", "Absolute positioning");
                AddLine(lines, ref lineIndex, penUpCmd, "Pen up");

                float currentX = 0, currentY = 0;
                bool penDown = false;

                var shapeList = new List<ShapeObject>(shapes);
                int totalShapes = shapeList.Count;
                int processedShapes = 0;

                foreach (var shape in shapeList)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    // Report progress
                    float shapeProgress = (float)processedShapes / totalShapes;
                    progress?.Report(shapeProgress);

                    // Generate outline
                    if (shape.DrawOutline)
                    {
                        var outlinePoints = GetOutline(shape, settings);
                        if (outlinePoints.Count > 0)
                        {
                            var start = outlinePoints[0];
                            if (!penDown || currentX != start.X || currentY != start.Y)
                            {
                                AddTravel(lines, ref lineIndex, ref currentX, ref currentY, start.X, start.Y, ref penDown, result, travelFeed, penUpCmd);
                            }

                            if (!penDown)
                            {
                                AddLine(lines, ref lineIndex, penDownCmd, "Pen down");
                                penDown = true;
                            }

                            for (int i = 1; i < outlinePoints.Count; i++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                var p = outlinePoints[i];
                                AddDraw(lines, ref lineIndex, ref currentX, ref currentY, p.X, p.Y, drawFeed, result);
                            }

                            var first = outlinePoints[0];
                            if (currentX != first.X || currentY != first.Y)
                            {
                                AddDraw(lines, ref lineIndex, ref currentX, ref currentY, first.X, first.Y, drawFeed, result);
                            }
                        }
                    }

                    // Generate fill
                    if (shape.Fill != FillMode.None)
                    {
                        var fillPaths = FillEngine.GenerateFillPaths(shape);
                        foreach (var path in fillPaths)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (path.Count < 2) continue;

                            var start = path[0];
                            if (!penDown || currentX != start.X || currentY != start.Y)
                            {
                                AddTravel(lines, ref lineIndex, ref currentX, ref currentY, start.X, start.Y, ref penDown, result, travelFeed, penUpCmd);
                            }

                            if (!penDown)
                            {
                                AddLine(lines, ref lineIndex, penDownCmd, "Pen down");
                                penDown = true;
                            }

                            for (int i = 1; i < path.Count; i++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                var p = path[i];
                                AddDraw(lines, ref lineIndex, ref currentX, ref currentY, p.X, p.Y, drawFeed, result);
                            }
                        }
                    }

                    processedShapes++;
                }

                progress?.Report(0.9f);

                // End: pen up, go home
                if (penDown)
                {
                    AddLine(lines, ref lineIndex, penUpCmd, "Pen up");
                    penDown = false;
                }
                AddLine(lines, ref lineIndex, "G0 X0 Y0", "Return to origin");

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

                progress?.Report(1.0f);
                return result;
            }, cancellationToken);
        }

        private static void AddLine(List<GCodeLine> lines, ref int index, string cmd, string comment)
        {
            lines.Add(new GCodeLine { Index = index++, Cmd = cmd, Comment = comment });
        }

        private static void AddTravel(List<GCodeLine> lines, ref int index, ref float curX, ref float curY, float targetX, float targetY, ref bool penDown, GCodeResult result, float feed, string penUpCmd)
        {
            if (penDown)
            {
                lines.Add(new GCodeLine { Index = index++, Cmd = penUpCmd, Comment = "Pen up" });
                penDown = false;
            }

            lines.Add(new GCodeLine
            {
                Index = index++,
                Cmd = "G0",
                XPre = "X", XNum = FormatCoord(targetX),
                YPre = "Y", YNum = FormatCoord(targetY),
                Rest = $"F{FormatFeed(feed)}",
                IsTravel = true,
                X = targetX, Y = targetY, Feed = feed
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

        private static string FormatCoord(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        private static string FormatFeed(float v) => v.ToString("0", System.Globalization.CultureInfo.InvariantCulture);

        private static List<SKPoint> GetOutline(ShapeObject shape, GCodeSettings settings)
        {
            var pts = new List<SKPoint>();

            if (shape.ShapeType == ShapeType.Text && !string.IsNullOrEmpty(shape.Text))
            {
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
                var path = shape.GetRawPath();
                if (path != null)
                {
                    if (shape.Rotation != 0f)
                        path.Transform(SKMatrix.CreateRotationDegrees(shape.Rotation, shape.Center.X, shape.Center.Y));
                    FlattenPathToPoints(path, pts);
                }
            }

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

        // Simplified flattening for async version
        private static void FlattenQuadToPoints(List<SKPoint> pts, SKPoint p0, SKPoint p1, SKPoint p2)
        {
            const int Steps = 8;
            for (int i = 1; i <= Steps; i++)
            {
                float t = i / (float)Steps, u = 1 - t;
                pts.Add(new SKPoint(u * u * p0.X + 2 * u * t * p1.X + t * t * p2.X, u * u * p0.Y + 2 * u * t * p1.Y + t * t * p2.Y));
            }
        }

        private static void FlattenCubicToPoints(List<SKPoint> pts, SKPoint p0, SKPoint p1, SKPoint p2, SKPoint p3)
        {
            const int Steps = 8;
            for (int i = 1; i <= Steps; i++)
            {
                float t = i / (float)Steps, u = 1 - t;
                float a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
                pts.Add(new SKPoint(a * p0.X + b * p1.X + c * p2.X + d * p3.X, a * p0.Y + b * p1.Y + c * p2.Y + d * p3.Y));
            }
        }

        private static void FlattenConicToPoints(List<SKPoint> pts, SKPoint p0, SKPoint p1, SKPoint p2, float w)
        {
            const int Steps = 8;
            for (int i = 1; i <= Steps; i++)
            {
                float t = i / (float)Steps, u = 1 - t;
                float a = u * u, b = 2 * u * t * w, c = t * t, d = a + b + c;
                pts.Add(new SKPoint((a * p0.X + b * p1.X + c * p2.X) / d, (a * p0.Y + b * p1.Y + c * p2.Y) / d));
            }
        }
    }
}