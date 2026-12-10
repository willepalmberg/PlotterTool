using PlotterTool.Models;
using SkiaSharp;

namespace PlotterTool
{
    public static class ShapeFill
    {
        public static List<List<SKPoint>> GenerateFillPaths(ShapeObject s)
        {
            if (s.Fill == FillMode.None || s.FillSpacing <= 0.05f)
                return new List<List<SKPoint>>();

            // Get flattened closed contours (outer + holes) in world space
            var contours = GetWorldContours(s);
            if (contours.Count == 0) return new List<List<SKPoint>>();

            return s.Fill switch
            {
                FillMode.Scanline => GenerateScanlines(contours, s.FillSpacing, s.FillAngle),
                FillMode.Concentric => GenerateConcentric(contours, s.FillSpacing),
                _ => new List<List<SKPoint>>()
            };
        }

        private static List<SKPoint[]> GetWorldContours(ShapeObject s)
        {
            var result = new List<SKPoint[]>();
            var m = SKMatrix.CreateRotationDegrees(s.Rotation, s.Center.X, s.Center.Y);

            if (s.isPath)
            {
                foreach (var c in s.ToSKContours())
                    if (c.Length >= 3)
                        result.Add(c.Select(p => m.MapPoint(p)).ToArray());
            }
            else
            {
                // Reuse existing outline geometry logic without rotation, then rotate once
                var r = s.ToSKRect();
                var pts = new List<SKPoint>();
                switch (s.Shape)
                {
                    case "rect":
                        pts.AddRange(new[] {
                            new SKPoint(r.Left, r.Top), new SKPoint(r.Right, r.Top),
                            new SKPoint(r.Right, r.Bottom), new SKPoint(r.Left, r.Bottom)
                        });
                        break;
                    case "roundrect":
                        float rad = Math.Min(s.Radius, Math.Min(r.Width, r.Height) / 2f);
                        const int seg = 8;
                        var corners = new (float cx, float cy, float start)[] {
                            (r.Left + rad, r.Top + rad, 180f), (r.Right - rad, r.Top + rad, 270f),
                            (r.Right - rad, r.Bottom - rad, 0f), (r.Left + rad, r.Bottom - rad, 90f)
                        };
                        foreach (var c in corners)
                            for (int i = 0; i <= seg; i++)
                            {
                                double a = (c.start + 90.0 * i / seg) * Math.PI / 180.0;
                                pts.Add(new SKPoint(c.cx + rad * (float)Math.Cos(a), c.cy + rad * (float)Math.Sin(a)));
                            }
                        break;
                    case "circle":
                        const int cSeg = 64;
                        for (int i = 0; i < cSeg; i++)
                        {
                            double a = 2 * Math.PI * i / cSeg;
                            pts.Add(new SKPoint(r.MidX + r.Width / 2f * (float)Math.Cos(a), r.MidY + r.Height / 2f * (float)Math.Sin(a)));
                        }
                        break;
                    case "triangle":
                        pts.AddRange(new[] {
                            new SKPoint(r.Left, r.Bottom), new SKPoint(r.Right, r.Bottom), new SKPoint(r.MidX, r.Top)
                        });
                        break;
                }
                if (pts.Count >= 3)
                    result.Add(pts.Select(p => m.MapPoint(p)).ToArray());
            }
            return result;
        }

        // --- SCANLINE (HATCH) FILL ---
        private static List<List<SKPoint>> GenerateScanlines(List<SKPoint[]> contours, float spacing, float angleDeg)
        {
            var lines = new List<List<SKPoint>>();

            // Find center to rotate around
            float minX = contours.Min(c => c.Min(p => p.X));
            float maxX = contours.Max(c => c.Max(p => p.X));
            float minY = contours.Min(c => c.Min(p => p.Y));
            float maxY = contours.Max(c => c.Max(p => p.Y));
            float cx = (minX + maxX) / 2f, cy = (minY + maxY) / 2f;

            var toLocal = SKMatrix.CreateRotationDegrees(-angleDeg, cx, cy);
            var toWorld = SKMatrix.CreateRotationDegrees(angleDeg, cx, cy);

            var rotContours = contours.Select(c => c.Select(p => toLocal.MapPoint(p)).ToArray()).ToList();

            float rMinY = rotContours.Min(c => c.Min(p => p.Y));
            float rMaxY = rotContours.Max(c => c.Max(p => p.Y));

            bool reverse = false;
            for (float y = rMinY + spacing * 0.5f; y < rMaxY; y += spacing)
            {
                var intersections = new List<float>();

                foreach (var poly in rotContours)
                {
                    for (int i = 0; i < poly.Length; i++)
                    {
                        var p1 = poly[i];
                        var p2 = poly[(i + 1) % poly.Length];

                        if ((p1.Y <= y && p2.Y > y) || (p2.Y <= y && p1.Y > y))
                        {
                            float t = (y - p1.Y) / (p2.Y - p1.Y);
                            intersections.Add(p1.X + t * (p2.X - p1.X));
                        }
                    }
                }

                intersections.Sort();

                // Pair up intersections (even-odd rule automatically respects holes)
                var rowSegments = new List<List<SKPoint>>();
                for (int i = 0; i + 1 < intersections.Count; i += 2)
                {
                    float x1 = intersections[i];
                    float x2 = intersections[i + 1];
                    if (x2 - x1 < 0.05f) continue;

                    var a = toWorld.MapPoint(new SKPoint(x1, y));
                    var b = toWorld.MapPoint(new SKPoint(x2, y));
                    rowSegments.Add(reverse ? new List<SKPoint> { b, a } : new List<SKPoint> { a, b });
                }

                if (reverse) rowSegments.Reverse();
                lines.AddRange(rowSegments);
                reverse = !reverse; // Zig-zag ordering reduces pen travel
            }

            return lines;
        }

        // --- CONCENTRIC FILL ---
        private static List<List<SKPoint>> GenerateConcentric(List<SKPoint[]> contours, float spacing)
        {
            var result = new List<List<SKPoint>>();

            using var basePath = new SKPath { FillType = SKPathFillType.EvenOdd };
            foreach (var c in contours)
                basePath.AddPoly(c, true);

            SKPath current = new SKPath(basePath);

            // Iteratively erode inward by 'spacing' using stroke subtraction
            for (int iter = 0; iter < 500; iter++)
            {
                float inset = (iter + 1) * spacing;
                using var strokePaint = new SKPaint
                {
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = inset * 2f,
                    StrokeJoin = SKStrokeJoin.Miter,
                    StrokeMiter = 4f
                };

                using var strokeBand = new SKPath();
                strokePaint.GetFillPath(basePath, strokeBand);

                using var eroded = basePath.Op(strokeBand, SKPathOp.Difference);
                if (eroded == null || eroded.IsEmpty) break;

                var rings = ExtractClosedPolys(eroded);
                if (rings.Count == 0) break;

                result.AddRange(rings);
            }

            current.Dispose();
            return result;
        }

        private static List<List<SKPoint>> ExtractClosedPolys(SKPath path)
        {
            var polys = new List<List<SKPoint>>();
            List<SKPoint>? cur = null;

            using var it = path.CreateRawIterator();
            var pts = new SKPoint[4];
            SKPathVerb verb;

            while ((verb = it.Next(pts)) != SKPathVerb.Done)
            {
                switch (verb)
                {
                    case SKPathVerb.Move:
                        if (cur != null && cur.Count >= 3)
                        {
                            cur.Add(cur[0]);
                            polys.Add(cur);
                        }
                        cur = new List<SKPoint> { pts[0] };
                        break;
                    case SKPathVerb.Line:
                        cur?.Add(pts[1]);
                        break;
                    case SKPathVerb.Quad:
                        for (int i = 1; i <= 8; i++)
                        {
                            float t = i / 8f, u = 1 - t;
                            cur?.Add(new SKPoint(
                                u * u * pts[0].X + 2 * u * t * pts[1].X + t * t * pts[2].X,
                                u * u * pts[0].Y + 2 * u * t * pts[1].Y + t * t * pts[2].Y));
                        }
                        break;
                    case SKPathVerb.Cubic:
                        for (int i = 1; i <= 8; i++)
                        {
                            float t = i / 8f, u = 1 - t;
                            float a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
                            cur?.Add(new SKPoint(
                                a * pts[0].X + b * pts[1].X + c * pts[2].X + d * pts[3].X,
                                a * pts[0].Y + b * pts[1].Y + c * pts[2].Y + d * pts[3].Y));
                        }
                        break;
                    case SKPathVerb.Close:
                        if (cur != null && cur.Count >= 3)
                        {
                            cur.Add(cur[0]);
                            polys.Add(cur);
                        }
                        cur = null;
                        break;
                }
            }
            if (cur != null && cur.Count >= 3)
            {
                cur.Add(cur[0]);
                polys.Add(cur);
            }
            return polys;
        }
    }
}