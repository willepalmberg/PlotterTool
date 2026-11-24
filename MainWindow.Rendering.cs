using PlotterTool.Models;
using SkiaSharp;
using SkiaSharp.Views.Desktop;

namespace PlotterTool
{
    public partial class MainWindow
    {
        private const float HandleScreenSize = 8f;
        private float HandleHalf => HandleScreenSize / 2f / zoom;
        private const float RotateHandleScreenOffset = 25f;
        private string mode = "gcode"; // Sätt till "editor" eller "gcode"

        // Här renderas allt till skärmen: ShapeObjects, markering handles, selected, mm...
        private void ShapeObjectLayer_PaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            if (mode == "editor")
                DrawEditor(sender, e);
            else
                DrawGcode(sender, e);
        }

        private void DrawEditor(object sender, SKPaintSurfaceEventArgs e)
        {
            if (ShapeObjectLayer.ActualWidth <= 0 || ShapeObjectLayer.ActualHeight <= 0) return;

            var canvas = e.Surface.Canvas;
            canvas.Clear(SKColors.Transparent);

            float dpiX = e.Info.Width / (float)ShapeObjectLayer.ActualWidth;
            float dpiY = e.Info.Height / (float)ShapeObjectLayer.ActualHeight;

            canvas.Save();
            canvas.Scale(dpiX, dpiY);
            canvas.Translate(pan.X, pan.Y);
            canvas.Scale(zoom);

            foreach (var r in ShapeObjects)
            {
                bool isSel = selectedSet.Contains(r);

                using var paint = new SKPaint
                {
                    Color = isSel ? SKColors.Red : SKColors.White,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 1.5f / zoom + (isSel ? .1f : .05f),
                    IsAntialias = true
                };

                var center = r.Center;
                canvas.Save();
                canvas.RotateDegrees(r.Rotation, center.X, center.Y);

                if (r.isPath)
                {
                    canvas.DrawPoints(SKPointMode.Polygon, r.ToSKPoints(), paint);
                }
                else if (r.Shape == "rect")
                {
                    canvas.DrawRect(r.ToSKRect(), paint);
                }
                else if (r.Shape == "roundrect")
                {
                    canvas.DrawRoundRect(r.ToSKRect(), r.Radius, r.Radius, paint);
                }
                else if (r.Shape == "circle")
                {
                    canvas.DrawOval(r.Center.X, r.Center.Y, r.Width / 2, r.Height / 2, paint);
                }
                else if (r.Shape == "triangle")
                {
                    SKPoint[] triangle =
                    {
                        new SKPoint(r.Center.X - r.Width / 2, r.Center.Y + r.Height / 2),
                        new SKPoint(r.Center.X + r.Width / 2, r.Center.Y + r.Height / 2),
                        new SKPoint(r.Center.X, r.Center.Y - r.Height / 2),
                        new SKPoint(r.Center.X - r.Width / 2, r.Center.Y + r.Height / 2)
                    };
                    canvas.DrawPoints(SKPointMode.Polygon, triangle, paint);
                }

                canvas.Restore();
            }

            if (selectedSet.Count > 0 && !isMarquee)
            {
                GetSelectionFrame(out var rect, out var rot);
                bool multi = selectedSet.Count > 1;

                if (multi)
                {
                    using var dash = new SKPaint
                    {
                        Color = SKColors.DodgerBlue,
                        Style = SKPaintStyle.Stroke,
                        StrokeWidth = 1f / zoom,
                        PathEffect = SKPathEffect.CreateDash(new[] { 6f / zoom, 4f / zoom }, 0),
                        IsAntialias = true
                    };
                    canvas.DrawRect(rect, dash);
                }

                DrawHandles(canvas, rect, rot, showRotate: !multi);
            }

            if (MarqueeRect is SKRect m)
            {
                using var fill = new SKPaint
                {
                    Style = SKPaintStyle.Fill,
                    Color = SKColors.DodgerBlue.WithAlpha(40)
                };
                using var border = new SKPaint
                {
                    Style = SKPaintStyle.Stroke,
                    Color = SKColors.DodgerBlue,
                    StrokeWidth = 1f / zoom,
                    IsAntialias = true
                };
                canvas.DrawRect(m, fill);
                canvas.DrawRect(m, border);
            }

            canvas.Restore();
        }

        private void DrawGcode(object sender, SKPaintSurfaceEventArgs e)
        {
            if (ShapeObjectLayer.ActualWidth <= 0 || ShapeObjectLayer.ActualHeight <= 0) return;

            var canvas = e.Surface.Canvas;
            canvas.Clear(SKColors.Transparent);

            float dpiX = e.Info.Width / (float)ShapeObjectLayer.ActualWidth;
            float dpiY = e.Info.Height / (float)ShapeObjectLayer.ActualHeight;

            canvas.Save();
            canvas.Scale(dpiX, dpiY);
            canvas.Translate(pan.X, pan.Y);
            canvas.Scale(zoom);
        }

        // rendera handles baserat på ShapeObjects outline
        private void DrawHandles(SKCanvas canvas, SKRect rect, float rot, bool showRotate)
        {
            float h = HandleHalf;

            using var fill = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill, IsAntialias = true };
            using var outline = new SKPaint
            {
                Color = SKColors.Blue,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.5f / zoom,
                IsAntialias = true
            };

            var pts = GetHandlePoints(rect, rot);

            if (showRotate)
            {
                using var stem = new SKPaint
                {
                    Color = SKColors.Blue,
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = 1f / zoom,
                    IsAntialias = true
                };
                canvas.DrawLine(pts[5].X, pts[5].Y, pts[9].X, pts[9].Y, stem);
            }

            for (int i = 0; i < pts.Length; i++)
            {
                if (i == 9 && !showRotate) continue;
                var p = pts[i];

                if (i == 9)
                {
                    canvas.DrawCircle(p.X, p.Y, h, fill);
                    canvas.DrawCircle(p.X, p.Y, h, outline);
                }
                else
                {
                    var hr = new SKRect(p.X - h, p.Y - h, p.X + h, p.Y + h);
                    canvas.DrawRect(hr, fill);
                    canvas.DrawRect(hr, outline);
                }
            }
        }
    }
}
