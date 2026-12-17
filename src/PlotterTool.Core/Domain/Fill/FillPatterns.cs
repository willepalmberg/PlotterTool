using PlotterTool.Core.Domain.Shapes;
using SkiaSharp;
using System.Collections.Generic;
using System.Linq;

namespace PlotterTool.Core.Domain.Fill
{
    /// <summary>
    /// Fyllningsmönster: Scanline, Concentric, Wave, Zigzag, Dots, Honeycomb, Spiral, Radial, Hilbert.
    /// </summary>
    internal static class FillPatterns
    {
        private const int MaxPatternLines = 400;
        private const int MaxStippleDots = 300;

        private readonly record struct Bounds(float MinX, float MinY, float MaxX, float MaxY)
        {
            public float W => MaxX - MinX;
            public float H => MaxY - MinY;
            public float Diag => MathF.Sqrt(W * W + H * H);
            public float CX => (MinX + MaxX) / 2f;
            public float CY => (MinY + MaxY) / 2f;
        }

        public static List<List<SKPoint>> GeneratePattern(
            FillMode mode, List<SKPoint[]> contours, float spacing, float angleDeg, float pen)
        {
            float wMinX = contours.Min(c => c.Min(p => p.X)), wMaxX = contours.Max(c => c.Max(p => p.X));
            float wMinY = contours.Min(c => c.Min(p => p.Y)), wMaxY = contours.Max(c => c.Max(p => p.Y));
            float cx = (wMinX + wMaxX) / 2f, cy = (wMinY + wMaxY) / 2f;

            var toLocal = SKMatrix.CreateRotationDegrees(-angleDeg, cx, cy);
            var toWorld = SKMatrix.CreateRotationDegrees(angleDeg, cx, cy);
            var local = contours.Select(c => c.Select(p => toLocal.MapPoint(p)).ToArray()).ToList();

            var b = new Bounds(
                local.Min(c => c.Min(p => p.X)), local.Min(c => c.Min(p => p.Y)),
                local.Max(c => c.Max(p => p.X)), local.Max(c => c.Max(p => p.Y)));

            var s = System.Math.Max(spacing, b.Diag / MaxPatternLines);
            var dotSpacing = System.Math.Max(spacing, b.Diag / MaxStippleDots);

            System.Collections.Generic.IEnumerable<List<SKPoint>> raw = mode switch
            {
                FillMode.Wave => Wave(b, s),
                FillMode.Zigzag => Zigzag(b, s),
                FillMode.Dots => Dots(b, dotSpacing, 0f),
                FillMode.Stipple => Dots(b, dotSpacing, 0.35f),
                FillMode.Honeycomb => Honeycomb(b, s),
                FillMode.Spiral => Spiral(b, s),
                FillMode.Radial => Radial(b, s),
                FillMode.Hilbert => Hilbert(b, s),
                _ => Enumerable.Empty<List<SKPoint>>()
            };

            var edges = BuildEdges(InsetContours(local, pen));
            var clipped = new List<List<SKPoint>>();
            foreach (var line in raw)
                ClipPolyline(line, edges, clipped);

            return clipped
                .Select(l => l.Select(p => toWorld.MapPoint(p)).ToList())
                .Where(l => l.Count >= 2)
                .ToList();
        }

        public static List<List<SKPoint>> GenerateScanlines(List<SKPoint[]> contours, float spacing, float angleDeg, float pen)
        {
            float minX = contours.Min(c => c.Min(p => p.X)), maxX = contours.Max(c => c.Max(p => p.X));
            float minY = contours.Min(c => c.Min(p => p.Y)), maxY = contours.Max(c => c.Max(p => p.Y));
            float cx = (minX + maxX) / 2f, cy = (minY + maxY) / 2f;

            var toLocal = SKMatrix.CreateRotationDegrees(-angleDeg, cx, cy);
            var toWorld = SKMatrix.CreateRotationDegrees(angleDeg, cx, cy);
            var rot = contours.Select(c => c.Select(p => toLocal.MapPoint(p)).ToArray()).ToList();

            var rMinY = rot.Min(c => c.Min(p => p.Y));
            var rMaxY = rot.Max(c => c.Max(p => p.Y));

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

            var linkDist = System.Math.Max(spacing, pen) * 2f;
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

        public static List<List<SKPoint>> GenerateConcentric(List<SKPoint[]> contours, float spacing, float pen, int maxRings)
        {
            var result = new List<List<SKPoint>>();

            using var rawBuilder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
            foreach (var c in contours)
                rawBuilder.AddPoly(c);

            using var rawBase = rawBuilder.Detach();
            SKPath current = rawBase.Simplify() ?? new SKPath(rawBase);

            try
            {
                int limit = System.Math.Min(maxRings, FillEngine.MaxLines);
                for (int iter = 0; iter < limit; iter++)
                {
                    float step = iter == 0 ? pen / 2f : spacing;
                    SKPath? next = FillPathUtils.ErodePath(current, step);
                    if (next == null || next.IsEmpty)
                    {
                        next?.Dispose();
                        break;
                    }

                    var rings = FillPathUtils.ExtractClosedPolysWithWinding(next);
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

        // ---------------------------------------------------------------- generators

        private static System.Collections.Generic.IEnumerable<List<SKPoint>> Wave(Bounds b, float s)
        {
            float amp = s * 0.45f, wavelength = s * 3f, dx = wavelength / 10f;
            int rows = (int)MathF.Floor(b.H / s) + 1;
            int n = (int)MathF.Ceiling(b.W / dx) + 1;

            for (int r = 0; r < rows; r++)
            {
                float y = b.MinY + r * s;
                var pts = new List<SKPoint>(n);
                for (int i = 0; i < n; i++)
                {
                    float x = b.MinX + i * dx;
                    pts.Add(new SKPoint(x, y + amp * MathF.Sin(2f * MathF.PI * (x - b.MinX) / wavelength)));
                }

                if ((r & 1) == 1) pts.Reverse();
                yield return pts;
            }
        }

        private static System.Collections.Generic.IEnumerable<List<SKPoint>> Zigzag(Bounds b, float s)
        {
            float amp = s * 0.45f;
            int rows = (int)MathF.Floor(b.H / s) + 1;
            int n = (int)MathF.Ceiling(b.W / s) + 1;

            for (int r = 0; r < rows; r++)
            {
                float y = b.MinY + r * s;
                var pts = new List<SKPoint>(n);
                for (int i = 0; i < n; i++)
                    pts.Add(new SKPoint(b.MinX + i * s, y + ((i & 1) == 0 ? -amp : amp)));

                if ((r & 1) == 1) pts.Reverse();
                yield return pts;
            }
        }

        private static System.Collections.Generic.IEnumerable<List<SKPoint>> Dots(Bounds b, float s, float jitter)
        {
            var rng = new System.Random(12345);
            float rowPitch = s * 0.866f;
            int rows = (int)MathF.Ceiling(b.H / rowPitch) + 1;
            int cols = (int)MathF.Ceiling(b.W / s) + 2;
            const float half = 0.05f;

            for (int r = 0; r < rows; r++)
            {
                float rowY = b.MinY + r * rowPitch;
                float offset = (r & 1) == 0 ? 0f : s / 2f;

                for (int ci = 0; ci < cols; ci++)
                {
                    int c = (r & 1) == 0 ? ci : cols - 1 - ci;
                    float x = b.MinX + offset + c * s;
                    float y = rowY;

                    if (jitter > 0f)
                    {
                        x += (float)(rng.NextDouble() * 2 - 1) * jitter * s;
                        y += (float)(rng.NextDouble() * 2 - 1) * jitter * s;
                    }

                    yield return new List<SKPoint> { new(x - half, y), new(x + half, y) };
                }
            }
        }

        private static System.Collections.Generic.IEnumerable<List<SKPoint>> Honeycomb(Bounds b, float s)
        {
            float L = s;
            float W = MathF.Sqrt(3f) * L;
            float pitch = 1.5f * L;
            float half = W / 2f;
            int rows = (int)MathF.Ceiling(b.H / pitch) + 2;
            int cols = (int)MathF.Ceiling(b.W / half) + 3;

            for (int r = 0; r < rows; r++)
            {
                float y0 = b.MinY - L + r * pitch;
                var zig = new List<SKPoint>(cols);
                var links = new List<List<SKPoint>>();

                for (int i = 0; i < cols; i++)
                {
                    float x = b.MinX - half + i * half;
                    bool top = ((i & 1) == 0) == ((r & 1) == 0);
                    zig.Add(new SKPoint(x, top ? y0 : y0 + L / 2f));

                    if (!top)
                        links.Add(new List<SKPoint> { new(x, y0 + L / 2f), new(x, y0 + 1.5f * L) });
                }

                if ((r & 1) == 1) zig.Reverse();
                yield return zig;
                foreach (var l in links) yield return l;
            }
        }

        private static System.Collections.Generic.IEnumerable<List<SKPoint>> Spiral(Bounds b, float s)
        {
            float maxR = b.Diag / 2f + s;
            float arc = Math.Clamp(s * 0.75f, 0.25f, 1f);
            var pts = new List<SKPoint>();
            float theta = 0f;

            while (true)
            {
                float r = s * theta / (2f * MathF.PI);
                pts.Add(new SKPoint(b.CX + r * MathF.Cos(theta), b.CY + r * MathF.Sin(theta)));
                if (r > maxR) break;
                theta += arc / MathF.Max(r, arc);
            }

            yield return pts;
        }

        private static System.Collections.Generic.IEnumerable<List<SKPoint>> Radial(Bounds b, float s)
        {
            float R = b.Diag / 2f + s;
            int n = System.Math.Clamp((int)MathF.Ceiling(2f * MathF.PI * R / s), 8, FillEngine.MaxLines);
            var center = new SKPoint(b.CX, b.CY);

            for (int k = 0; k < n; k++)
            {
                float a = 2f * MathF.PI * k / n;
                var end = new SKPoint(b.CX + R * MathF.Cos(a), b.CY + R * MathF.Sin(a));
                yield return (k & 1) == 0
                    ? new List<SKPoint> { center, end }
                    : new List<SKPoint> { end, center };
            }
        }

        private static System.Collections.Generic.IEnumerable<List<SKPoint>> Hilbert(Bounds b, float s)
        {
            float side = MathF.Max(b.W, b.H);
            int order = System.Math.Clamp((int)MathF.Ceiling(MathF.Log2(MathF.Max(side / s, 2f))), 1, 8);
            int n = 1 << order;
            float cell = side / n;

            var pts = new List<SKPoint>(n * n);
            for (int d = 0; d < n * n; d++)
            {
                HilbertD2XY(n, d, out int x, out int y);
                pts.Add(new SKPoint(b.MinX + (x + 0.5f) * cell, b.MinY + (y + 0.5f) * cell));
            }

            yield return pts;
        }

        private static void HilbertD2XY(int n, int d, out int x, out int y)
        {
            x = 0; y = 0;
            int t = d;
            for (int s = 1; s < n; s <<= 1)
            {
                int rx = 1 & (t / 2);
                int ry = 1 & (t ^ rx);

                if (ry == 0)
                {
                    if (rx == 1) { x = s - 1 - x; y = s - 1 - y; }
                    (x, y) = (y, x);
                }

                x += s * rx;
                y += s * ry;
                t /= 4;
            }
        }

        // ---------------------------------------------------------------- clipping

        private static List<SKPoint[]> InsetContours(List<SKPoint[]> contours, float pen)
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

        private static List<(SKPoint a, SKPoint b)> BuildEdges(List<SKPoint[]> region)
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

        private static bool InsideEvenOdd(List<(SKPoint a, SKPoint b)> edges, float px, float py)
        {
            bool inside = false;
            foreach (var (a, b) in edges)
                if ((a.Y > py) != (b.Y > py) &&
                    px < a.X + (py - a.Y) * (b.X - a.X) / (b.Y - a.Y))
                    inside = !inside;

            return inside;
        }

        private static void ClipPolyline(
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