using PlotterTool.Modules.Paths;
using SkiaSharp;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static PlotterTool.Modules.Gcode.MainWindow;

namespace PlotterTool
{
    public readonly struct ToolpathSegment
    {
        public SKPoint End { get; init; }
        public bool IsArc { get; init; }
        public SKPoint Center { get; init; } // World-space arc center
        public bool Clockwise { get; init; } // In world space (Y-down)
    }

    public sealed class Toolpath
    {
        public SKPoint Start { get; set; }
        public List<ToolpathSegment> Segments { get; } = new();

        public SKPoint End => Segments.Count > 0 ? Segments[^1].End : Start;

        public void Reverse()
        {
            if (Segments.Count == 0) return;
            var reversed = new List<ToolpathSegment>(Segments.Count);
            var newStart = End;

            for (int i = Segments.Count - 1; i >= 0; i--)
            {
                var seg = Segments[i];
                var prevPt = i == 0 ? Start : Segments[i - 1].End;

                reversed.Add(new ToolpathSegment
                {
                    End = prevPt,
                    IsArc = seg.IsArc,
                    Center = seg.Center,
                    Clockwise = !seg.Clockwise
                });
            }

            Start = newStart;
            Segments.Clear();
            Segments.AddRange(reversed);
        }

        // Flatten into dense points for SkiaSharp preview & slider scrubbing
        // Index in the flattened points where each segment ends
        public int[] SegmentEnds { get; private set; } = Array.Empty<int>();

        public SKPoint[] FlattenForPreview(float maxStepMm = 0.5f)
        {
            var pts = new List<SKPoint> { Start };
            var ends = new int[Segments.Count];
            var cur = Start;

            for (int s = 0; s < Segments.Count; s++)
            {
                var seg = Segments[s];
                var r = seg.IsArc ? SKPoint.Distance(cur, seg.Center) : 0f;

                if (!seg.IsArc || r < 1e-4f)
                {
                    pts.Add(seg.End);
                }
                else
                {
                    var a0 = MathF.Atan2(cur.Y - seg.Center.Y, cur.X - seg.Center.X);
                    var a1 = MathF.Atan2(seg.End.Y - seg.Center.Y, seg.End.X - seg.Center.X);
                    var sweep = a1 - a0;

                    if (SKPoint.Distance(cur, seg.End) < 1e-3f)
                        sweep = seg.Clockwise ? 2f * MathF.PI : -2f * MathF.PI;
                    else if (seg.Clockwise)
                        while (sweep <= 0) sweep += 2f * MathF.PI;
                    else
                        while (sweep >= 0) sweep -= 2f * MathF.PI;

                    var steps = Math.Max(4, (int)MathF.Ceiling(MathF.Abs(sweep) * r / maxStepMm));

                    for (int i = 1; i <= steps; i++)
                    {
                        var a = a0 + sweep * (i / (float)steps);
                        pts.Add(new SKPoint(seg.Center.X + r * MathF.Cos(a), seg.Center.Y + r * MathF.Sin(a)));
                    }
                }

                ends[s] = pts.Count - 1;
                cur = seg.End;
            }

            SegmentEnds = ends;
            return pts.ToArray();
        }
    }
    public partial class MainWindow
    {
        const int GcodeHeaderLines = 4;
        static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        List<List<SKPoint>> points = new();
        List<List<SKPoint>> exportPoints = new();
        List<Toolpath> exportToolpaths = new();
        readonly DispatcherTimer playTimer = new();
        int playStep = 1;
        ScrollViewer? gcodeScroll;
        public List<GcodeLineItem> gcodeItems = new();
        bool highlightPending;
        List<SKPoint[]> exportArrays = new();
        bool suppressSelection;
        int generatedSignature;
        public string? _lastExportDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

        static Toolpath ToLineToolpath(List<SKPoint> pts)
        {
            var tp = new Toolpath { Start = pts[0] };

            for (int i = 1; i < pts.Count; i++)
                tp.Segments.Add(new ToolpathSegment { End = pts[i] });

            return tp;
        }

        static List<Toolpath> GetShapeToolpaths(ShapeObject s)
        {
            var m = SKMatrix.CreateRotationDegrees(s.Rotation, s.Center.X, s.Center.Y);

            if (!s.isPath)
            {
                var r = s.ToSKRect();

                if (s.Shape == "circle" && MathF.Abs(r.Width - r.Height) < 0.01f)
                {
                    var center = m.MapPoint(new SKPoint(r.MidX, r.MidY));
                    var start = m.MapPoint(new SKPoint(r.Right, r.MidY));
                    var tp = new Toolpath { Start = start };

                    tp.Segments
                        .Add(new ToolpathSegment
                    {
                        End = start, // Full 360° circle back to start
                        IsArc = true,
                        Center = center,
                        Clockwise = true
                    });

                    return new List<Toolpath> { tp };
                }

                if (s.Shape == "roundrect" && s.Radius > 0.01f)
                {
                    var rad = Math.Min(s.Radius, Math.Min(r.Width, r.Height) / 2f);
                    var tl = m.MapPoint(new SKPoint(r.Left + rad, r.Top));
                    var tr = m.MapPoint(new SKPoint(r.Right - rad, r.Top));
                    var rt = m.MapPoint(new SKPoint(r.Right, r.Top + rad));
                    var rb = m.MapPoint(new SKPoint(r.Right, r.Bottom - rad));
                    var br = m.MapPoint(new SKPoint(r.Right - rad, r.Bottom));
                    var bl = m.MapPoint(new SKPoint(r.Left + rad, r.Bottom));
                    var lb = m.MapPoint(new SKPoint(r.Left, r.Bottom - rad));
                    var lt = m.MapPoint(new SKPoint(r.Left, r.Top + rad));

                    var cTR = m.MapPoint(new SKPoint(r.Right - rad, r.Top + rad));
                    var cBR = m.MapPoint(new SKPoint(r.Right - rad, r.Bottom - rad));
                    var cBL = m.MapPoint(new SKPoint(r.Left + rad, r.Bottom - rad));
                    var cTL = m.MapPoint(new SKPoint(r.Left + rad, r.Top + rad));

                    var tp = new Toolpath { Start = tl };

                    if (SKPoint.Distance(tl, tr) > 1e-3f)
                        tp.Segments.Add(new ToolpathSegment { End = tr, IsArc = false });

                    tp.Segments.Add(new ToolpathSegment { End = rt, IsArc = true, Center = cTR, Clockwise = true });

                    if (SKPoint.Distance(rt, rb) > 1e-3f)
                        tp.Segments.Add(new ToolpathSegment { End = rb, IsArc = false });

                    tp.Segments.Add(new ToolpathSegment { End = br, IsArc = true, Center = cBR, Clockwise = true });

                    if (SKPoint.Distance(br, bl) > 1e-3f)
                        tp.Segments.Add(new ToolpathSegment { End = bl, IsArc = false });

                    tp.Segments.Add(new ToolpathSegment { End = lb, IsArc = true, Center = cBL, Clockwise = true });

                    if (SKPoint.Distance(lb, lt) > 1e-3f)
                        tp.Segments.Add(new ToolpathSegment { End = lt, IsArc = false });

                    tp.Segments.Add(new ToolpathSegment { End = tl, IsArc = true, Center = cTL, Clockwise = true });

                    return new List<Toolpath> { tp };
                }
            }

            // For paths, text, stretched ovals, polygons, and concentric rings:
            // Fit circular arcs to smooth curves while preserving sharp corners
            return GetOutlines(s)
                .Where(pts => pts.Count >= 2)
                .Select(pts => FitArcsToPolyline(pts))
                .ToList();
        }

        static Toolpath FitArcsToPolyline(List<SKPoint> pts, float tolerance = 0.05f)
        {
            var tp = new Toolpath { Start = pts[0] };
            var i = 0;
            var n = pts.Count;

            while (i < n - 1)
            {
                // Try fitting the longest circular arc starting at i
                var bestEnd = -1;
                var bestCenter = default(SKPoint);
                var bestCw = true;


                for (int end = i + 3; end < n; end++)
                {
                    // Check for a sharp corner inside [i..end] (turning angle > 45 deg)
                    if (HasSharpCorner(pts, i, end, 45f)) break;

                    var mid = (i + end) / 2;

                    if (!TryCircleFrom3Points(pts[i], pts[mid], pts[end], out var center, out float radius))
                        break;

                    var chordLen = SKPoint.Distance(pts[i], pts[end]);
                    if (radius > 500f || radius < 0.05f || radius > chordLen * 10f) break;

                    var withinTol = true;

                    for (int k = i; k < end && withinTol; k++)
                    {
                        var chordMid = new SKPoint((pts[k].X + pts[k + 1].X) * 0.5f, (pts[k].Y + pts[k + 1].Y) * 0.5f);

                        if (radius - SKPoint.Distance(chordMid, center) > tolerance)
                            withinTol = false;
                    }

                    // Also verify midpoints of chords stay within tolerance (prevents 180°+ ambiguity)
                    for (int k = i; k < end && withinTol; k++)
                    {
                        var chordMid = new SKPoint((pts[k].X + pts[k + 1].X) * 0.5f, (pts[k].Y + pts[k + 1].Y) * 0.5f);

                        if (SKPoint.Distance(chordMid, center) > radius + tolerance)
                            withinTol = false;
                    }

                    if (withinTol)
                    {
                        bestEnd = end;
                        bestCenter = center;

                        var cross = (pts[mid].X - pts[i].X) * (pts[end].Y - pts[i].Y)
                                    - (pts[mid].Y - pts[i].Y) * (pts[end].X - pts[i].X);

                        bestCw = cross > 0;
                    }
                    else
                    {
                        break;
                    }
                }

                if (bestEnd > i)
                {
                    tp.Segments
                        .Add(new ToolpathSegment
                    {
                        End = pts[bestEnd],
                        IsArc = true,
                        Center = bestCenter,
                        Clockwise = bestCw
                    });

                    i = bestEnd;
                }
                else
                {
                    tp.Segments
                        .Add(new ToolpathSegment
                    {
                        End = pts[i + 1],
                        IsArc = false
                    });

                    i++;
                }
            }

            return tp;
        }

        static bool HasSharpCorner(List<SKPoint> pts, int start, int end, float maxDeg)
        {
            var cosLimit = MathF.Cos(maxDeg * MathF.PI / 180f);

            for (int k = start + 1; k < end; k++)
            {
                var v1 = pts[k] - pts[k - 1];
                var v2 = pts[k + 1] - pts[k];
                float len1 = v1.Length, len2 = v2.Length;
                if (len1 < 1e-4f || len2 < 1e-4f) continue;
                var dot = (v1.X * v2.X + v1.Y * v2.Y) / (len1 * len2);
                if (dot < cosLimit) return true;
            }

            return false;
        }

        static bool TryCircleFrom3Points(SKPoint a, SKPoint b, SKPoint c, out SKPoint center, out float radius)
        {
            center = default;
            radius = 0f;

            double ax = a.X, ay = a.Y;
            double bx = b.X, by = b.Y;
            double cx = c.X, cy = c.Y;

            double d = 2.0 * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
            if (Math.Abs(d) < 1e-7) return false;

            double a2 = ax * ax + ay * ay;
            double b2 = bx * bx + by * by;
            double c2 = cx * cx + cy * cy;

            double ux = (a2 * (by - cy) + b2 * (cy - ay) + c2 * (ay - by)) / d;
            double uy = (a2 * (cx - bx) + b2 * (ax - cx) + c2 * (bx - ax)) / d;

            double dx = ux - ax;
            double dy = uy - ay;

            center = new SKPoint((float)ux, (float)uy);
            radius = (float)Math.Sqrt(dx * dx + dy * dy);
            return true;
        }

        // --- Curve flattening helpers for text outlines ---

        static void FlattenQuadToPoints(List<SKPoint> pts, SKPoint p0, SKPoint p1, SKPoint p2, float tolerance = 0.05f)
        {
            // Adaptive subdivision based on curve flatness
            var stack = new Stack<(SKPoint a, SKPoint b, SKPoint c)>();
            stack.Push((p0, p1, p2));

            while (stack.Count > 0)
            {
                var (a, b, c) = stack.Pop();
                // Check if curve is flat enough (distance from midpoint to chord)
                var mid = new SKPoint((a.X + 2 * b.X + c.X) * 0.25f, (a.Y + 2 * b.Y + c.Y) * 0.25f);
                var chordMid = new SKPoint((a.X + c.X) * 0.5f, (a.Y + c.Y) * 0.5f);
                float dx = mid.X - chordMid.X, dy = mid.Y - chordMid.Y;
                float dist = dx * dx + dy * dy;

                if (dist > tolerance * tolerance)
                {
                    // Subdivide
                    var ab = new SKPoint((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);
                    var bc = new SKPoint((b.X + c.X) * 0.5f, (b.Y + c.Y) * 0.5f);
                    var abc = new SKPoint((ab.X + bc.X) * 0.5f, (ab.Y + bc.Y) * 0.5f);
                    stack.Push((abc, bc, c));
                    stack.Push((a, ab, abc));
                }
                else
                {
                    pts.Add(c);
                }
            }
        }

        static void FlattenCubicToPoints(List<SKPoint> pts, SKPoint p0, SKPoint p1, SKPoint p2, SKPoint p3, float tolerance = 0.05f)
        {
            var stack = new Stack<(SKPoint a, SKPoint b, SKPoint c, SKPoint d)>();
            stack.Push((p0, p1, p2, p3));

            while (stack.Count > 0)
            {
                var (a, b, c, d) = stack.Pop();
                // Check flatness using midpoint distance from chord
                var q0 = new SKPoint((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);
                var q1 = new SKPoint((b.X + c.X) * 0.5f, (b.Y + c.Y) * 0.5f);
                var q2 = new SKPoint((c.X + d.X) * 0.5f, (c.Y + d.Y) * 0.5f);
                var r0 = new SKPoint((q0.X + q1.X) * 0.5f, (q0.Y + q1.Y) * 0.5f);
                var r1 = new SKPoint((q1.X + q2.X) * 0.5f, (q1.Y + q2.Y) * 0.5f);
                var mid = new SKPoint((r0.X + r1.X) * 0.5f, (r0.Y + r1.Y) * 0.5f);
                var chordMid = new SKPoint((a.X + d.X) * 0.5f, (a.Y + d.Y) * 0.5f);
                float dx = mid.X - chordMid.X, dy = mid.Y - chordMid.Y;
                float dist = dx * dx + dy * dy;

                if (dist > tolerance * tolerance)
                {
                    // Subdivide (de Casteljau)
                    var s = new SKPoint((r0.X + r1.X) * 0.5f, (r0.Y + r1.Y) * 0.5f);
                    stack.Push((s, r1, q2, d));
                    stack.Push((a, q0, r0, s));
                }
                else
                {
                    pts.Add(d);
                }
            }
        }

        static void FlattenConicToPoints(List<SKPoint> pts, SKPoint p0, SKPoint p1, SKPoint p2, float weight, float tolerance = 0.05f)
        {
            // Conic (rational quadratic) - use midpoint subdivision
            var stack = new Stack<(SKPoint a, SKPoint b, SKPoint c, float w)>();
            stack.Push((p0, p1, p2, weight));

            while (stack.Count > 0)
            {
                var (a, b, c, w) = stack.Pop();
                // Evaluate at t=0.5
                float u = 1f - 0.5f;
                float denom = u * u + 2 * u * 0.5f * w + 0.5f * 0.5f;
                var mid = new SKPoint(
                    (u * u * a.X + 2 * u * 0.5f * w * b.X + 0.5f * 0.5f * c.X) / denom,
                    (u * u * a.Y + 2 * u * 0.5f * w * b.Y + 0.5f * 0.5f * c.Y) / denom);
                var chordMid = new SKPoint((a.X + c.X) * 0.5f, (a.Y + c.Y) * 0.5f);
                float dx = mid.X - chordMid.X, dy = mid.Y - chordMid.Y;
                float dist = dx * dx + dy * dy;

                if (dist > tolerance * tolerance)
                {
                    // Subdivide conic at t=0.5
                    float wMid = w * 0.5f / (0.5f * w + 0.5f * 1f);
                    var aMid = new SKPoint((a.X + b.X) * 0.5f, (a.Y + b.Y) * 0.5f);
                    var bMid = new SKPoint((b.X + c.X) * 0.5f, (b.Y + c.Y) * 0.5f);
                    var cMid = new SKPoint((aMid.X + bMid.X) * 0.5f, (aMid.Y + bMid.Y) * 0.5f);
                    stack.Push((cMid, bMid, c, wMid));
                    stack.Push((a, aMid, cMid, wMid));
                }
                else
                {
                    pts.Add(c);
                }
            }
        }

        // Hittar vilken Gcode rad som representerar punkten
        void HighlightGcodeLine()
        {
            if (mode != "gcode" || GcodeList == null || gcodeItems.Count == 0) return;

            var v = (int)GcodeSlider.Value;

            if (v <= 0)
            {
                GcodeList.SelectedIndex = -1;
                gcodeScroll ??= FindScrollViewer(GcodeList);
                gcodeScroll?.ScrollToTop();
                return;
            }

            var line = GcodeHeaderLines;
            var remaining = v;

            for (int pIdx = 0; pIdx < exportToolpaths.Count; pIdx++)
            {
                var tp = exportToolpaths[pIdx];
                var ptsCount = exportPoints[pIdx].Count;
                var segCount = tp.Segments.Count;

                if (remaining <= ptsCount)
                {
                    var pt = remaining - 1;   // 0 = start point, which is the G00 line

                    if (pt > 0)
                    {
                        var segIdx = Array.FindIndex(tp.SegmentEnds, e => e >= pt);
                        line += 2 + (segIdx < 0 ? segCount - 1 : segIdx);
                    }

                    break;
                }

                remaining -= ptsCount;
                line += segCount + 4;   // G00 + pen down + segments + pen up + blank
            }

            if (line >= gcodeItems.Count) line = gcodeItems.Count - 1;

            suppressSelection = true;
            GcodeList.SelectedIndex = line;
            suppressSelection = false;
            CenterOnLine(line);
        }

        // Hittar vilken punkt som representerar Gcode raden
        int LineToPoint(int line)
        {
            if (line < GcodeHeaderLines) return 0;

            var cum = 0;
            var lineStart = GcodeHeaderLines;

            for (int pIdx = 0; pIdx < exportToolpaths.Count; pIdx++)
            {
                var tp = exportToolpaths[pIdx];
                var ptsCount = exportPoints[pIdx].Count;
                var segCount = tp.Segments.Count;
                var blockLines = segCount + 4;
                var rel = line - lineStart;

                if (rel < blockLines)
                {
                    if (rel <= 1) return cum + 1;
                    if (rel >= segCount + 2) return cum + ptsCount;
                    return cum + tp.SegmentEnds[rel - 2] + 1;
                }

                cum += ptsCount;
                lineStart += blockLines;
            }

            return cum;
        }

        static ScrollViewer? FindScrollViewer(DependencyObject root)
        {
            if (root is ScrollViewer sv) return sv;

            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var found = FindScrollViewer(System.Windows.Media.VisualTreeHelper.GetChild(root, i));
                if (found != null) return found;
            }

            return null;
        }

        void CenterOnLine(int line)
        {
            gcodeScroll ??= FindScrollViewer(GcodeList);
            if (gcodeScroll == null) return;

            // With virtualization the offset is in rows, so this puts the row in the middle
            var target = line - gcodeScroll.ViewportHeight / 2 + 0.5;
            gcodeScroll.ScrollToVerticalOffset(Math.Max(0, target));
        }

        // Many slider ticks can arrive between two renders, so only the last one is applied
        void RequestHighlight()
        {
            if (highlightPending) return;
            highlightPending = true;

            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                highlightPending = false;
                HighlightGcodeLine();
            });
        }

        void FillGcodeList()
        {
            gcodeItems = BuildGcode()
                .Split('\n')
                .Select(l => ParseLine(l.TrimEnd('\r')))
                .ToList();

            GcodeList.ItemsSource = gcodeItems;
        }

        // Konverterar en punkt till en punkt på maskinen baserat på origin punkten
        // Mpnga maskiner har X och Y åt olika håll så denna funktion anpassar
        // gcode baserat på inställningen
        SKPoint ToMachine(SKPoint p)
        {
            var w = (float)BuildPlate.Width;
            var h = (float)BuildPlate.Height;

            var right = origin == "OriginTopRight" || origin == "OriginBottomRight";
            var bottom = origin == "OriginBottomLeft" || origin == "OriginBottomRight";

            return new SKPoint(
                right ? w - p.X : p.X,
                bottom ? h - p.Y : p.Y);
        }

        // Används för att konvertera ShapeObjects outlines till punkter och linjer
        // Dessa används sedan för att konvertera till GCode
        static List<SKPoint> GetOutline(ShapeObject s)
        {
            var pts = new List<SKPoint>();

            if (s.isPath)
            {
                pts.AddRange(s.ToSKPoints());
            }
            else
            {
                var r = s.ToSKRect();

                switch (s.Shape)
                {
                    case "rect":
                        pts.Add(new SKPoint(r.Left, r.Top));
                        pts.Add(new SKPoint(r.Right, r.Top));
                        pts.Add(new SKPoint(r.Right, r.Bottom));
                        pts.Add(new SKPoint(r.Left, r.Bottom));
                        pts.Add(new SKPoint(r.Left, r.Top));
                        break;

                    case "roundrect":
                        {
                            var rad = Math.Min(s.Radius, Math.Min(r.Width, r.Height) / 2f);
                            const int seg = 8;

                            var corners = new (float cx, float cy, float start)[]
                            {
                            (r.Left + rad,  r.Top + rad,    180f),
                            (r.Right - rad, r.Top + rad,    270f),
                            (r.Right - rad, r.Bottom - rad,   0f),
                            (r.Left + rad,  r.Bottom - rad,  90f),
                            };

                            foreach (var c in corners)
                                for (int i = 0; i <= seg; i++)
                                {
                                    var a = (c.start + 90.0 * i / seg) * Math.PI / 180.0;

                                    pts.Add(new SKPoint(c.cx + rad * (float)Math.Cos(a),
                                                        c.cy + rad * (float)Math.Sin(a)));
                                }

                            pts.Add(pts[0]);
                            break;
                        }

                    case "circle":
                        {
                            const int seg = 64;

                            for (int i = 0; i <= seg; i++)
                            {
                                var a = 2 * Math.PI * i / seg;

                                pts.Add(new SKPoint(r.MidX + r.Width / 2f * (float)Math.Cos(a),
                                                    r.MidY + r.Height / 2f * (float)Math.Sin(a)));
                            }

                            break;
                        }

                    case "triangle":
                        pts.Add(new SKPoint(r.Left, r.Bottom));
                        pts.Add(new SKPoint(r.Right, r.Bottom));
                        pts.Add(new SKPoint(r.MidX, r.Top));
                        pts.Add(new SKPoint(r.Left, r.Bottom));
                        break;

                    case "text":
                        {
                            System.Diagnostics.Debug.WriteLine($"Generating outline for text: {s.Text}");
                            var typeface = SKTypeface.FromFamilyName(s.FontFamily) ?? SKTypeface.Default;
                            using var font = new SKFont(typeface, s.FontSize);
                            var textPath = font.GetTextPath(s.Text ?? "New text");
                            var bounds = new SKRect();
                            textPath.GetBounds(out bounds);
                            // Center the text within the shape's rectangle
                            var offsetX = r.MidX - bounds.MidX;
                            var offsetY = r.MidY - bounds.MidY;

                            using var builder = new SKPathBuilder();
                            builder.AddPath(textPath, offsetX, offsetY);
                            using var path = builder.Detach();

                            // Properly flatten the text path to points (handles Bezier curves)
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
                                            pts.Add(contourStart.Value); // Close previous contour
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
                            // Close final contour if not closed
                            if (contourStart.HasValue)
                                pts.Add(contourStart.Value);

                            break;
                        }
                }
            }

            var c0 = s.Center;
            var m = SKMatrix.CreateRotationDegrees(s.Rotation, c0.X, c0.Y);

            for (int i = 0; i < pts.Count; i++)
                pts[i] = m.MapPoint(pts[i]);

            return pts;
        }

        // Får alla outlines för ett shape object, även hål i objektet
        static List<List<SKPoint>> GetOutlines(ShapeObject s)
        {
            if (!s.isPath || s.Holes.Count == 0) return new() { GetOutline(s) };

            var m = SKMatrix.CreateRotationDegrees(s.Rotation, s.Center.X, s.Center.Y);

            return s.ToSKContours()
                .Select(c => c.Select(p => m.MapPoint(p)).ToList())
                .ToList();
        }

        void RebuildPlaybackCache()
        {
            exportArrays = exportPoints.Select(p => p.ToArray()).ToList();
            cumulative = new int[exportArrays.Count];

            var sum = 0;

            for (int i = 0; i < exportArrays.Count; i++)
            {
                sum += exportArrays[i].Length;
                cumulative[i] = sum;
            }

            doneDrawBuilder.Reset();
            doneTravelBuilder.Reset();
            doneDraw?.Dispose();
            doneTravel?.Dispose();
            doneDraw = null;
            doneTravel = null;
            donePaths = 0;
            doneDirty = true;
        }

        // Sorterar och byter håll på linjer för att minimera travel distansen för pennan vilket gör utskriftstiderna mycket kortare
        List<List<SKPoint>> OptimizeTravelPaths(List<List<SKPoint>> points)
        {
            Debug.WriteLine($"paths: {points?.Count}, empty: {points?.Count(p => p == null || p.Count == 0)}");
            var optimized = new List<List<SKPoint>>();
            if (points == null) return optimized;

            var remaining = points.Where(p => p != null && p.Count > 0).ToList();
            if (remaining.Count == 0) return optimized;

            optimized.Add(remaining[0]);
            remaining.RemoveAt(0);

            while (remaining.Count > 0)
            {
                var lastPath = optimized[^1];
                var currentEnd = lastPath[^1];

                var bestIndex = 0;
                var bestReverse = false;
                var bestDistance = float.PositiveInfinity;

                for (int i = 0; i < remaining.Count; i++)
                {
                    var dStart = SKPoint.Distance(currentEnd, remaining[i][0]);
                    var dEnd = SKPoint.Distance(currentEnd, remaining[i][^1]);

                    if (dStart < bestDistance)
                    {
                        bestDistance = dStart;
                        bestIndex = i;
                        bestReverse = false;
                    }

                    if (dEnd < bestDistance)
                    {
                        bestDistance = dEnd;
                        bestIndex = i;
                        bestReverse = true;
                    }
                }

                var next = remaining[bestIndex];
                remaining.RemoveAt(bestIndex);

                if (bestReverse) next.Reverse();

                optimized.Add(next);
            }

            return optimized;
        }

        // Hittar en signatur för alla shape objects som används för att avgöra om de har ändrats sedan senaste gcode genereringen
        int ComputeShapeSignature()
        {
            var h = new HashCode();
            h.Add(ShapeObjects.Count);

            foreach (var s in ShapeObjects)
            {
                h.Add(s.Shape);
                h.Add(s.isPath);
                h.Add(s.Center.X); h.Add(s.Center.Y);
                h.Add(s.Width); h.Add(s.Height);
                h.Add(s.Scale); h.Add(s.Rotation);
                h.Add(s.Radius);
                h.Add(s.Fill);
                h.Add(s.FillSpacing);
                h.Add(s.FillAngle);
                h.Add(s.DrawOutline);
                h.Add(s.PenWidth);
                h.Add(s.InsetCount);
                h.Add(feedDraw);
                h.Add(feedTravel);

                if (s.isPath)
                    foreach (var c in s.ToSKContours())
                        foreach (var p in c) { h.Add(p.X); h.Add(p.Y); }
            }

            return h.ToHashCode();
        }

        void UpdateExportButton()
        {
            ExportGcodeButton.IsEnabled =
                exportPoints.Count > 0 && ComputeShapeSignature() == generatedSignature;
        }

        void GcodeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (suppressSelection || mode != "gcode" || GcodeList.SelectedIndex < 0) return;

            playTimer.Stop();
            GcodeSlider.Value = LineToPoint(GcodeList.SelectedIndex);
        }

        void InitPlayback()
        {
            playTimer.Interval = TimeSpan.FromMilliseconds(16);
            playTimer.Tick += PlayTimer_Tick;
        }

        void PlayTimer_Tick(object? sender, EventArgs e)
        {
            if (GcodeSlider.Value >= GcodeSlider.Maximum)
            {
                playTimer.Stop();
                return;
            }

            GcodeSlider.Value = Math.Min(GcodeSlider.Value + playStep, GcodeSlider.Maximum);
        }

        void ClearGcodePreview()
        {
            exportPoints.Clear();
            exportArrays.Clear();
            exportToolpaths.Clear();
            HideGcodeStats();
            generatedGcode = "";
            gcodeItems = new();
            GcodeList.ItemsSource = null;
            UpdateExportButton();
            RequestRedraw();
        }
    }
}