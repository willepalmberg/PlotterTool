using Dark.Net;
using Microsoft.Win32;
using OpenCvSharp.WpfExtensions;
using PlotterTool.Models;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Cv = OpenCvSharp;

namespace PlotterTool
{
    public partial class EdgeDetectionWindow : Window
    {
        private Cv.Mat? source;
        public int ImageWidth { get; private set; }
        public double TargetWidth { get; set; } = 200;
        public double TargetHeight { get; set; } = 200;
        public double TargetMargin { get; set; } = 5;

        private bool isResetting;


        public List<List<PathPoint>> Result { get; private set; } = new();

        public EdgeDetectionWindow()
        {
            InitializeComponent();
            const Theme windowTheme = Theme.Dark;
            DarkNet.Instance.SetWindowThemeWpf(this, windowTheme);

        }

        // När LoadImage knappen klickas på öppnas en file explorer för att välja bild
        // Ladda sedan in bilden
        private void LoadImage_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp;"
            };

            if (dlg.ShowDialog() != true) return;

            source?.Dispose();
            using var original = Cv.Cv2.ImRead(dlg.FileName, Cv.ImreadModes.Grayscale);
            source = new Cv.Mat();
            Cv.Cv2.Resize(original, source, new Cv.Size(), 2, 2, Cv.InterpolationFlags.Cubic);
            ImageWidth = source.Width;

            Run();
        }

        private void SetBusy(bool busy)
        {
            LoadingOverlay.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            ImportButton.IsEnabled = !busy;

            if (busy)
            {
                SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1))
                    {
                        RepeatBehavior = RepeatBehavior.Forever
                    }
                );
            }
            else
            {
                SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            }
        }

        private void Setting_Changed(
            object sender,
            RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || isResetting) return;
            Run();
        }

        private void Option_Changed(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded || isResetting) return;
            Run();
        }

        private CancellationTokenSource? cts;

        private record Settings(
            int Blur, double Low, double High, double Epsilon, int MinLen, float JoinTol,
            bool Skeleton, int Merge, bool ShowPoints, float Smooth, int Method, int BlockSize);

        private record Output(
            List<List<PathPoint>> Paths, Cv.Mat Canvas, int Removed);

        private Task? running;

        // Körs varje gång en inställning ändras
        // Kör edge detection och processing samt visar en preview av linjerna och punkterna
        private async void Run()
        {
            if (source == null || source.Empty()) return;

            cts?.Cancel();
            var previous = running;
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            SetBusy(true);

            var s = new Settings(
                (int)BlurSlider.Value, LowSlider.Value, HighSlider.Value,
                SimplifySlider.Value, (int)MinLenSlider.Value, (float)JoinSlider.Value,
                SkeletonCheck.IsChecked == true, (int)MergeSlider.Value,
                ShowPointsCheck.IsChecked == true,
                (float)SmoothSlider.Value,
                MethodCombo.SelectedIndex,
                (int)BlockSizeSlider.Value); ;


            var src = source.Clone();

            try
            {
                await Task.Delay(80, ct);
                if (previous != null) { try { await previous; } catch { } }

                var task = Task.Run(() => Process(src, s, ct), ct);
                running = task;
                var output = await task;


                if (ct.IsCancellationRequested)
                {
                    output.Canvas.Dispose();
                    return;
                }

                Result = output.Paths;
                Preview.Source = output.Canvas.ToBitmapSource();
                output.Canvas.Dispose();

                InfoText.Text = $"{Result.Count} paths, {Result.Sum(r => r.Count)} points" +
                                (output.Removed > 0 ? $" ({output.Removed} too short)" : "");
            }
            catch (OperationCanceledException)
            {

            }
            catch (Exception ex)
            {
                if (ct == cts?.Token) InfoText.Text = "Error: " + ex.Message;
            }
            finally
            {
                src.Dispose();
                if (ct == cts?.Token) SetBusy(false);
            }
        }

        // Kollar om en linje är en sluten form eller om den ska ha ändar
        private static bool IsClosed(List<PathPoint> p, float tol = 2f)
        {
            if (p.Count < 3) return false;
            float dx = p[0].X - p[^1].X, dy = p[0].Y - p[^1].Y;
            return MathF.Sqrt(dx * dx + dy * dy) <= tol;
        }

        // Processing för att optimisera och finslipa linjerna
        private static (int rawLen, List<PathPoint> pts) Refine(List<PathPoint> p, Settings s)
        {
            bool closed = IsClosed(p);

            var work = new List<PathPoint>(p);
            if (closed && work.Count > 1 && work[0].X == work[^1].X && work[0].Y == work[^1].Y)
                work.RemoveAt(work.Count - 1);

            var smooth = Skeleton.Smooth(work, s.Smooth);

            var simp = Cv.Cv2.ApproxPolyDP(
                smooth.Select(q => new Cv.Point2f(q.X, q.Y)),
                s.Epsilon, closed);

            var result = simp.Select(q => new PathPoint { X = q.X, Y = q.Y }).ToList();

            if (closed && result.Count > 0)
                result.Add(new PathPoint { X = result[0].X, Y = result[0].Y });

            return (p.Count, result);
        }

        // Körs när användaren byter detection-metod
        private void Method_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;

            int method = MethodCombo.SelectedIndex;

            CannyPanel.Visibility = method == 0
                ? Visibility.Visible
                : Visibility.Collapsed;

            BlockPanel.Visibility = (method == 2 || method == 3)
                ? Visibility.Visible
                : Visibility.Collapsed;

            Run();
        }


        // Återställer alla inställningar
        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            isResetting = true;

            MethodCombo.SelectedIndex = 0;

            BlurSlider.Value = 2;
            LowSlider.Value = 50;
            HighSlider.Value = 150;
            BlockSizeSlider.Value = 3;

            SkeletonCheck.IsChecked = false;
            MergeSlider.Value = 2;

            JoinSlider.Value = 1.5;
            SmoothSlider.Value = 1.5;
            SimplifySlider.Value = 1;
            MinLenSlider.Value = 20;

            ShowPointsCheck.IsChecked = true;

            isResetting = false;

            Run();
        }


        // Hanterar bilder som dras in i fönstret
        private void Window_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop))
                return;

            var files = (string[])e.Data.GetData(DataFormats.FileDrop);

            if (files.Length == 0)
                return;

            string file = files[0];

            string[] extensions =
            {
                ".png", ".jpg", ".jpeg", ".bmp", ".webp"
            };

            if (!extensions.Contains(
                System.IO.Path.GetExtension(file).ToLowerInvariant()))
                return;

            source?.Dispose();

            using var original = Cv.Cv2.ImRead(file, Cv.ImreadModes.Grayscale);

            if (original.Empty())
                return;

            source = new Cv.Mat();

            Cv.Cv2.Resize(
                original,
                source,
                new Cv.Size(),
                2,
                2,
                Cv.InterpolationFlags.Cubic
            );

            ImageWidth = source.Width;

            Run();
        }

        // Huvud processing funktionen som sköter preprocessing av input bilden och edge detection
        private static Output Process(Cv.Mat source, Settings s, CancellationToken ct)
        {
            int k = s.Blur * 2 + 1;
            using var blurred = new Cv.Mat();
            Cv.Cv2.GaussianBlur(source, blurred, new Cv.Size(k, k), 0);
            ct.ThrowIfCancellationRequested();

            using var edges = new Cv.Mat();

            if (s.Method == 0)
                Cv.Cv2.Canny(blurred, edges, s.Low, s.High);
            else if (s.Method == 1)
            {
                using var sobelx = new Cv.Mat();
                using var sobely = new Cv.Mat();
                using var magnetude = new Cv.Mat();

                Cv.Cv2.Sobel(blurred, sobelx, Cv.MatType.CV_64FC1, 1, 0, ksize: 3);
                Cv.Cv2.Sobel(blurred, sobely, Cv.MatType.CV_64FC1, 0, 1, ksize: 3);

                Cv.Cv2.Magnitude(sobelx, sobely, magnetude);
                Cv.Cv2.ConvertScaleAbs(magnetude, edges);
            }
            else if (s.Method == 2)
                Cv.Cv2.AdaptiveThreshold(blurred, edges, 255, Cv.AdaptiveThresholdTypes.MeanC, Cv.ThresholdTypes.Binary, s.BlockSize, 2);

            else if (s.Method == 3)
                Cv.Cv2.AdaptiveThreshold(blurred, edges, 255, Cv.AdaptiveThresholdTypes.GaussianC, Cv.ThresholdTypes.Binary, s.BlockSize, 2);

            else
                Cv.Cv2.Threshold(blurred, edges, 0, 255, Cv.ThresholdTypes.Otsu);

            ct.ThrowIfCancellationRequested();

            List<(int rawLen, List<PathPoint> pts)> candidates;

            if (s.Skeleton)
            {
                using var merged = s.Merge > 0 ? new Cv.Mat() : edges.Clone();
                if (s.Merge > 0)
                {
                    using var kernel = Cv.Cv2.GetStructuringElement(
                        Cv.MorphShapes.Ellipse, new Cv.Size(3, 3));
                    Cv.Cv2.Dilate(edges, merged, kernel, iterations: s.Merge);
                }

                int w = merged.Width, h = merged.Height;
                merged.GetArray(out byte[] raw);

                var img = new byte[raw.Length];
                for (int i = 0; i < raw.Length; i++) img[i] = (byte)(raw[i] > 0 ? 1 : 0);

                Skeleton.Thin(img, w, h, ct);
                Skeleton.RemoveCorners(img, w, h);
                ct.ThrowIfCancellationRequested();

                candidates = Skeleton.JoinEnds(Skeleton.Trace(img, w, h), s.JoinTol)
                    .Select(p => Refine(p, s))
                    .ToList();
            }
            else
            {
                Cv.Cv2.FindContours(edges, out Cv.Point[][] contours, out _,
                    Cv.RetrievalModes.List, Cv.ContourApproximationModes.ApproxNone);

                var asPaths = contours
                .Select(c =>
                {
                    var l = c.Select(p => new PathPoint { X = p.X, Y = p.Y }).ToList();
                    if (l.Count > 1) l.Add(new PathPoint { X = l[0].X, Y = l[0].Y });
                    return l;
                })
                .ToList();

                candidates = Skeleton.JoinEnds(asPaths, s.JoinTol)
                    .Select(p => Refine(p, s))
                    .ToList();
            }
            ct.ThrowIfCancellationRequested();

            var kept = candidates
                .Where(c => c.rawLen >= s.MinLen)
                .Select(c => c.pts)
                .ToList();


            var canvas = DrawPreview(candidates, s, edges);
            return new Output(kept, canvas, candidates.Count - kept.Count);
        }

        // Skapar en preview bild baserat på edge detection bilden och de processade linjerna samt punkter
        private static Cv.Mat DrawPreview(
            List<(int rawLen, List<PathPoint> pts)> candidates, Settings s, Cv.Mat background)
        {
            using var gray = new Cv.Mat();
            Cv.Cv2.CvtColor(background, gray, Cv.ColorConversionCodes.GRAY2BGR);

            var canvas = new Cv.Mat();
            gray.ConvertTo(canvas, Cv.MatType.CV_8UC3, 0.2);

            var removedColor = new Cv.Scalar(140, 140, 140);
            var keptColor = new Cv.Scalar(60, 60, 230);
            var vertexColor = new Cv.Scalar(255, 160, 0);

            foreach (var (_, pts) in candidates.Where(c => c.rawLen < s.MinLen))
                DrawPath(canvas, pts, removedColor, null);

            foreach (var (_, pts) in candidates.Where(c => c.rawLen >= s.MinLen))
                DrawPath(canvas, pts, keptColor, s.ShowPoints ? vertexColor : null);

            return canvas;
        }

        private static void DrawPath(Cv.Mat canvas, List<PathPoint> pts,
                                     Cv.Scalar lineColor, Cv.Scalar? vertexColor)
        {
            var cvPts = pts.Select(p => new Cv.Point((int)MathF.Round(p.X), (int)MathF.Round(p.Y))).ToArray();
            if (cvPts.Length >= 2)
                Cv.Cv2.Polylines(canvas, new[] { cvPts }, false, lineColor, 1, Cv.LineTypes.Link8);

            if (vertexColor is Cv.Scalar vc)
                foreach (var p in cvPts)
                    Cv.Cv2.Circle(canvas, p, 2, vc, -1);
        }

        // Importerar alla linjer till huvudapplikationen och skalar ner till plattans storlek
        private void Import_Click(object sender, RoutedEventArgs e)
        {
            if (Result.Count == 0)
            {
                MessageBox.Show("No edges detected.");
                return;
            }

            Result = ScaleToBed(Result, TargetWidth, TargetHeight, TargetMargin);
            ImageWidth = (int)TargetWidth;

            DialogResult = true;
        }

        protected override void OnClosed(EventArgs e)
        {
            cts?.Cancel();
            source?.Dispose();
            base.OnClosed(e);
        }

        // Skalar alla linjer och punkter till bäddens storlek
        private static List<List<PathPoint>> ScaleToBed(
    List<List<PathPoint>> paths, double targetW, double targetH, double margin)
        {
            var result = new List<List<PathPoint>>();
            if (paths == null || paths.Count == 0) return result;

            double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
            bool any = false;

            foreach (var path in paths)
                foreach (var p in path)
                {
                    any = true;
                    if (p.X < minX) minX = p.X;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.Y > maxY) maxY = p.Y;
                }

            if (!any) return result;

            double width = maxX - minX;
            double height = maxY - minY;
            double availW = targetW - 2 * margin;
            double availH = targetH - 2 * margin;

            double ratioX = width > 0 ? availW / width : double.PositiveInfinity;
            double ratioY = height > 0 ? availH / height : double.PositiveInfinity;
            double ratio = Math.Min(ratioX, ratioY);
            if (double.IsInfinity(ratio)) ratio = 1;

            double offsetX = (targetW - width * ratio) / 2;
            double offsetY = (targetH - height * ratio) / 2;

            foreach (var path in paths)
            {
                var scaled = new List<PathPoint>(path.Count);
                foreach (var p in path)
                {
                    scaled.Add(new PathPoint
                    {
                        X = (float)(offsetX + (p.X - minX) * ratio),
                        Y = (float)(offsetY + (p.Y - minY) * ratio)
                    });
                }
                result.Add(scaled);
            }

            return result;
        }
    }
}