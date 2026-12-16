using Microsoft.Win32;
using OpenCvSharp.WpfExtensions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Cv = OpenCvSharp;
using PlotterTool.Modules.Paths;
using PlotterTool.Modules.Shapes;
using PlotterTool.Modules.Themes;
using PlotterTool.Modules.ImageProcessing;
using PlotterTool.src.Modules.MainWindow;

namespace PlotterTool
{
    public partial class EdgeDetectionWindow : Window
    {
        // Method indices in MethodCombo (keep in sync with the XAML)
        // Method indices in MethodCombo (keep in sync with the XAML)
        const int MCanny = 0, MSobel = 1, MAdaptiveMean = 2, MAdaptiveGauss = 3, MOtsu = 4;
        const int MDog = 5;              // edge-like, goes through the same trace pipeline
        const int MTonal = 6;            // vector methods: image -> paths directly
        const int MHatch = 7;
        const int MWave = 8;
        const int MSpiral = 9;
        const int MVoronoiTsp = 10;
        const int MVoronoiStipple = 11;

        // Longest image side we work with. Bigger images are scaled down, small ones up (max 2x).
        const double MaxSide = 2400;

        Cv.Mat? baseImage;   // loaded image at 100% resolution (capped to MaxSide)
        Cv.Mat? source;      // baseImage scaled by the Resolution slider; this is what gets processed
        public int ImageWidth { get; private set; }
        public double TargetWidth { get; set; } = 200;
        public double TargetHeight { get; set; } = 200;
        public double TargetMargin { get; set; } = 5;

        bool isResetting;

        public List<List<PathPoint>> Result { get; private set; } = new();

        public EdgeDetectionWindow()
        {
            InitializeComponent();
            ThemeService.Attach(this);
        }

        void LoadImage_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp;"
            };

            if (dlg.ShowDialog() != true) return;
            if (!LoadSource(dlg.FileName)) return;

            Run();
        }

        // Shared by the file dialog and drag and drop
        bool LoadSource(string path)
        {
            using var original = Cv.Cv2.ImRead(path, Cv.ImreadModes.Grayscale);
            if (original.Empty()) return false;

            var scale = Math.Min(2.0, MaxSide / Math.Max(original.Width, original.Height));
            var next = new Cv.Mat();
            Cv.Cv2.Resize(original, next, new Cv.Size(), scale, scale,
                scale >= 1 ? Cv.InterpolationFlags.Cubic : Cv.InterpolationFlags.Area);

            baseImage?.Dispose();
            baseImage = next;

            RebuildSource();
            ResetView();
            return true;
        }

        // Applies the Resolution slider (percent of the base image). Lower = faster processing,
        // smoother lines and fewer points. Pixel-based settings are relative to this size.
        void RebuildSource()
        {
            if (baseImage == null) return;

            var f = ResolutionSlider.Value / 100.0;
            var next = new Cv.Mat();

            if (f >= 0.999) baseImage.CopyTo(next);
            else Cv.Cv2.Resize(baseImage, next, new Cv.Size(), f, f, Cv.InterpolationFlags.Area);

            source?.Dispose();
            source = next;
            ImageWidth = source.Width;
        }

        void Resolution_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || isResetting || baseImage == null) return;

            RebuildSource();
            Run();
        }

        void SetBusy(bool busy)
        {
            LoadingOverlay.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            ImportButton.IsEnabled = !busy;

            if (busy)
            {
                SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1))
                    {
                        RepeatBehavior = RepeatBehavior.Forever
                    });
            }
            else
            {
                SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            }
        }

        void Setting_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || isResetting) return;
            Run();
        }

        void Option_Changed(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded || isResetting) return;

            // Manual thresholds are meaningless while auto is on
            var manual = AutoCheck.IsChecked != true;
            LowSlider.IsEnabled = manual;
            HighSlider.IsEnabled = manual;

            Run();
        }

        CancellationTokenSource? cts;

        private record Settings(
            int Blur, double Low, double High, double Epsilon, int MinLen, float JoinTol,
            bool Skeleton, int Merge, bool ShowPoints, float Smooth, int Method, int BlockSize,
            bool Enhance, bool Invert, bool Auto, double Sigma, double DogThresh,
            int Levels, float Spacing, float Angle,
            float WaveAmp, float WaveFreq, bool SkipWhite,
            int StippleCount, int LloydIters, float Gamma, bool VoronoiSkipWhite);

        private record Output(
            List<List<PathPoint>> Paths, Cv.Mat Canvas, int Removed);

        Task? running;

        // Runs every time a setting changes: detect/vectorize, refine, and draw a preview
        async void Run()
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
                (int)BlockSizeSlider.Value,
                EnhanceCheck.IsChecked == true,
                InvertCheck.IsChecked == true,
                AutoCheck.IsChecked == true,
                SigmaSlider.Value, DogThreshSlider.Value,
                (int)LevelsSlider.Value, (float)SpacingSlider.Value, (float)AngleSlider.Value,
                (float)WaveAmpSlider.Value, (float)WaveFreqSlider.Value,
                SkipWhiteCheck.IsChecked == true,
                (int)StippleCountSlider.Value, (int)LloydSlider.Value,
                (float)GammaSlider.Value, VoronoiSkipWhiteCheck.IsChecked == true);
            var src = source.Clone();
            int srcW = src.Width, srcH = src.Height;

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

                InfoText.Text = $"{srcW}×{srcH} px · {Result.Count} paths, {Result.Sum(r => r.Count)} points" +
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

        static bool IsClosed(List<PathPoint> p, float tol = 2f)
        {
            if (p.Count < 3) return false;
            float dx = p[0].X - p[^1].X, dy = p[0].Y - p[^1].Y;
            return MathF.Sqrt(dx * dx + dy * dy) <= tol;
        }

        // Smooths and simplifies one path. Generated straight lines and wave lines skip
        // smoothing, since it would flatten the very shape they are drawn to have.
        static List<PathPoint> Refine(List<PathPoint> p, Settings s, bool smoothing)
        {
            var closed = IsClosed(p);
            var work = new List<PathPoint>(p);

            if (closed && work.Count > 1 && work[0].X == work[^1].X && work[0].Y == work[^1].Y)
                work.RemoveAt(work.Count - 1);

            var smooth = smoothing ? Skeleton.Smooth(work, s.Smooth) : work;

            var simp = Cv.Cv2.ApproxPolyDP(
                smooth.Select(q => new Cv.Point2f(q.X, q.Y)),
                s.Epsilon, closed);

            var result = simp.Select(q => new PathPoint { X = q.X, Y = q.Y }).ToList();

            if (closed && result.Count > 0)
                result.Add(new PathPoint { X = result[0].X, Y = result[0].Y });

            return result;
        }

        static Visibility Vis(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

        void Method_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded) return;

            var m = MethodCombo.SelectedIndex;

            CannyPanel.Visibility = Vis(m == MCanny);
            BlockPanel.Visibility = Vis(m == MAdaptiveMean || m == MAdaptiveGauss);
            DogPanel.Visibility = Vis(m == MDog);
            LevelsPanel.Visibility = Vis(m == MTonal || m == MHatch);
            LinePanel.Visibility = Vis(m == MHatch || m == MWave || m == MSpiral);
            AnglePanel.Visibility = Vis(m != MSpiral);
            WavePanel.Visibility = Vis(m == MWave || m == MSpiral);
            VoronoiPanel.Visibility = Vis(m == MVoronoiTsp || m == MVoronoiStipple);

            // Centerline tracing only makes sense for methods that produce an edge/ink mask
            CenterlineExpander.IsEnabled = m <= MDog;

            isResetting = true;
            if (m == MDog)
                SkeletonCheck.IsChecked = true;

            // Stipple rings have short perimeters; avoid filtering them out by default
            if (m == MVoronoiStipple && MinLenSlider.Value > 0)
                MinLenSlider.Value = 0;
            else if (m != MVoronoiStipple && MinLenSlider.Value == 0)
                MinLenSlider.Value = 20;
            isResetting = false;

            Run();
        }

        void Reset_Click(object sender, RoutedEventArgs e)
        {
            isResetting = true;

            MethodCombo.SelectedIndex = 0;

            EnhanceCheck.IsChecked = true;
            InvertCheck.IsChecked = false;
            AutoCheck.IsChecked = false;
            LowSlider.IsEnabled = true;
            HighSlider.IsEnabled = true;

            ResolutionSlider.Value = 100;
            BlurSlider.Value = 2;
            LowSlider.Value = 50;
            HighSlider.Value = 150;
            BlockSizeSlider.Value = 3;
            SigmaSlider.Value = 1.2;
            DogThreshSlider.Value = 6;
            LevelsSlider.Value = 4;
            SpacingSlider.Value = 10;
            AngleSlider.Value = 45;

            WaveAmpSlider.Value = 0.45;
            WaveFreqSlider.Value = 0.22;
            SkipWhiteCheck.IsChecked = true;
            StippleCountSlider.Value = 1200;
            LloydSlider.Value = 3;
            GammaSlider.Value = 1.3;
            VoronoiSkipWhiteCheck.IsChecked = true;

            SkeletonCheck.IsChecked = false;
            MergeSlider.Value = 2;

            JoinSlider.Value = 1.5;
            SmoothSlider.Value = 1.5;
            SimplifySlider.Value = 1;
            MinLenSlider.Value = 20;

            ShowPointsCheck.IsChecked = true;

            RebuildSource();
            isResetting = false;

            Run();
        }

        void Window_Drop(object sender, DragEventArgs e)
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

            var files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files.Length == 0) return;

            var file = files[0];
            string[] extensions = { ".png", ".jpg", ".jpeg", ".bmp", ".webp" };

            if (!extensions.Contains(System.IO.Path.GetExtension(file).ToLowerInvariant()))
                return;

            if (!LoadSource(file)) return;

            Run();
        }

        // ------------------------------------------------------------ preview zoom and pan
        // viewZoom is relative to "fit to window" (1 = fit). The Image keeps Stretch=Uniform,
        // and a Scale + Translate transform on top of it does the zooming and panning, so the
        // view survives re-processing as long as the displayed aspect ratio stays the same.

        const double MinZoom = 0.2, MaxZoom = 50;

        double viewZoom = 1, viewX, viewY;
        bool panning;
        Point panStart;
        double panStartX, panStartY;

        void ApplyView()
        {
            PreviewScale.ScaleX = PreviewScale.ScaleY = viewZoom;
            PreviewTranslate.X = viewX;
            PreviewTranslate.Y = viewY;

            // Show real pixels (not a blurry blow-up) when zoomed in far enough to inspect points
            RenderOptions.SetBitmapScalingMode(Preview,
                viewZoom > 2 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);

            ZoomText.Text = $"{viewZoom * 100:0}%";
        }

        void ResetView()
        {
            viewZoom = 1;
            viewX = viewY = 0;
            ApplyView();
        }

        // Zooms by factor while keeping the point under the cursor fixed
        void ZoomAt(Point host, double factor)
        {
            var newZoom = Math.Clamp(viewZoom * factor, MinZoom, MaxZoom);
            factor = newZoom / viewZoom;

            // The image element sits inside the host at its margin offset
            var hx = host.X - Preview.Margin.Left;
            var hy = host.Y - Preview.Margin.Top;

            viewX = hx - (hx - viewX) * factor;
            viewY = hy - (hy - viewY) * factor;
            viewZoom = newZoom;
            ApplyView();
        }

        void PreviewHost_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            ZoomAt(e.GetPosition(PreviewHost), Math.Exp(e.Delta * 0.0012) * AppSettings.Current.ZoomSpeed);
            e.Handled = true;
        }

        void PreviewHost_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Middle) return;

            if (e.ClickCount == 2)
            {
                ResetView();
                return;
            }

            panning = true;
            panStart = e.GetPosition(PreviewHost);
            panStartX = viewX;
            panStartY = viewY;
            PreviewHost.CaptureMouse();
            PreviewHost.Cursor = Cursors.SizeAll;
        }

        void PreviewHost_MouseMove(object sender, MouseEventArgs e)
        {
            if (!panning) return;

            var p = e.GetPosition(PreviewHost);
            viewX = panStartX + p.X - panStart.X;
            viewY = panStartY + p.Y - panStart.Y;
            ApplyView();
        }

        void PreviewHost_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!panning) return;

            panning = false;
            PreviewHost.ReleaseMouseCapture();
            PreviewHost.Cursor = null;
        }

        void ZoomFit_Click(object sender, RoutedEventArgs e) => ResetView();

        // Zooms so one image pixel equals one screen pixel
        void ZoomActual_Click(object sender, RoutedEventArgs e)
        {
            if (Preview.Source is not BitmapSource bs) return;

            var fit = Math.Min(Preview.ActualWidth / bs.PixelWidth, Preview.ActualHeight / bs.PixelHeight);
            if (fit <= 0) return;

            var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var target = 1.0 / (fit * dpi);

            var center = new Point(PreviewHost.ActualWidth / 2, PreviewHost.ActualHeight / 2);
            ZoomAt(center, target / viewZoom * AppSettings.Current.ZoomSpeed);
        }

        // Invert, contrast, edge-preserving smoothing and blur, in that order
        static Cv.Mat Prepare(Cv.Mat source, Settings s)
        {
            var work = new Cv.Mat();
            if (s.Invert) Cv.Cv2.BitwiseNot(source, work);
            else source.CopyTo(work);

            if (s.Enhance)
            {
                // Local contrast, so faint lines and shadowed areas still register
                using var clahe = Cv.Cv2.CreateCLAHE(2.0, new Cv.Size(8, 8));
                var contrast = new Cv.Mat();
                clahe.Apply(work, contrast);
                work.Dispose();
                work = contrast;

                // Removes paper grain and JPEG noise but keeps real edges sharp
                var smooth = new Cv.Mat();
                Cv.Cv2.BilateralFilter(work, smooth, 5, 40, 5);
                work.Dispose();
                work = smooth;
            }

            if (s.Blur > 0)
            {
                var k = s.Blur * 2 + 1;
                var blurred = new Cv.Mat();
                Cv.Cv2.GaussianBlur(work, blurred, new Cv.Size(k, k), 0);
                work.Dispose();
                work = blurred;
            }

            return work;
        }

        // Produces a mask where ink/edges are 255 (methods 0-5)
        static Cv.Mat DetectEdges(Cv.Mat gray, Settings s)
        {
            var edges = new Cv.Mat();

            switch (s.Method)
            {
                case MCanny:
                    {
                        double lo = s.Low, hi = s.High;
                        if (s.Auto)
                        {
                            // Otsu picks the threshold that best splits dark from light;
                            // use it as the high Canny threshold and half of it as the low one
                            using var tmp = new Cv.Mat();
                            hi = Cv.Cv2.Threshold(gray, tmp, 0, 255,
                                Cv.ThresholdTypes.Binary | Cv.ThresholdTypes.Otsu);
                            lo = hi * 0.5;
                        }

                        // L2 gradient is more accurate than the default cheap approximation
                        Cv.Cv2.Canny(gray, edges, lo, hi, 3, true);
                        break;
                    }

                case MSobel:
                    {
                        using var gx = new Cv.Mat();
                        using var gy = new Cv.Mat();
                        using var mag = new Cv.Mat();
                        using var mag8 = new Cv.Mat();

                        Cv.Cv2.Sobel(gray, gx, Cv.MatType.CV_32F, 1, 0, ksize: 3);
                        Cv.Cv2.Sobel(gray, gy, Cv.MatType.CV_32F, 0, 1, ksize: 3);
                        Cv.Cv2.Magnitude(gx, gy, mag);
                        Cv.Cv2.ConvertScaleAbs(mag, mag8);

                        // The raw gradient is a gray image, not edges. Without this step
                        // every faint gradient became a path.
                        Cv.Cv2.Threshold(mag8, edges, 0, 255,
                            Cv.ThresholdTypes.Binary | Cv.ThresholdTypes.Otsu);
                        break;
                    }

                case MAdaptiveMean:
                    // BinaryInv: dark strokes on light paper become 255
                    Cv.Cv2.AdaptiveThreshold(gray, edges, 255,
                        Cv.AdaptiveThresholdTypes.MeanC, Cv.ThresholdTypes.BinaryInv, s.BlockSize, 4);
                    break;

                case MAdaptiveGauss:
                    Cv.Cv2.AdaptiveThreshold(gray, edges, 255,
                        Cv.AdaptiveThresholdTypes.GaussianC, Cv.ThresholdTypes.BinaryInv, s.BlockSize, 4);
                    break;

                case MOtsu:
                    Cv.Cv2.Threshold(gray, edges, 0, 255,
                        Cv.ThresholdTypes.BinaryInv | Cv.ThresholdTypes.Otsu);
                    break;

                default: // MDog
                    {
                        // Difference of Gaussians: a narrow blur minus a wider one.
                        // Thin dark features come out negative; everything below -threshold is ink.
                        using var f = new Cv.Mat();
                        using var narrow = new Cv.Mat();
                        using var wide = new Cv.Mat();
                        using var diff = new Cv.Mat();
                        using var ink = new Cv.Mat();

                        gray.ConvertTo(f, Cv.MatType.CV_32F);
                        Cv.Cv2.GaussianBlur(f, narrow, new Cv.Size(0, 0), s.Sigma);
                        Cv.Cv2.GaussianBlur(f, wide, new Cv.Size(0, 0), s.Sigma * 1.6);
                        Cv.Cv2.Subtract(narrow, wide, diff);
                        Cv.Cv2.Threshold(diff, ink, -s.DogThresh, 255, Cv.ThresholdTypes.BinaryInv);
                        ink.ConvertTo(edges, Cv.MatType.CV_8U);
                        break;
                    }
            }

            return edges;
        }

        static Output Process(Cv.Mat source, Settings s, CancellationToken ct)
        {
            using var gray = Prepare(source, s);
            ct.ThrowIfCancellationRequested();

            List<(int rawLen, List<PathPoint> pts)> candidates;
            Cv.Mat? edges = null;

            try
            {
                if (s.Method >= MTonal)
                {
                    // Vector methods: the image becomes paths directly, no edge map
                    var generated = s.Method switch
                    {
                        MTonal => ImageVectorizer.TonalContours(gray, s.Levels),
                        MHatch => ImageVectorizer.Hatch(gray, s.Levels, s.Spacing, s.Angle),
                        MWave => ArtisticShading.WavyLines(gray, s.Spacing, s.Angle, s.WaveAmp, s.WaveFreq, s.SkipWhite, ct),
                        MSpiral => ArtisticShading.Spiral(gray, s.Spacing, s.WaveAmp, s.WaveFreq, s.SkipWhite, ct),
                        MVoronoiTsp => ArtisticShading.Voronoi(gray, s.StippleCount, s.LloydIters, s.Gamma, s.VoronoiSkipWhite, connectTsp: true, ct),
                        _ => ArtisticShading.Voronoi(gray, s.StippleCount, s.LloydIters, s.Gamma, s.VoronoiSkipWhite, connectTsp: false, ct)
                    };
                    ct.ThrowIfCancellationRequested();

                    var smooth = s.Method == MTonal;
                    candidates = generated
                        .Select(p => (rawLen: ImageVectorizer.Length(p), pts: Refine(p, s, smooth)))
                        .ToList();
                }
                else
                {
                    edges = DetectEdges(gray, s);
                    ct.ThrowIfCancellationRequested();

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
                            .Select(p => (rawLen: p.Count, pts: Refine(p, s, true)))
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
                            .Select(p => (rawLen: p.Count, pts: Refine(p, s, true)))
                            .ToList();
                    }
                }

                ct.ThrowIfCancellationRequested();

                var kept = candidates
                    .Where(c => c.rawLen >= s.MinLen)
                    .Select(c => c.pts)
                    .ToList();

                // Fewer pen lifts and shorter travel moves
                kept = ImageVectorizer.Order(kept);

                var canvas = DrawPreview(candidates, s, edges ?? gray);
                return new Output(kept, canvas, candidates.Count - kept.Count);
            }
            finally
            {
                edges?.Dispose();
            }
        }

        static Cv.Mat DrawPreview(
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

        static void DrawPath(Cv.Mat canvas, List<PathPoint> pts,
                             Cv.Scalar lineColor, Cv.Scalar? vertexColor)
        {
            var cvPts = pts.Select(p => new Cv.Point((int)MathF.Round(p.X), (int)MathF.Round(p.Y))).ToArray();

            if (cvPts.Length >= 2)
                Cv.Cv2.Polylines(canvas, new[] { cvPts }, false, lineColor, 1, Cv.LineTypes.Link8);

            if (vertexColor is Cv.Scalar vc)
                foreach (var p in cvPts)
                    Cv.Cv2.Circle(canvas, p, 2, vc, -1);
        }

        void Import_Click(object sender, RoutedEventArgs e)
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
            baseImage?.Dispose();
            base.OnClosed(e);
        }

        static List<List<PathPoint>> ScaleToBed(
            List<List<PathPoint>> paths, double targetW, double targetH, double margin)
        {
            var result = new List<List<PathPoint>>();
            if (paths == null || paths.Count == 0) return result;

            double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
            var any = false;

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

            var width = maxX - minX;
            var height = maxY - minY;
            var availW = targetW - 2 * margin;
            var availH = targetH - 2 * margin;

            var ratioX = width > 0 ? availW / width : double.PositiveInfinity;
            var ratioY = height > 0 ? availH / height : double.PositiveInfinity;
            var ratio = Math.Min(ratioX, ratioY);
            if (double.IsInfinity(ratio)) ratio = 1;

            var offsetX = (targetW - width * ratio) / 2;
            var offsetY = (targetH - height * ratio) / 2;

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