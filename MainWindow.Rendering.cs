using PlotterTool.Models;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using System.Windows;
using System.Windows.Controls;

namespace PlotterTool
{
    public partial class MainWindow
    {
        private const float HandleScreenSize = 8f;
        private float HandleHalf => HandleScreenSize / 2f / zoom;
        private const float RotateHandleScreenOffset = 25f;
        public string mode = "editor"; // Sätt till "editor" eller "gcode"

        // Här renderas allt till skärmen: ShapeObjects, markering handles, selected, mm...
        private void ShapeObjectLayer_PaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            if (mode == "editor")
                DrawEditor(sender, e);
            else
                DrawGcode(sender, e);
        }

        // Ritar den vanliga vyn för editorn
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


            DrawOrigin(canvas);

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

        // Ritar endast gcode preview; ingen select, hendles, mm...
        private void DrawGcode(object sender, SKPaintSurfaceEventArgs e)
        {
            if (exportPoints == null) return;

            if (ShapeObjectLayer.ActualWidth <= 0 || ShapeObjectLayer.ActualHeight <= 0) return;

            var canvas = e.Surface.Canvas;
            canvas.Clear(SKColors.Transparent);

            float dpiX = e.Info.Width / (float)ShapeObjectLayer.ActualWidth;
            float dpiY = e.Info.Height / (float)ShapeObjectLayer.ActualHeight;

            canvas.Save();
            canvas.Scale(dpiX, dpiY);
            canvas.Translate(pan.X, pan.Y);
            canvas.Scale(zoom);

            DrawOrigin(canvas);

            using var paint = new SKPaint
            {
                Color = SKColors.Red,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.5f / zoom + .05f,
                IsAntialias = true
            };
            using var travel = new SKPaint
            {
                Color = SKColors.Blue,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.15f / zoom,
                IsAntialias = true
            };

            using var pen = new SKPaint
            {
                Color = SKColors.LightCyan,
                Style = SKPaintStyle.Fill,
                IsAntialias = true
            };

            if (ShowTravelPaths.IsChecked != null && (bool)ShowTravelPaths.IsChecked && (int)GcodeSlider.Value > 0)
                canvas.DrawLine(
                    origin == "OriginTopLeft" ?
                    new SKPoint(0, 0) :

                    origin == "OriginTopRight" ?
                    new SKPoint((float)BuildPlate.Width, 0) :

                    origin == "OriginBottomLeft" ?
                    new SKPoint(0, (float)BuildPlate.Height) :

                    new SKPoint((float)BuildPlate.Width, (float)BuildPlate.Height), exportPoints[0][0], travel);

            int remaining = (int)GcodeSlider.Value;
            bool showDraw = ShowDrawPaths.IsChecked == true;
            bool showTravel = ShowTravelPaths.IsChecked == true;
            SKPoint? penPos = null;

            for (int i = 0; i < exportPoints.Count; i++)
            {

                var pts = exportPoints[i];
                if (pts == null || pts.Count < 2) continue;
                if (remaining <= 0) break;

                if (showTravel && i > 0 && exportPoints[i - 1].Count > 0)
                    canvas.DrawLine(exportPoints[i - 1][^1], pts[0], travel);

                int take = Math.Min(remaining, pts.Count);
                remaining -= take;

                penPos = pts[take - 1];

                if (showDraw && take >= 2)
                {
                    var arr = exportArrays[i];
                    canvas.DrawPoints(SKPointMode.Polygon,
                        take == arr.Length ? arr : arr[..take], paint);
                }
            }

            if (penPos is SKPoint pp && ShowPen.IsChecked != null && (bool)ShowPen.IsChecked)
                canvas.DrawCircle(pp, 5f / zoom, pen);

            canvas.Restore();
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

        private void DrawOrigin(SKCanvas canvas)
        {
            canvas.Save();

            using var OriginPaintX = new SKPaint
            {
                Color = SKColors.Red,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = .5f,
                IsAntialias = true
            };

            using var OriginPaintY = new SKPaint
            {
                Color = SKColors.Green,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = .5f,
                IsAntialias = true
            };

            using var OriginPaintC = new SKPaint
            {
                Color = SKColors.White,
                Style = SKPaintStyle.Fill,
                IsAntialias = true
            };

            SKPoint startX = new(
                origin == "OriginTopLeft" || origin == "OriginBottomLeft" ? 0 : (float)BuildPlate.Width,
                origin == "OriginTopLeft" || origin == "OriginTopRight" ? 0 : (float)BuildPlate.Height);

            SKPoint endX = new(
                (float)(BuildPlate.Width * .5),
                origin == "OriginTopLeft" || origin == "OriginTopRight" ? 0 : (float)BuildPlate.Height);

            SKPoint startY = new(
                startX.X,
                origin == "OriginTopLeft" || origin == "OriginTopRight" ? 0 : (float)BuildPlate.Height);

            SKPoint endY = new(
                startX.X,
                (float)(BuildPlate.Height * .5));

            SKPoint centerC = new(
                origin == "OriginTopLeft" || origin == "OriginBottomLeft" ? 0 : (float)BuildPlate.Width,
                origin == "OriginTopLeft" || origin == "OriginTopRight" ? 0 : (float)BuildPlate.Height);

            canvas.DrawLine(startX, endX, OriginPaintX);
            canvas.DrawLine(startY, endY, OriginPaintY);

            canvas.DrawCircle(centerC, 1f, OriginPaintC);

            canvas.Restore();
        }

        private void EditorMode()
        {
            mode = "editor";
            PreviewGcodeCheckbox.IsChecked = false;
            ShapeObjectLayer.InvalidateVisual();
            GcodeTextColumn.Width = new GridLength(0);
            CenterView();
        }

        private void GcodeMode()
        {
            mode = "gcode";
            PreviewGcodeCheckbox.IsChecked = true;
            GcodeSlider.Maximum = exportPoints.Sum(p => p?.Count ?? 0);
            GcodeSlider.Value = GcodeSlider.Maximum;
            Select(null);
            FillGcodeList();
            GcodeTextColumn.Width = new GridLength(320);
            HighlightGcodeLine();
            CenterView();
        }
    }
}
