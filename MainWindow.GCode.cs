using PlotterTool.Models;
using SkiaSharp;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PlotterTool
{
    public partial class MainWindow
    {
        private const string PenUpCmd = "M5 ; pen up";
        private const string PenDownCmd = "M3 S100 ; pen down";
        private const int FeedDraw = 1500;
        private const int FeedTravel = 5000;
        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private List<List<SKPoint>> points = new();
        private List<List<SKPoint>> exportPoints = new();
        private readonly DispatcherTimer playTimer = new();
        private int playStep = 1;

        // Omvandlar alla shape objects till punkter och linjer samt sorterar ut för korta linjer
        // Optimiserar även ordningen av objekten
        public void GenerateGcode_Clicked(object sender, RoutedEventArgs e)
        {
            try
            {
                GenerateGcode();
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
            if (ShapeObjects.Count == 0) return;

            var raw = new List<List<SKPoint>>();

            foreach (var s in ShapeObjects)
            {
                var pts = GetOutline(s);
                if (pts.Count < 2) continue;
                raw.Add(pts);
            }

            exportPoints = OptimizeTravelPaths(raw);
            ExportGcodeButton.IsEnabled = true;
        }

        public void ExportGcode_Clicked(object sender, RoutedEventArgs e)
        {
            ExportGcode();
        }

        // Omvandlar kordinaterna till GCode format samt skriver allt till en GCode fil
        public void ExportGcode()
        {
            if (exportPoints == null || exportPoints.Count == 0) return;

            using var writer = new StreamWriter(@"C:\Users\wille.palmberg\Downloads\out.gcode", append: false);

            writer.WriteLine("G21 ; Set units to mm");
            writer.WriteLine("G90 ; Set Absolute positioning");
            writer.WriteLine("G28 ; Auto Home");
            writer.WriteLine();

            foreach (var path in exportPoints)
            {
                if (path == null || path.Count < 2) continue;

                var start = ToMachine(path[0]);
                writer.WriteLine($"G0 X{F(start.X)} Y{F(start.Y)} F{FeedTravel}");
                writer.WriteLine(PenDownCmd);

                for (int i = 1; i < path.Count; i++)
                {
                    var p = ToMachine(path[i]);
                    writer.WriteLine($"G1 X{F(p.X)} Y{F(p.Y)} F{FeedDraw}");
                }

                writer.WriteLine(PenUpCmd);
                writer.WriteLine();
            }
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
            GcodeSlider.Value = 0;
            GcodeSlider.Maximum = 0;

            exportPoints.Clear();
            playTimer.Stop();
            ExportGcodeButton.IsEnabled = false;
            ShapeObjectLayer.InvalidateVisual();
        }
    }
}
