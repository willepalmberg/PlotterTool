using PlotterTool.Models;
using SkiaSharp;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static PlotterTool.Models.MainWindow;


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
            SKPoint newStart = End;

            for (int i = Segments.Count - 1; i >= 0; i--)
            {
                var seg = Segments[i];
                SKPoint prevPt = i == 0 ? Start : Segments[i - 1].End;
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
            SKPoint cur = Start;

            for (int s = 0; s < Segments.Count; s++)
            {
                var seg = Segments[s];
                float r = seg.IsArc ? SKPoint.Distance(cur, seg.Center) : 0f;

                if (!seg.IsArc || r < 1e-4f)
                {
                    pts.Add(seg.End);
                }
                else
                {
                    float a0 = MathF.Atan2(cur.Y - seg.Center.Y, cur.X - seg.Center.X);
                    float a1 = MathF.Atan2(seg.End.Y - seg.Center.Y, seg.End.X - seg.Center.X);
                    float sweep = a1 - a0;

                    if (SKPoint.Distance(cur, seg.End) < 1e-3f)
                        sweep = seg.Clockwise ? 2f * MathF.PI : -2f * MathF.PI;
                    else if (seg.Clockwise)
                        while (sweep <= 0) sweep += 2f * MathF.PI;
                    else
                        while (sweep >= 0) sweep -= 2f * MathF.PI;

                    int steps = Math.Max(4, (int)MathF.Ceiling(MathF.Abs(sweep) * r / maxStepMm));
                    for (int i = 1; i <= steps; i++)
                    {
                        float a = a0 + sweep * (i / (float)steps);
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
        private const int FeedDraw = 1500;
        private const int FeedTravel = 5000;
        private const int GcodeHeaderLines = 4;
        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private List<List<SKPoint>> points = new();
        private List<List<SKPoint>> exportPoints = new();
        private List<Toolpath> exportToolpaths = new();
        private readonly DispatcherTimer playTimer = new();
        private int playStep = 1;
        private ScrollViewer? gcodeScroll;
        public List<GcodeLineItem> gcodeItems = new();
        private bool highlightPending;
        private List<SKPoint[]> exportArrays = new();
        private bool suppressSelection;
        private int generatedSignature;
        public string? _lastExportDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");


        // Omvandlar alla shape objects till punkter och linjer samt sorterar ut för korta linjer
        // Optimiserar även ordningen av objekten
        public void GenerateGcode_Clicked(object sender, RoutedEventArgs e)
        {
            try
            {
                GenerateGcode();
                generatedSignature = ComputeShapeSignature();
                UpdateExportButton();
                GcodeMode();

                RequestRedraw();
                PreviewGcodeCheckbox.IsChecked = true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString());
            }
        }

        public void GenerateGcode()
        {
            var raw = new List<Toolpath>();

            foreach (var s in ShapeObjects)
            {
                if (s.DrawOutline || s.Fill == FillMode.None)
                    raw.AddRange(GetShapeToolpaths(s));

                if (s.Fill != FillMode.None)
                {
                    bool rings = s.Fill is FillMode.Concentric or FillMode.Inset;
                    foreach (var l in ShapeFill.GenerateFillPaths(s))
                        if (l.Count >= 2)
                            raw.Add(rings ? FitArcsToPolyline(l) : ToLineToolpath(l));
                }
            }

            exportToolpaths = OptimizeToolpaths(raw);
            exportPoints = exportToolpaths.Select(tp => tp.FlattenForPreview().ToList()).ToList();
            RebuildPlaybackCache();
        }

        private static Toolpath ToLineToolpath(List<SKPoint> pts)
        {
            var tp = new Toolpath { Start = pts[0] };
            for (int i = 1; i < pts.Count; i++)
                tp.Segments.Add(new ToolpathSegment { End = pts[i] });
            return tp;
        }

        public void ExportGcode_Clicked(object sender, RoutedEventArgs e)
        {
            ExportGcode();
        }

        // Omvandlar kordinaterna till GCode format samt skriver allt till en GCode fil
        public void ExportGcode()
        {
            if (exportPoints == null || exportPoints.Count == 0) return;

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export G-code",
                Filter = "G-code files (*.gcode)|*.gcode|NC files (*.nc)|*.nc|All files (*.*)|*.*",
                DefaultExt = ".gcode",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = $"out_{DateTime.Now:yyyyMMdd_HHmmss}.gcode",
                InitialDirectory = !string.IsNullOrEmpty(_lastExportDir) && Directory.Exists(_lastExportDir)
                    ? _lastExportDir
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            };

            if (dialog.ShowDialog() != true) return;

            File.WriteAllText(dialog.FileName, BuildGcode());
            _lastExportDir = Path.GetDirectoryName(dialog.FileName) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        private string BuildGcode()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("G21 ; Set units to mm");
            sb.AppendLine("G90 ; Set absolute positioning");
            sb.AppendLine(penUpCommand);
            sb.AppendLine();

            bool flipX = origin == "OriginTopRight" || origin == "OriginBottomRight";
            bool flipY = origin == "OriginBottomLeft" || origin == "OriginBottomRight";
            bool invertArcDir = (flipX == flipY);

            foreach (var tp in exportToolpaths)
            {
                if (tp == null || tp.Segments.Count == 0) continue;

                var startM = ToMachine(tp.Start);
                sb.AppendLine($"G00 X{F(startM.X)} Y{F(startM.Y)} F{FeedTravel}");
                sb.AppendLine(penDownCommand + " ; Pen Down");

                SKPoint curWorld = tp.Start;
                SKPoint curM = startM;

                foreach (var seg in tp.Segments)
                {
                    var endM = ToMachine(seg.End);

                    if (!seg.IsArc)
                    {
                        sb.AppendLine($"G01 X{F(endM.X)} Y{F(endM.Y)} F{FeedDraw}");
                    }
                    else
                    {
                        var centerM = ToMachine(seg.Center);
                        float iOffset = centerM.X - curM.X;
                        float jOffset = centerM.Y - curM.Y;

                        bool machineCw = invertArcDir ? !seg.Clockwise : seg.Clockwise;
                        string cmd = machineCw ? "G02" : "G03";

                        sb.AppendLine($"{cmd} X{F(endM.X)} Y{F(endM.Y)} I{F(iOffset)} J{F(jOffset)} F{FeedDraw}");
                    }

                    curWorld = seg.End;
                    curM = endM;
                }

                sb.AppendLine(penUpCommand + " ; Pen Up");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        private List<Toolpath> OptimizeToolpaths(List<Toolpath> paths)
        {
            var optimized = new List<Toolpath>();
            var remaining = paths.Where(p => p != null && p.Segments.Count > 0).ToList();
            if (remaining.Count == 0) return optimized;

            optimized.Add(remaining[0]);
            remaining.RemoveAt(0);

            while (remaining.Count > 0)
            {
                SKPoint currentEnd = optimized[^1].End;
                int bestIndex = 0;
                bool bestReverse = false;
                float bestDistance = float.PositiveInfinity;

                for (int i = 0; i < remaining.Count; i++)
                {
                    float dStart = SKPoint.Distance(currentEnd, remaining[i].Start);
                    float dEnd = SKPoint.Distance(currentEnd, remaining[i].End);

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

        private static List<Toolpath> GetShapeToolpaths(ShapeObject s)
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
                    tp.Segments.Add(new ToolpathSegment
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
                    float rad = Math.Min(s.Radius, Math.Min(r.Width, r.Height) / 2f);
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

        private static Toolpath FitArcsToPolyline(List<SKPoint> pts, float tolerance = 0.05f)
        {
            var tp = new Toolpath { Start = pts[0] };
            int i = 0;
            int n = pts.Count;

            while (i < n - 1)
            {
                // Try fitting the longest circular arc starting at i
                int bestEnd = -1;
                SKPoint bestCenter = default;
                bool bestCw = true;

                for (int end = i + 3; end < n; end++)
                {
                    // Check for a sharp corner inside [i..end] (turning angle > 45 deg)
                    if (HasSharpCorner(pts, i, end, 45f)) break;

                    int mid = (i + end) / 2;
                    if (!TryCircleFrom3Points(pts[i], pts[mid], pts[end], out var center, out float radius))
                        break;

                    // Reject huge near-straight arcs (R > 2000 mm)
                    if (radius > 2000f || radius < 0.1f) break;

                    bool withinTol = true;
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
                        float cross = (pts[mid].X - pts[i].X) * (pts[end].Y - pts[i].Y)
                                    - (pts[mid].Y - pts[i].Y) * (pts[end].X - pts[i].X);
                        bestCw = cross > 0; // In screen/world Y-down coordinates, positive cross = clockwise
                    }
                    else
                    {
                        break;
                    }
                }

                if (bestEnd > i)
                {
                    tp.Segments.Add(new ToolpathSegment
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
                    tp.Segments.Add(new ToolpathSegment
                    {
                        End = pts[i + 1],
                        IsArc = false
                    });
                    i++;
                }
            }

            return tp;
        }

        private static bool HasSharpCorner(List<SKPoint> pts, int start, int end, float maxDeg)
        {
            float cosLimit = MathF.Cos(maxDeg * MathF.PI / 180f);
            for (int k = start + 1; k < end; k++)
            {
                var v1 = pts[k] - pts[k - 1];
                var v2 = pts[k + 1] - pts[k];
                float len1 = v1.Length, len2 = v2.Length;
                if (len1 < 1e-4f || len2 < 1e-4f) continue;
                float dot = (v1.X * v2.X + v1.Y * v2.Y) / (len1 * len2);
                if (dot < cosLimit) return true;
            }
            return false;
        }

        private static bool TryCircleFrom3Points(SKPoint a, SKPoint b, SKPoint c, out SKPoint center, out float radius)
        {
            center = default;
            radius = 0f;
            float d = 2f * (a.X * (b.Y - c.Y) + b.X * (c.Y - a.Y) + c.X * (a.Y - b.Y));
            if (MathF.Abs(d) < 1e-5f) return false;

            float a2 = a.X * a.X + a.Y * a.Y;
            float b2 = b.X * b.X + b.Y * b.Y;
            float c2 = c.X * c.X + c.Y * c.Y;

            float ux = (a2 * (b.Y - c.Y) + b2 * (c.Y - a.Y) + c2 * (a.Y - b.Y)) / d;
            float uy = (a2 * (c.X - b.X) + b2 * (a.X - c.X) + c2 * (b.X - a.X)) / d;

            center = new SKPoint(ux, uy);
            radius = SKPoint.Distance(center, a);
            return true;
        }

        // Hittar vilken Gcode rad som representerar punkten
        private void HighlightGcodeLine()
        {
            if (mode != "gcode" || GcodeList == null || gcodeItems.Count == 0) return;

            int v = (int)GcodeSlider.Value;
            if (v <= 0)
            {
                GcodeList.SelectedIndex = -1;
                gcodeScroll ??= FindScrollViewer(GcodeList);
                gcodeScroll?.ScrollToTop();
                return;
            }

            int line = GcodeHeaderLines;
            int remaining = v;

            for (int pIdx = 0; pIdx < exportToolpaths.Count; pIdx++)
            {
                var tp = exportToolpaths[pIdx];
                int ptsCount = exportPoints[pIdx].Count;
                int segCount = tp.Segments.Count;

                if (remaining <= ptsCount)
                {
                    int pt = remaining - 1;   // 0 = start point, which is the G00 line
                    if (pt > 0)
                    {
                        int segIdx = Array.FindIndex(tp.SegmentEnds, e => e >= pt);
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
        private int LineToPoint(int line)
        {
            if (line < GcodeHeaderLines) return 0;

            int cum = 0;
            int lineStart = GcodeHeaderLines;

            for (int pIdx = 0; pIdx < exportToolpaths.Count; pIdx++)
            {
                var tp = exportToolpaths[pIdx];
                int ptsCount = exportPoints[pIdx].Count;
                int segCount = tp.Segments.Count;
                int blockLines = segCount + 4;
                int rel = line - lineStart;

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

        private static ScrollViewer? FindScrollViewer(DependencyObject root)
        {
            if (root is ScrollViewer sv) return sv;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var found = FindScrollViewer(System.Windows.Media.VisualTreeHelper.GetChild(root, i));
                if (found != null) return found;
            }
            return null;
        }

        private void CenterOnLine(int line)
        {
            gcodeScroll ??= FindScrollViewer(GcodeList);
            if (gcodeScroll == null) return;

            // With virtualization the offset is in rows, so this puts the row in the middle
            double target = line - gcodeScroll.ViewportHeight / 2 + 0.5;
            gcodeScroll.ScrollToVerticalOffset(Math.Max(0, target));
        }

        // Many slider ticks can arrive between two renders, so only the last one is applied
        private void RequestHighlight()
        {
            if (highlightPending) return;
            highlightPending = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                highlightPending = false;
                HighlightGcodeLine();
            });
        }

        private void FillGcodeList()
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
        private SKPoint ToMachine(SKPoint p)
        {
            float w = (float)BuildPlate.Width;
            float h = (float)BuildPlate.Height;

            bool right = origin == "OriginTopRight" || origin == "OriginBottomRight";
            bool bottom = origin == "OriginBottomLeft" || origin == "OriginBottomRight";

            return new SKPoint(
                right ? w - p.X : p.X,
                bottom ? h - p.Y : p.Y);
        }


        // Används för att konvertera ShapeObjects outlines till punkter och linjer
        // Dessa används sedan för att konvertera till GCode
        private static List<SKPoint> GetOutline(ShapeObject s)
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
                            float rad = Math.Min(s.Radius, Math.Min(r.Width, r.Height) / 2f);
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
                                    double a = (c.start + 90.0 * i / seg) * Math.PI / 180.0;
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
                                double a = 2 * Math.PI * i / seg;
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
                            SKFont font = new SKFont(SKTypeface.FromFamilyName("Arial"), 12f);
                            var textPath = font.GetTextPath(s.Text ?? "New text");
                            var bounds = new SKRect();
                            textPath.GetBounds(out bounds);
                            // Center the text within the shape's rectangle
                            float offsetX = r.MidX - bounds.MidX;
                            float offsetY = r.MidY - bounds.MidY;
                            using (var path = new SKPath())
                            {
                                path.AddPath(textPath, offsetX, offsetY);
                                var points = s.ToSKPoints();
                                System.Diagnostics.Debug.WriteLine(points);
                                pts.AddRange(points);
                            }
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
        private static List<List<SKPoint>> GetOutlines(ShapeObject s)
        {
            if (!s.isPath || s.Holes.Count == 0) return new() { GetOutline(s) };

            var m = SKMatrix.CreateRotationDegrees(s.Rotation, s.Center.X, s.Center.Y);
            return s.ToSKContours()
                .Select(c => c.Select(p => m.MapPoint(p)).ToList())
                .ToList();
        }

        private void RebuildPlaybackCache()
        {
            exportArrays = exportPoints.Select(p => p.ToArray()).ToList();
            cumulative = new int[exportArrays.Count];

            int sum = 0;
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
        private List<List<SKPoint>> OptimizeTravelPaths(List<List<SKPoint>> points)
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
                SKPoint currentEnd = lastPath[^1];

                int bestIndex = 0;
                bool bestReverse = false;
                float bestDistance = float.PositiveInfinity;

                for (int i = 0; i < remaining.Count; i++)
                {
                    float dStart = SKPoint.Distance(currentEnd, remaining[i][0]);
                    float dEnd = SKPoint.Distance(currentEnd, remaining[i][^1]);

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

                if (bestReverse)
                {
                    next.Reverse();
                }

                optimized.Add(next);
            }

            return optimized;
        }

        // Hittar en signatur för alla shape objects som används för att avgöra om de har ändrats sedan senaste gcode genereringen
        private int ComputeShapeSignature()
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

                if (s.isPath)
                    foreach (var c in s.ToSKContours())
                        foreach (var p in c) { h.Add(p.X); h.Add(p.Y); }
            }
            return h.ToHashCode();
        }

        private void UpdateExportButton()
        {
            ExportGcodeButton.IsEnabled =
                exportPoints.Count > 0 && ComputeShapeSignature() == generatedSignature;
        }

        private void GcodeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (suppressSelection || mode != "gcode" || GcodeList.SelectedIndex < 0) return;

            playTimer.Stop();
            GcodeSlider.Value = LineToPoint(GcodeList.SelectedIndex);
        }

        private void InitPlayback()
        {
            playTimer.Interval = TimeSpan.FromMilliseconds(16);
            playTimer.Tick += PlayTimer_Tick;
        }

        private void PlayTimer_Tick(object? sender, EventArgs e)
        {
            if (GcodeSlider.Value >= GcodeSlider.Maximum)
            {
                playTimer.Stop();
                return;
            }

            GcodeSlider.Value = Math.Min(GcodeSlider.Value + playStep, GcodeSlider.Maximum);
        }

        private void ClearGcodePreview()
        {
            exportPoints.Clear();
            exportArrays.Clear();
            exportToolpaths.Clear();
            gcodeItems = new();
            GcodeList.ItemsSource = null;
            UpdateExportButton();
            RequestRedraw();
        }
    }
}
