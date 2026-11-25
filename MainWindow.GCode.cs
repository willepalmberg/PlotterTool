using PlotterTool.Models;
using SkiaSharp;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;


namespace PlotterTool
{
    

    public partial class MainWindow
    {
        private sealed class GcodeLineItem : INotifyPropertyChanged
        {
            public string Text { get; init; } = "";
            public string Cmd { get; init; } = "";
            public string XPre { get; init; } = "";
            public string XNum { get; init; } = "";
            public string YPre { get; init; } = "";
            public string YNum { get; init; } = "";
            public string Rest { get; init; } = "";
            public string Comment { get; init; } = "";

            private bool isSelected;
            public bool IsSelected
            {
                get => isSelected;
                set
                {
                    if (isSelected == value) return;
                    isSelected = value;
                    PropertyChanged?.Invoke(this, new(nameof(IsSelected)));
                    PropertyChanged?.Invoke(this, new(nameof(CmdBrush)));
                    PropertyChanged?.Invoke(this, new(nameof(XBrush)));
                    PropertyChanged?.Invoke(this, new(nameof(YBrush)));
                    PropertyChanged?.Invoke(this, new(nameof(RestBrush)));
                    PropertyChanged?.Invoke(this, new(nameof(CommentBrush)));
                    PropertyChanged?.Invoke(this, new(nameof(FeedBrush)));
                }
            }

            public Brush CmdBrush => isSelected ? Brushes.White
                : Cmd == "M3" ? BrushPenDown
                : Cmd == "M5" ? BrushPenUp
                : BrushCmd;
            
            public Brush XBrush => isSelected ? Brushes.White : BrushX;
            public Brush YBrush => isSelected ? Brushes.White : BrushY;
            public Brush RestBrush => isSelected ? Brushes.White : BrushCoord;
            public Brush CommentBrush => isSelected ? Brushes.White : BrushComment;
            public Brush FeedBrush => isSelected ? Brushes.White : BrushFeed;


            public event PropertyChangedEventHandler? PropertyChanged;
            public override string ToString() => Text;

        }

        private const string PenUpCmd = "M5 ; pen up";
        private const string PenDownCmd = "M3 S100 ; pen down";
        private const int FeedDraw = 1500;
        private const int FeedTravel = 5000;
        private const int GcodeHeaderLines = 4;
        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private List<List<SKPoint>> points = new();
        private List<List<SKPoint>> exportPoints = new();
        private readonly DispatcherTimer playTimer = new();
        private int playStep = 1;

        private List<GcodeLineItem> gcodeItems = new();
        private ScrollViewer? gcodeScroll;
        private bool highlightPending;
        private List<SKPoint[]> exportArrays = new();
        private bool suppressSelection;
        private int generatedSignature;


        private static Brush Frozen(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }

        private static readonly Brush BrushCmd = Frozen("#FFC792EA");  // command: purple
        private static readonly Brush BrushCoord = Frozen("#FF82AAFF");  // X / Y values: light blue
        private static readonly Brush BrushX = Frozen("#FFFF5370");   // X: red
        private static readonly Brush BrushY = Frozen("#FFC3E88D");
        private static readonly Brush BrushComment = Frozen("#FF808080");  // comments: grey
        private static readonly Brush BrushFeed = Frozen("#FF5C6370");
        private static readonly Brush BrushPenDown = Frozen("#FF7DDB7D");
        private static readonly Brush BrushPenUp = Frozen("#FFFFC857");

        private static GcodeLineItem ParseLine(string line)
        {
            static string Fmt(string s) =>
                double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
                    ? d.ToString("0.000", CultureInfo.InvariantCulture).PadLeft(6)
                    : s;

            string code = line, comment = "";
            int semi = line.IndexOf(';');
            if (semi >= 0)
            {
                code = line[..semi];
                comment = " " + line[semi..];
            }

            var tokens = code.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            string cmd = tokens.Length > 0 ? tokens[0] : "";
            string xPre = "", xNum = "", yPre = "", yNum = "", rest = "";

            for (int i = 1; i < tokens.Length; i++)
            {
                var t = tokens[i];
                if (t.StartsWith('X')) { xPre = " X"; xNum = Fmt(t[1..]); }
                else if (t.StartsWith('Y')) { yPre = " Y"; yNum = Fmt(t[1..]); }
                else rest += " " + t;
            }


            return new GcodeLineItem
            {
                Text = line,
                Cmd = cmd,
                XPre = xPre,
                XNum = xNum,
                YPre = yPre,
                YNum = yNum,
                Rest = rest,
                Comment = comment
            };
        }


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

                ShapeObjectLayer.InvalidateVisual();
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
                var pts = GetOutline(s);
                if (pts.Count < 2) continue;
                raw.Add(pts);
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
            File.WriteAllText(@"C:\Users\wille.palmberg\Downloads\out.gcode", BuildGcode());
        }

        private string BuildGcode()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("G21 ; Set units to mm");
            sb.AppendLine("G90 ; Set Absolute positioning");
            sb.AppendLine("G28 ; Auto Home");
            sb.AppendLine();

            foreach (var path in exportPoints)
            {
                if (path == null || path.Count < 2) continue;

                var start = ToMachine(path[0]);
                sb.AppendLine($"G0 X{F(start.X)} Y{F(start.Y)} F{FeedTravel}");
                sb.AppendLine(PenDownCmd);

                for (int i = 1; i < path.Count; i++)
                {
                    var p = ToMachine(path[i]);
                    sb.AppendLine($"G1 X{F(p.X)} Y{F(p.Y)} F{FeedDraw}");
                }

                sb.AppendLine(PenUpCmd);
                sb.AppendLine();
            }
            return sb.ToString();
        }

        // Hittar vilken Gcode rad som representerar punkten
        private void HighlightGcodeLine()
        {
            if (mode != "gcode" || GcodeList == null || gcodeItems.Count == 0) return;

            int v = (int)GcodeSlider.Value;
            if(v <= 0)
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
                }
            }

            var c0 = s.Center;
            var m = SKMatrix.CreateRotationDegrees(s.Rotation, c0.X, c0.Y);
            for (int i = 0; i < pts.Count; i++)
                pts[i] = m.MapPoint(pts[i]);

            return pts;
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

            doneDraw.Reset();
            doneTravel.Reset();
            donePaths = 0;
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

                if (s.isPath)
                    foreach (var p in s.ToSKPoints())
                    {
                        h.Add(p.X);
                        h.Add(p.Y);
                    }
            }
            return h.ToHashCode();
        }

        private void UpdateExportButton()
        {
            ExportGcodeButton.IsEnabled =
                exportPoints.Count > 0 && ComputeShapeSignature() == generatedSignature;
        }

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
            ShapeObjectLayer.InvalidateVisual();
        }
    }
}
