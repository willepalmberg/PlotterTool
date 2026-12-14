using PlotterTool.Models;
using SkiaSharp;
using System.Runtime.CompilerServices;

namespace PlotterTool
{
    public partial class MainWindow
    {
        const bool DrawFillWhileDragging = true;

        sealed class FillCache
        {
            public SKPath? Path;
            public float X, Y;
            public int BuiltKey;
            public int RequestedKey; 
            public CancellationTokenSource? Cts;
        }

        readonly ConditionalWeakTable<ShapeObject, FillCache> fillCache = new();

        readonly SKPaint fillPreviewPaint = new()
        {
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            IsAntialias = true
        };

        bool FillInteractionActive => isResizing || isRotating || isDragging || isDraggingGroup;

        bool fillDeferred;

        static int FillKey(ShapeObject s)
        {
            var h = new HashCode();
            h.Add(s.Shape); h.Add(s.Width); h.Add(s.Height); h.Add(s.Scale);
            h.Add(s.Rotation); h.Add(s.Radius);
            h.Add(s.Fill); h.Add(s.FillSpacing); h.Add(s.PenWidth);
            h.Add(s.FillAngle); h.Add(s.InsetCount);
            h.Add(s.points.Count); h.Add(s.Holes.Count);
            if (s.points.Count > 0)
            {
                var p = s.points[0];
                var q = s.points[s.points.Count / 2];
                h.Add(p.X); h.Add(p.Y); h.Add(q.X); h.Add(q.Y);
            }
            return h.ToHashCode();
        }
        SKPath? GetFillCache(ShapeObject r, out float dx, out float dy)
        {
            dx = dy = 0;
            var c = fillCache.GetValue(r, _ => new FillCache());
            int key = FillKey(r);

            if (c.Path != null && c.BuiltKey == key)
            {
                if (!DrawFillWhileDragging && FillInteractionActive) return null;
                dx = r.X - c.X;
                dy = r.Y - c.Y;
                return c.Path;
            }

            if (FillInteractionActive)
            {
                fillDeferred = true;
                return null;
            }

            if (c.Cts == null || c.RequestedKey != key)
                StartFillJob(r, c, key);

            return null;
        }

        void StartFillJob(ShapeObject r, FillCache c, int key)
        {
            c.Cts?.Cancel();
            var cts = new CancellationTokenSource();
            c.Cts = cts;
            c.RequestedKey = key;

            var snapshot = r.Clone();
            float x = r.X, y = r.Y;

            Task.Run(() =>
            {
                SKPath? path = null;
                try
                {
                    if (cts.IsCancellationRequested) return;

                    var lines = ShapeFill.GenerateFillPaths(snapshot);
                    if (cts.IsCancellationRequested) return;

                    using var pb = new SKPathBuilder();
                    foreach (var line in lines)
                        if (line.Count >= 2)
                            pb.AddPoly(line.ToArray(), false);
                    path = pb.Detach();
                }
                catch
                {
                    path = null;
                }

                Dispatcher.BeginInvoke(() =>
                {
                    if (cts.IsCancellationRequested || c.Cts != cts)
                    {
                        path?.Dispose();
                        return;
                    }

                    c.Cts = null;
                    if (path == null) return;

                    c.Path?.Dispose();
                    c.Path = path;
                    c.X = x;
                    c.Y = y;
                    c.BuiltKey = key;
                    RequestRedraw();
                });
            });
        }

        void InvalidateShapeCache(ShapeObject s)
        {
            pathCache.Remove(s);

            if (fillCache.TryGetValue(s, out var f))
            {
                f.Cts?.Cancel();
                f.Path?.Dispose();
                f.Path = null;
            }
            fillCache.Remove(s);
            RequestRedraw();
        }
    }
}