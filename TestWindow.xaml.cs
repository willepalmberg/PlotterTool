using SkiaSharp;
using SkiaSharp.Views.Desktop;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PlotterTool
{
    public partial class TestWindow : Window
    {
        private const float Overscan = 300f;

        private readonly Stopwatch sw = Stopwatch.StartNew();
        private int frames, paints;
        private double last;
        private double lastPaintMs, maxPaintMs;

        private float panX, panY;
        private bool dragging;
        private Point dragStart;
        private double startShiftX, startShiftY;
        private bool redrawRequested = true;
        private bool resetShiftAfterPaint;

        // toggle to compare: true = AA lines, false = no AA
        private const bool UseAntialias = true;

        private SKPicture? scenePicture;
        private readonly SKPaint redPaint = new()
        {
            Color = SKColors.Red,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 3
        };

        public TestWindow()
        {
            InitializeComponent();

            ViewportHost.MouseLeftButtonDown += (s, e) =>
            {
                dragging = true;
                dragStart = e.GetPosition(ViewportHost);
                startShiftX = PanShift.X;
                startShiftY = PanShift.Y;
                ViewportHost.CaptureMouse();
            };

            ViewportHost.MouseMove += (s, e) =>
            {
                if (!dragging) return;
                var p = e.GetPosition(ViewportHost);
                PanShift.X = startShiftX + (p.X - dragStart.X);
                PanShift.Y = startShiftY + (p.Y - dragStart.Y);

                if (Math.Abs(PanShift.X) > Overscan - 40 || Math.Abs(PanShift.Y) > Overscan - 40)
                    Commit();
            };

            ViewportHost.MouseLeftButtonUp += (s, e) =>
            {
                dragging = false;
                ViewportHost.ReleaseMouseCapture();
                Commit();
            };

            CompositionTarget.Rendering += (_, _) =>
            {
                if (redrawRequested)
                {
                    redrawRequested = false;
                    ShapeObjectLayer.InvalidateVisual();
                }

                frames++;
                double t = sw.Elapsed.TotalSeconds;
                if (t - last >= 1)
                {
                    Title = $"{frames} FPS, {paints} paints/s, last {lastPaintMs:0.0} ms, max {maxPaintMs:0.0} ms";
                    frames = 0; paints = 0; maxPaintMs = 0; last = t;
                }
            };
        }

        private void Commit()
        {
            if (PanShift.X == 0 && PanShift.Y == 0) return;
            panX += (float)PanShift.X;
            panY += (float)PanShift.Y;
            resetShiftAfterPaint = true;
            redrawRequested = true;

            startShiftX = 0; startShiftY = 0;
            dragStart = Mouse.GetPosition(ViewportHost);
        }

        private void ShapeObjectLayer_PaintSurface(object? sender, SKPaintSurfaceEventArgs e)
        {
            var swPaint = Stopwatch.StartNew();
            paints++;

            var canvas = e.Surface.Canvas;
            canvas.Clear(new SKColor(0x19, 0x19, 0x19));
            canvas.Translate(panX + Overscan, panY + Overscan);

            canvas.DrawPicture(GetScene());

            canvas.DrawLine(0, 0, 200, 0, redPaint);
            canvas.DrawLine(0, 0, 0, 200, redPaint);

            if (resetShiftAfterPaint)
            {
                resetShiftAfterPaint = false;
                PanShift.X = 0;
                PanShift.Y = 0;
            }

            lastPaintMs = swPaint.Elapsed.TotalMilliseconds;
            if (lastPaintMs > maxPaintMs) maxPaintMs = lastPaintMs;
        }

        private SKPicture GetScene()
        {
            if (scenePicture != null) return scenePicture;

            using var rec = new SKPictureRecorder();
            var c = rec.BeginRecording(new SKRect(0, 0, 3000, 2000));
            using var paint = new SKPaint
            {
                Color = SKColors.Cyan,
                IsAntialias = UseAntialias,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1
            };
            var rnd = new Random(1);
            for (int i = 0; i < 5000; i++)
                c.DrawLine(rnd.Next(3000), rnd.Next(2000), rnd.Next(3000), rnd.Next(2000), paint);

            scenePicture = rec.EndRecording();
            return scenePicture;
        }
    }
}