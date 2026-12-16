using PlotterTool.Modules.Paths;
using SkiaSharp;

namespace PlotterTool
{
    public static partial class ShapeFill
    {
        // Keeps G-code size sane if someone sets a tiny spacing on a huge shape
        const int MaxLines = 4000;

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
                    FillMode.Scanline => GenerateScanlines(contours, spacing, s.FillAngle, pen),
                    FillMode.Crosshatch => GenerateScanlines(contours, spacing, s.FillAngle, pen)
                        .Concat(GenerateScanlines(contours, spacing, s.FillAngle + 90f, pen))
                        .ToList(),
                    FillMode.Concentric => GenerateConcentric(contours, spacing, pen, MaxLines),
                    FillMode.Inset => GenerateConcentric(contours, spacing, pen, Math.Max(1, s.InsetCount)),
                    FillMode.Triangles => GenerateScanlines(contours, spacing, s.FillAngle, pen)
                        .Concat(GenerateScanlines(contours, spacing, s.FillAngle + 60f, pen))
                        .Concat(GenerateScanlines(contours, spacing, s.FillAngle + 120f, pen))
                        .ToList(),
                    FillMode.Wave or FillMode.Zigzag or FillMode.Dots or FillMode.Stipple or
                    FillMode.Honeycomb or FillMode.Spiral or FillMode.Radial or FillMode.Hilbert
                        => GeneratePattern(s.Fill, contours, spacing, s.FillAngle, pen),
                    _ => new List<List<SKPoint>>()
                };
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Fill failed: " + ex);
                return new List<List<SKPoint>>();
            }
        }

        static List<SKPoint[]> GetWorldContours(ShapeObject s)
        {
            var result = new List<SKPoint[]>();
            var m = SKMatrix.CreateRotationDegrees(s.Rotation, s.Center.X, s.Center.Y);

            static SKPoint[] CleanContour(IEnumerable<SKPoint> raw, SKMatrix mat)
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

            if (s.isPath)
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
                        var rad = Math.Min(s.Radius, Math.Min(r.Width, r.Height) / 2f);
                        const int seg = 8;
                        var corners = new (float cx, float cy, float start)[] {
                            (r.Left + rad, r.Top + rad, 180f), (r.Right - rad, r.Top + rad, 270f),
                            (r.Right - rad, r.Bottom - rad, 0f), (r.Left + rad, r.Bottom - rad, 90f)
                        };
                        foreach (var c in corners)
                            for (int i = 0; i <= seg; i++)
                            {
                                var a = (c.start + 90.0 * i / seg) * Math.PI / 180.0;
                                pts.Add(new SKPoint(c.cx + rad * (float)Math.Cos(a), c.cy + rad * (float)Math.Sin(a)));
                            }

                        break;
                    case "circle":
                        const int cSeg = 64;
                        for (int i = 0; i < cSeg; i++)
                        {
                            var a = 2 * Math.PI * i / cSeg;
                            pts.Add(new SKPoint(r.MidX + r.Width / 2f * (float)Math.Cos(a), r.MidY + r.Height / 2f * (float)Math.Sin(a)));
                        }

                        break;
                    case "triangle":
                        pts.AddRange(new[] {
                            new SKPoint(r.Left, r.Bottom), new SKPoint(r.Right, r.Bottom), new SKPoint(r.MidX, r.Top)
                        });
                        break;
                }

                var cleaned = CleanContour(pts, m);
                if (cleaned.Length >= 3)
                    result.Add(cleaned);
            }

            return result;
        }

        // --- SCANLINE (HATCH) FILL ---
        // Even-odd pairing of intersections keeps holes empty. Segments on neighbouring rows
        // are chained into zig-zags so the pen stays down instead of lifting for every line.
        static List<List<SKPoint>> GenerateScanlines(List<SKPoint[]> contours, float spacing, float angleDeg, float pen)
        {
            float minX = contours.Min(c => c.Min(p => p.X)), maxX = contours.Max(c => c.Max(p => p.X));
            float minY = contours.Min(c => c.Min(p => p.Y)), maxY = contours.Max(c => c.Max(p => p.Y));
            float cx = (minX + maxX) / 2f, cy = (minY + maxY) / 2f;

            var toLocal = SKMatrix.CreateRotationDegrees(-angleDeg, cx, cy);
            var toWorld = SKMatrix.CreateRotationDegrees(angleDeg, cx, cy);
            var rot = contours.Select(c => c.Select(p => toLocal.MapPoint(p)).ToArray()).ToList();

            var rMinY = rot.Min(c => c.Min(p => p.Y));
            var rMaxY = rot.Max(c => c.Max(p => p.Y));

            // Outermost lines sit half a pen width inside the edge, so the ink just reaches it
            var edge = pen / 2f;
            var rowCount = (int)MathF.Floor((rMaxY - rMinY - 2f * edge) / spacing) + 1;
            if (rowCount <= 0) return new List<List<SKPoint>>();

            var rows = new List<List<(SKPoint a, SKPoint b)>>(rowCount);
            var xs = new List<float>();

            for (int r = 0; r < rowCount; r++)
            {
                var y = rMinY + edge + r * spacing;
                xs.Clear();

                foreach (var poly in rot)
                    for (int i = 0; i < poly.Length; i++)
                    {
                        var p1 = poly[i];
                        var p2 = poly[(i + 1) % poly.Length];

                        if ((p1.Y <= y && p2.Y > y) || (p2.Y <= y && p1.Y > y))
                        {
                            var t = (y - p1.Y) / (p2.Y - p1.Y);
                            xs.Add(p1.X + t * (p2.X - p1.X));
                        }
                    }

                xs.Sort();
                var row = new List<(SKPoint, SKPoint)>();

                for (int i = 0; i + 1 < xs.Count; i += 2)
                {
                    float x1 = xs[i] + edge, x2 = xs[i + 1] - edge;
                    if (x2 - x1 > 0.05f) row.Add((new SKPoint(x1, y), new SKPoint(x2, y)));
                }

                rows.Add(row);
            }

            var linkDist = Math.Max(spacing, pen) * 2f;
            var used = rows.Select(r => new bool[r.Count]).ToList();
            var lines = new List<List<SKPoint>>();

            for (int r = 0; r < rows.Count; r++)
                for (int i = 0; i < rows[r].Count; i++)
                {
                    if (used[r][i]) continue;
                    used[r][i] = true;

                    var chain = new List<SKPoint> { rows[r][i].a, rows[r][i].b };
                    var row = r;

                    while (row + 1 < rows.Count)
                    {
                        var end = chain[^1];
                        var best = -1;
                        var rev = false;
                        var bestD = linkDist;

                        for (int j = 0; j < rows[row + 1].Count; j++)
                        {
                            if (used[row + 1][j]) continue;
                            var (a, b) = rows[row + 1][j];
                            float da = SKPoint.Distance(end, a), db = SKPoint.Distance(end, b);
                            if (da < bestD) { bestD = da; best = j; rev = false; }
                            if (db < bestD) { bestD = db; best = j; rev = true; }
                        }

                        if (best < 0) break;

                        row++;
                        used[row][best] = true;
                        var segm = rows[row][best];
                        chain.Add(rev ? segm.b : segm.a);
                        chain.Add(rev ? segm.a : segm.b);
                    }

                    lines.Add(chain.Select(p => toWorld.MapPoint(p)).ToList());
                }

            return lines;
        }

        // --- CONCENTRIC / INSET FILL ---
        // Iteratively erodes the remaining region inward: first by pen/2, then by spacing each step.
        static List<List<SKPoint>> GenerateConcentric(List<SKPoint[]> contours, float spacing, float pen, int maxRings)
        {
            var result = new List<List<SKPoint>>();

            using var rawBase = new SKPath { FillType = SKPathFillType.EvenOdd };
            foreach (var c in contours)
                rawBase.AddPoly(c, true);

            SKPath current = rawBase.Simplify() ?? new SKPath(rawBase);

            try
            {
                int limit = Math.Min(maxRings, MaxLines);
                for (int iter = 0; iter < limit; iter++)
                {
                    float step = iter == 0 ? pen / 2f : spacing;
                    SKPath? next = ErodePath(current, step);
                    if (next == null || next.IsEmpty)
                    {
                        next?.Dispose();
                        break;
                    }

                    var rings = ExtractClosedPolys(next);
                    if (rings.Count == 0)
                    {
                        next.Dispose();
                        break;
                    }

                    result.AddRange(rings);
                    current.Dispose();
                    current = next;
                }
            }
            finally
            {
                current.Dispose();
            }

            return result;
        }

        static SKPath? ErodePath(SKPath source, float distance)
        {
            if (distance <= 1e-4f)
                return new SKPath(source);

            using var strokePaint = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = distance * 2f,
                StrokeJoin = SKStrokeJoin.Round,
                StrokeCap = SKStrokeCap.Round
            };

            using var rawBand = new SKPath();
            if (!strokePaint.GetFillPath(source, rawBand) || rawBand.IsEmpty)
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

        static List<List<SKPoint>> ExtractClosedPolys(SKPath path)
        {
            const int Steps = 8;
            var polys = new List<List<SKPoint>>();
            List<SKPoint>? cur = null;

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
                        if (maxX - minX > 0.01f || maxY - minY > 0.01f)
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
                        for (int i = 1; i <= Steps; i++)
                        {
                            float t = i / (float)Steps, u = 1 - t;

                            AddPoint(new SKPoint(
                                u * u * pts[0].X + 2 * u * t * pts[1].X + t * t * pts[2].X,
                                u * u * pts[0].Y + 2 * u * t * pts[1].Y + t * t * pts[2].Y));
                        }

                        break;

                    case SKPathVerb.Conic:
                        {
                            var w = it.ConicWeight();

                            for (int i = 1; i <= Steps; i++)
                            {
                                float t = i / (float)Steps, u = 1 - t;
                                float a = u * u, b = 2 * u * t * w, c = t * t, d = a + b + c;

                                AddPoint(new SKPoint(
                                    (a * pts[0].X + b * pts[1].X + c * pts[2].X) / d,
                                    (a * pts[0].Y + b * pts[1].Y + c * pts[2].Y) / d));
                            }

                            break;
                        }
                        
                    case SKPathVerb.Cubic:
                        for (int i = 1; i <= Steps; i++)
                        {
                            float t = i / (float)Steps, u = 1 - t;
                            float a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;

                            AddPoint(new SKPoint(
                                a * pts[0].X + b * pts[1].X + c * pts[2].X + d * pts[3].X,
                                a * pts[0].Y + b * pts[1].Y + c * pts[2].Y + d * pts[3].Y));
                        }

                        break;

                    case SKPathVerb.Close:
                        Finish();
                        break;
                }
            }

            Finish();
            return polys;
        }
    }
}