using MaterialDesignThemes.Wpf;
using PlotterTool.Modules.Paths;
using SkiaSharp;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PlotterTool
{
    public partial class MainWindow
    {
        private CancellationTokenSource? generateCts;
        private bool exporting;
        private string generatedGcode = "";

        // Everything the background thread needs, captured on the UI thread.
        // (BuildPlate and the text boxes are UI objects and can't be read from another thread.)
        private sealed record GcodeContext(float PlateW, float PlateH, string Origin, string PenUp, string PenDown,
            float FeedDraw, float FeedTravel);

        private sealed record GenerateResult(
            List<Toolpath> Toolpaths, List<List<SKPoint>> Points, string Gcode,
            int LineCount, double DrawMm, double TravelMm, SKRect Bounds);

        // One tile in the statistics card
        public sealed record StatItem(PackIconKind Icon, string Value, string Label);

        private GcodeContext CaptureGcodeContext() =>
            new((float)BuildPlate.Width, (float)BuildPlate.Height, origin, penUpCommand, penDownCommand,
                feedDraw, feedTravel);

        // ═════════════════════════════════════════════════════════
        //  Generate
        // ═════════════════════════════════════════════════════════

        public async void GenerateGcode_Clicked(object sender, RoutedEventArgs e)
        {
            // While generating, the button is a Cancel button
            if (generateCts != null)
            {
                generateCts.Cancel();
                return;
            }

            if (ShapeObjects.Count == 0)
            {
                SetGcodeStatus("Nothing to generate.");
                return;
            }

            generateCts = new CancellationTokenSource();
            var ct = generateCts.Token;

            // Snapshot: the user can keep editing while the background thread works.
            // The signature is taken now, so edits made meanwhile keep Export disabled.
            var shapes = ShapeObjects.Select(s => s.Clone()).ToList();
            int signature = ComputeShapeSignature();
            var ctx = CaptureGcodeContext();

            var progress = new Progress<(double value, string text)>(p =>
                ShowButtonProgress(GenerateGcodeButton, p.value, p.text, "Cancel"));

            BeginButtonProgress(GenerateGcodeButton, "Cancel");
            ExportGcodeButton.IsEnabled = false;
            var sw = Stopwatch.StartNew();

            try
            {
                var result = await Task.Run(() => GenerateCore(shapes, ctx, progress, ct), ct);

                exportToolpaths = result.Toolpaths;
                exportPoints = result.Points;
                generatedGcode = result.Gcode;
                generatedSignature = signature;
                RebuildPlaybackCache();

                // Let the status repaint before the (UI-thread) list is filled
                SetGcodeStatus("Loading preview…");
                await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);

                GcodeMode();
                PreviewGcodeCheckbox.IsChecked = true;
                RequestRedraw();

                ShowGcodeStats(result, ctx, sw.Elapsed);
                SetGcodeStatus("Ready to export or send.");
            }
            catch (OperationCanceledException)
            {
                SetGcodeStatus("Generation cancelled.");
            }
            catch (Exception ex)
            {
                SetGcodeStatus("Generation failed.");
                await ShowError("G-code generation failed", ex.Message);
            }
            finally
            {
                generateCts.Dispose();
                generateCts = null;
                EndButtonProgress(GenerateGcodeButton, "Generate G-code");
                UpdateExportButton();
            }
        }

        // Runs on a background thread: only static code and the snapshot, no UI access
        private static GenerateResult GenerateCore(List<ShapeObject> shapes, GcodeContext ctx,
            IProgress<(double, string)> progress, CancellationToken ct)
        {
            // 0–50 %: outlines and fills
            var raw = new List<Toolpath>();
            var p1 = new ThrottledProgress(progress, 0.0, 0.5);
            for (int i = 0; i < shapes.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                p1.Report(i, shapes.Count, $"Tracing shape {i + 1} of {shapes.Count}");

                var s = shapes[i];
                if (s.DrawOutline || s.Fill == FillMode.None)
                    raw.AddRange(GetShapeToolpaths(s));

                if (s.Fill != FillMode.None)
                {
                    bool rings = s.Fill is FillMode.Concentric or FillMode.Inset;
                    foreach (var l in ShapeFill.GenerateFillPaths(s))
                        if (l.Count >= 2)
                            raw.Add(rings ? FitArcsToPolyline(l) : LinesToToolpath(l));
                }
            }

            // 50–85 %: travel optimisation (the slow part with many fill lines)
            var optimized = OptimizeToolpaths(raw, new ThrottledProgress(progress, 0.5, 0.85), ct);

            // 85–92 %: preview points and length statistics
            var p3 = new ThrottledProgress(progress, 0.85, 0.92);
            var points = new List<List<SKPoint>>(optimized.Count);
            double drawMm = 0, travelMm = 0;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            SKPoint pen = MachineZeroInWorld(ctx);

            for (int i = 0; i < optimized.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                p3.Report(i, optimized.Count, "Building preview");

                var pts = optimized[i].FlattenForPreview();
                points.Add(pts.ToList());

                travelMm += SKPoint.Distance(pen, pts[0]);
                for (int k = 1; k < pts.Length; k++)
                    drawMm += SKPoint.Distance(pts[k - 1], pts[k]);
                foreach (var q in pts)
                {
                    if (q.X < minX) minX = q.X; if (q.X > maxX) maxX = q.X;
                    if (q.Y < minY) minY = q.Y; if (q.Y > maxY) maxY = q.Y;
                }
                pen = pts[^1];
            }

            // 92–100 %: G-code text
            string gcode = BuildGcode(optimized, ctx, new ThrottledProgress(progress, 0.92, 1.0), ct);
            int lines = gcode.Count(c => c == '\n');

            progress.Report((1.0, "Finishing…"));
            var bounds = points.Count > 0 ? new SKRect(minX, minY, maxX, maxY) : SKRect.Empty;
            return new GenerateResult(optimized, points, gcode, lines, drawMm, travelMm, bounds);
        }

        private static Toolpath LinesToToolpath(List<SKPoint> pts)
        {
            var tp = new Toolpath { Start = pts[0] };
            for (int i = 1; i < pts.Count; i++)
                tp.Segments.Add(new ToolpathSegment { End = pts[i] });
            return tp;
        }

        private static SKPoint MachineZeroInWorld(GcodeContext ctx) => ctx.Origin switch
        {
            "OriginTopRight" => new SKPoint(ctx.PlateW, 0),
            "OriginBottomLeft" => new SKPoint(0, ctx.PlateH),
            "OriginBottomRight" => new SKPoint(ctx.PlateW, ctx.PlateH),
            _ => new SKPoint(0, 0)
        };

        private static List<Toolpath> OptimizeToolpaths(List<Toolpath> paths,
            ThrottledProgress? progress = null, CancellationToken ct = default)
        {
            var optimized = new List<Toolpath>();
            var remaining = paths.Where(p => p != null && p.Segments.Count > 0).ToList();
            int total = remaining.Count;
            if (total == 0) return optimized;

            optimized.Add(remaining[0]);
            remaining.RemoveAt(0);

            while (remaining.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(optimized.Count, total, $"Optimizing travel: {optimized.Count:N0} / {total:N0} paths");

                SKPoint currentEnd = optimized[^1].End;
                int bestIndex = 0;
                bool bestReverse = false;
                float bestDistance = float.PositiveInfinity;

                for (int i = 0; i < remaining.Count; i++)
                {
                    float dStart = SKPoint.Distance(currentEnd, remaining[i].Start);
                    float dEnd = SKPoint.Distance(currentEnd, remaining[i].End);

                    if (dStart < bestDistance) { bestDistance = dStart; bestIndex = i; bestReverse = false; }
                    if (dEnd < bestDistance) { bestDistance = dEnd; bestIndex = i; bestReverse = true; }
                }

                var next = remaining[bestIndex];
                remaining.RemoveAt(bestIndex);
                if (bestReverse) next.Reverse();
                optimized.Add(next);
            }

            return optimized;
        }

        // ═════════════════════════════════════════════════════════
        //  G-code text
        // ═════════════════════════════════════════════════════════

        // Existing callers (FillGcodeList, MachineControl.GetGcodeLines) get the generated text
        private string BuildGcode() => generatedGcode;

        private static string BuildGcode(List<Toolpath> toolpaths, GcodeContext ctx,
            ThrottledProgress? progress = null, CancellationToken ct = default)
        {
            var sb = new StringBuilder();
            sb.AppendLine("G21 ; Set units to mm");
            sb.AppendLine("G90 ; Set absolute positioning");
            sb.AppendLine(ctx.PenUp);
            sb.AppendLine();

            bool flipX = ctx.Origin is "OriginTopRight" or "OriginBottomRight";
            bool flipY = ctx.Origin is "OriginBottomLeft" or "OriginBottomRight";
            bool invertArcDir = flipX == flipY;

            SKPoint ToM(SKPoint p) => new(flipX ? ctx.PlateW - p.X : p.X, flipY ? ctx.PlateH - p.Y : p.Y);

            for (int t = 0; t < toolpaths.Count; t++)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(t, toolpaths.Count, $"Writing G-code: {t:N0} / {toolpaths.Count:N0} paths");

                var tp = toolpaths[t];
                if (tp == null || tp.Segments.Count == 0) continue;

                static float Round3(float v) => MathF.Round(v, 3, MidpointRounding.AwayFromZero);
                static SKPoint Quantize(SKPoint p) => new(Round3(p.X), Round3(p.Y));

                var startM = Quantize(ToM(tp.Start));
                sb.AppendLine($"G00 X{F(startM.X)} Y{F(startM.Y)} F{F(ctx.FeedTravel)}");
                sb.AppendLine(ctx.PenDown + " ; Pen Down");

                SKPoint curM = startM;
                foreach (var seg in tp.Segments)
                {
                    var endM = Quantize(ToM(seg.End));

                    // Skip zero-length moves after 3-decimal rounding (prevents accidental 360° arcs)
                    if (curM == endM && !(seg.IsArc && SKPoint.Distance(tp.Start, seg.End) < 1e-3f && tp.Segments.Count == 1))
                        continue;

                    if (!seg.IsArc)
                    {
                        sb.AppendLine($"G01 X{F(endM.X)} Y{F(endM.Y)} F{F(ctx.FeedDraw)}");
                    }
                    else
                    {
                        var centerM = ToM(seg.Center);
                        float i = Round3(centerM.X - curM.X);
                        float j = Round3(centerM.Y - curM.Y);

                        float cx = curM.X + i;
                        float cy = curM.Y + j;
                        float rStart = MathF.Sqrt(i * i + j * j);
                        float dx = endM.X - cx;
                        float dy = endM.Y - cy;
                        float rEnd = MathF.Sqrt(dx * dx + dy * dy);

                        if (rStart < 0.5f || MathF.Abs(rStart - rEnd) > 0.0005f)
                        {
                            // Fallback to linear move if quantized arc is invalid for GRBL/FluidNC
                            sb.AppendLine($"G01 X{F(endM.X)} Y{F(endM.Y)} F{F(ctx.FeedDraw)}");
                        }
                        else
                        {
                            bool machineCw = invertArcDir ? !seg.Clockwise : seg.Clockwise;
                            sb.AppendLine($"{(machineCw ? "G02" : "G03")} X{F(endM.X)} Y{F(endM.Y)} " +
                                          $"I{F(i)} J{F(j)} F{F(ctx.FeedDraw)}");
                        }
                    }

                    curM = endM;
                }

                sb.AppendLine(ctx.PenUp + " ; Pen Up");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        // ═════════════════════════════════════════════════════════
        //  Export
        // ═════════════════════════════════════════════════════════

        public async void ExportGcode_Clicked(object sender, RoutedEventArgs e)
        {
            if (exporting || generateCts != null || generatedGcode.Length == 0) return;

            string fallbackDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export G-code",
                Filter = "G-code files (*.gcode)|*.gcode|NC files (*.nc)|*.nc|All files (*.*)|*.*",
                DefaultExt = ".gcode",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = $"out_{DateTime.Now:yyyyMMdd_HHmmss}.gcode",
                InitialDirectory = !string.IsNullOrEmpty(_lastExportDir) && Directory.Exists(_lastExportDir)
                    ? _lastExportDir : fallbackDir
            };
            if (dialog.ShowDialog(this) != true) return;

            string path = dialog.FileName;
            string text = generatedGcode;

            exporting = true;
            GenerateGcodeButton.IsEnabled = false;
            BeginButtonProgress(ExportGcodeButton, "Exporting");
            var progress = new Progress<(double value, string text)>(p =>
                ShowButtonProgress(ExportGcodeButton, p.value, p.text, "Exporting"));

            try
            {
                await Task.Run(() => WriteGcodeFile(path, text, progress));
                _lastExportDir = Path.GetDirectoryName(path) ?? fallbackDir;
                SetGcodeStatus($"Saved {Path.GetFileName(path)} ({text.Length / 1024.0:N0} KB)");
            }
            catch (Exception ex)
            {
                SetGcodeStatus("Export failed.");
                await ShowError("Export failed", ex.Message);
            }
            finally
            {
                exporting = false;
                GenerateGcodeButton.IsEnabled = true;
                EndButtonProgress(ExportGcodeButton, "Export G-code");
                UpdateExportButton();
            }
        }

        // Written in chunks so large files can report progress. UTF-8 without BOM:
        // some senders choke on a BOM in front of the first G-code line.
        private static void WriteGcodeFile(string path, string text, IProgress<(double, string)> progress)
        {
            const int Chunk = 256 * 1024;
            var p = new ThrottledProgress(progress, 0, 1);

            using var w = new StreamWriter(path, false, new UTF8Encoding(false));
            for (int i = 0; i < text.Length; i += Chunk)
            {
                w.Write(text.AsSpan(i, Math.Min(Chunk, text.Length - i)));
                p.Report(i, text.Length, $"Writing {Path.GetFileName(path)}");
            }
            progress.Report((1.0, $"Writing {Path.GetFileName(path)}"));
        }

        // ═════════════════════════════════════════════════════════
        //  Progress UI
        // ═════════════════════════════════════════════════════════

        private static void BeginButtonProgress(Button b, string label)
        {
            ButtonProgressAssist.SetValue(b, 0);
            ButtonProgressAssist.SetIsIndicatorVisible(b, true);
            b.Content = label;
        }

        private void ShowButtonProgress(Button b, double fraction, string status, string label)
        {
            double pct = Math.Clamp(fraction, 0, 1) * 100;
            ButtonProgressAssist.SetValue(b, pct);
            b.Content = $"{label} · {pct:0}%";
            GcodeStatusText.Text = status;
        }

        private static void EndButtonProgress(Button b, string label)
        {
            ButtonProgressAssist.SetIsIndicatorVisible(b, false);
            ButtonProgressAssist.SetValue(b, 0);
            b.Content = label;
        }

        private void SetGcodeStatus(string text) => GcodeStatusText.Text = text;

        // ═════════════════════════════════════════════════════════
        //  Statistics card
        // ═════════════════════════════════════════════════════════

        private void ShowGcodeStats(GenerateResult r, GcodeContext ctx, TimeSpan buildTime)
        {
            // Rough estimate: distance / feed. Acceleration and pen moves make the real time longer.
            var est = TimeSpan.FromMinutes(r.DrawMm / ctx.FeedDraw + r.TravelMm / ctx.FeedTravel);
            double total = r.DrawMm + r.TravelMm;
            double drawShare = total > 0 ? r.DrawMm / total : 1;

            GcodeStatsList.ItemsSource = new[]
            {
                new StatItem(PackIconKind.ClockOutline, FormatDuration(est), "Estimated time"),
                new StatItem(PackIconKind.Ruler, $"{r.Bounds.Width:0.#} × {r.Bounds.Height:0.#} mm", "Drawing size"),
                new StatItem(PackIconKind.Draw, FormatLength(r.DrawMm), "Drawn"),
                new StatItem(PackIconKind.ArrowTopRight, FormatLength(r.TravelMm), "Travel"),
                new StatItem(PackIconKind.PenOff, r.Toolpaths.Count.ToString("N0"), "Pen lifts"),
                new StatItem(PackIconKind.FormatListNumbered, r.LineCount.ToString("N0"), "G-code lines"),
                new StatItem(PackIconKind.FileOutline, FormatBytes(r.Gcode.Length), "File size"),
                new StatItem(PackIconKind.TimerOutline, $"{buildTime.TotalSeconds:0.0} s", "Generated in"),
            };

            // Bar showing how much of the pen's movement is drawing vs travelling
            DrawShareColumn.Width = new GridLength(Math.Max(drawShare, 0.001), GridUnitType.Star);
            TravelShareColumn.Width = new GridLength(Math.Max(1 - drawShare, 0.001), GridUnitType.Star);
            DrawShareText.Text = $"{drawShare:P0} drawing · {1 - drawShare:P0} travel";

            GcodeStatsPanel.Visibility = Visibility.Visible;
        }

        private void HideGcodeStats() => GcodeStatsPanel.Visibility = Visibility.Collapsed;

        private static string FormatLength(double mm) =>
            mm >= 1000 ? $"{mm / 1000:0.00} m" : $"{mm:0} mm";

        private static string FormatDuration(TimeSpan t) =>
            t.TotalMinutes < 1 ? $"{t.Seconds} s"
            : t.TotalHours < 1 ? $"{t.Minutes} min {t.Seconds:00} s"
            : $"{(int)t.TotalHours} h {t.Minutes:00} min";

        // G-code is plain ASCII, so characters = bytes
        private static string FormatBytes(long bytes) =>
            bytes < 1024 ? $"{bytes} B"
            : bytes < 1024 * 1024 ? $"{bytes / 1024.0:0} KB"
            : $"{bytes / (1024.0 * 1024.0):0.0} MB";

        // Maps step progress (done / total) into a slice of the overall bar and limits
        // reports to ~20 per second, so the UI thread isn't flooded
        private sealed class ThrottledProgress
        {
            private readonly IProgress<(double, string)> inner;
            private readonly double from, to;
            private readonly Stopwatch clock = Stopwatch.StartNew();
            private long lastMs = -1000;

            public ThrottledProgress(IProgress<(double, string)> inner, double from, double to)
            {
                this.inner = inner;
                this.from = from;
                this.to = to;
            }

            public void Report(int done, int total, string text)
            {
                long now = clock.ElapsedMilliseconds;
                if (now - lastMs < 50) return;
                lastMs = now;

                double f = total <= 0 ? 0 : (double)done / total;
                inner.Report((from + (to - from) * f, text));
            }
        }
    }
}