using PlotterTool.Models;
using SkiaSharp;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection.Emit;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static PlotterTool.Models.MainWindow;


namespace PlotterTool
{
    public partial class MainWindow
    {
        private const int FeedDraw = 1500;
        private const int FeedTravel = 5000;
        private const int GcodeHeaderLines = 4;
        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private List<List<SKPoint>> points = new();
        private List<List<SKPoint>> exportPoints = new();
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
            var raw = new List<List<SKPoint>>();

            foreach (var s in ShapeObjects)
            {
                if (s.DrawOutline)
                {
                    foreach (var pts in GetOutlines(s))
                        if (pts.Count >= 2) raw.Add(pts);
                }

                if (s.Fill != FillMode.None)
                {
                    foreach (var fillLine in ShapeFill.GenerateFillPaths(s))
                        if (fillLine.Count >= 2) raw.Add(fillLine);
                }
            }

            exportPoints = OptimizeTravelPaths(raw);
            RebuildPlaybackCache();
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

            foreach (var path in exportPoints)
            {
                if (path == null || path.Count < 2) continue;

                var start = ToMachine(path[0]);
                sb.AppendLine($"G0 X{F(start.X)} Y{F(start.Y)} F{FeedTravel}");
                sb.AppendLine(penDownCommand + " ; Pen Down");

                for (int i = 1; i < path.Count; i++)
                {
                    var p = ToMachine(path[i]);
                    sb.AppendLine($"G1 X{F(p.X)} Y{F(p.Y)} F{FeedDraw}");
                }

                sb.AppendLine(penUpCommand + " ; Pen Up");
                sb.AppendLine();
            }
            return sb.ToString();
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

            foreach (var path in exportPoints)
            {
                if (path == null || path.Count < 2) continue;

                if (remaining <= path.Count)
                {
                    int k = remaining - 1;
                    line += k == 0 ? 0 : k + 1;
                    break;
                }

                remaining -= path.Count;
                line += path.Count + 3;
            }

            if (line >= gcodeItems.Count) line = gcodeItems.Count - 1;

            suppressSelection = true;
            GcodeList.SelectedIndex = line;
            suppressSelection = false;
            CenterOnLine(line);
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

        // Hittar vilken punkt som representerar Gcode raden
        private int LineToPoint(int line)
        {
            if (line < GcodeHeaderLines) return 0;

            int cum = 0;
            int lineStart = GcodeHeaderLines;

            foreach (var path in exportPoints)
            {
                if (path == null || path.Count < 2) continue;

                int n = path.Count;
                int rel = line - lineStart;

                if (rel < n + 3)
                {
                    int k;
                    if (rel <= 1) k = 0;
                    else if (rel <= n) k = rel - 1;
                    else k = n - 1;
                    return cum + k + 1;
                }

                cum += n;
                lineStart += n + 3;
            }

            return cum;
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
            gcodeItems = new();
            GcodeList.ItemsSource = null;
            UpdateExportButton();
            RequestRedraw();
        }
    }
}
