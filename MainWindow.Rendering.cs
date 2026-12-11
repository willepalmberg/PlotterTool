using PlotterTool.Models;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using System.Diagnostics;
using System.Windows;

namespace PlotterTool
{
    public partial class MainWindow
    {
        const float HandleScreenSize = 8f;
        float HandleHalf => HandleScreenSize / 2f / zoom;
        const float RotateHandleScreenOffset = 25f;
        public string mode = "editor"; // Sätt till "editor" eller "gcode"

        readonly SKPaint drawPaint = new()
        {
            Color = SKColors.Red,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round
        };
        readonly SKPaint gridMinorPaint = new()
        {
            Color = new SKColor(0x5A, 0x5A, 0x5A),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 0,
            IsAntialias = false
        };
        readonly SKPaint gridMajorPaint = new()
        {
            Color = new SKColor(0xBF, 0xBF, 0xBF),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 0,
            IsAntialias = false
        };
        readonly SKPaint bedBorderPaint = new()
        {
            Color = new SKColor(0x50, 0x50, 0x50),
            Style = SKPaintStyle.Stroke,
            IsAntialias = true
        };

        readonly SKPaint fill = new()
        {
            Style = SKPaintStyle.Fill,
            Color = SKColors.DodgerBlue.WithAlpha(40)
        };

        readonly SKPaint border = new()
        {
            Style = SKPaintStyle.Stroke,
            Color = SKColors.DodgerBlue,

            IsAntialias = true
        };

        readonly SKPaint dash = new()
        {
            Color = SKColors.DodgerBlue,
            Style = SKPaintStyle.Stroke,

            IsAntialias = true
        };

        readonly SKPaint paint = new()
        {
            Style = SKPaintStyle.Stroke,
            IsAntialias = true,
        };
        readonly SKPaint handleFillPaint = new()
        {
            Color = SKColors.White,
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };

        readonly SKPaint handleOutlinePaint = new()
        {
            Color = SKColors.Blue,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            IsAntialias = true
        };

        readonly SKPaint handleStemPaint = new()
        {
            Color = SKColors.Blue,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true
        };

        readonly SKPaint originPaintX = new()
        {
            Color = SKColors.Red,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true
        };

        readonly SKPaint originPaintY = new()
        {
            Color = SKColors.Green,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true
        };

        readonly SKPaint originPaintCenter = new()
        {
            Color = SKColors.White,
            Style = SKPaintStyle.Fill,
            IsAntialias = true
        };

        SKPath? gridMinorPath;
        SKPath? gridMajorPath;
        float gridCachedW = -1, gridCachedH = -1;

        readonly SKPaint travelPaint = new()
        {
            Color = SKColors.Blue,
            Style = SKPaintStyle.Stroke,
            IsAntialias = true,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round
        };
        readonly SKPaint penPaint = new()
        {
            Color = SKColors.LightCyan,
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round
        };

        int[] cumulative = Array.Empty<int>();
        readonly SKPathBuilder doneDrawBuilder = new();
        readonly SKPathBuilder doneTravelBuilder = new();
        SKPath? doneDraw;
        SKPath? doneTravel;
        bool doneDirty = true;
        int donePaths;

        SKPathEffect? selectionDashEffect;
        float selectionDashZoom = -1;

        SKSurface? panSurface;

        SKColor clearColor = new SKColor(0x19, 0x19, 0x19);

        // Här renderas allt till skärmen: ShapeObjects, markering handles, selected, mm...
        void ShapeObjectLayer_PaintSurface(
            object sender, SKPaintSurfaceEventArgs e)
        {
            var canvas = e.Surface.Canvas;

            var pw = e.Info.Width;
            var ph = e.Info.Height;

            canvas.Clear(clearColor);

            try
            {
                // Normal full-resolution rendering
                if (mode == "editor")
                    DrawEditor(canvas, pw, ph);
                else
                    DrawGcode(canvas, pw, ph);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("PAINT ERROR: " + ex);
            }
        }

        // Ritar den vanliga vyn för editorn
        void DrawEditor(SKCanvas canvas, int pw, int ph)
        {
            if (ShapeObjectLayer.ActualWidth <= 0 || ShapeObjectLayer.ActualHeight <= 0) return;
            var dpiX = pw / (float)ShapeObjectLayer.ActualWidth;
            var dpiY = ph / (float)ShapeObjectLayer.ActualHeight;

            canvas.Save();
            canvas.Scale(dpiX, dpiY);
            canvas.Translate(pan.X, pan.Y);
            canvas.Scale(zoom);

            DrawGrid(canvas);
            DrawOrigin(canvas);

            foreach (var r in ShapeObjects)
            {
                var isSel = selectedSet.Contains(r);
                paint.Color = isSel ? selectedColor : shapeColor;
                paint.StrokeWidth = 1.5f / zoom + (isSel ? .1f : .05f);

                if (r.Fill != FillMode.None)
                {
                    var fillPath = GetFillCache(r, out float fdx, out float fdy);

                    fillPreviewPaint.Color = (isSel ? selectedColor : shapeColor).WithAlpha(110);
                    fillPreviewPaint.StrokeWidth = Math.Max(r.PenWidth, 1f / zoom);

                    canvas.Save();
                    canvas.Translate(fdx, fdy);
                    canvas.DrawPath(fillPath, fillPreviewPaint);
                    canvas.Restore();
                }

                if (r.DrawOutline || r.Fill == FillMode.None)
                {
                    if (!r.DrawOutline)
                        paint.Color = paint.Color.WithAlpha(70);

                    var center = r.Center;
                    canvas.Save();
                    canvas.RotateDegrees(r.Rotation, center.X, center.Y);

                    if (r.isPath)
                    {
                        var pc = GetPathCache(r);
                        canvas.Translate(r.X - pc.X, r.Y - pc.Y);
                        canvas.DrawPath(pc.Path, paint);
                    }
                    else if (r.Shape == "text")
                    {
                        using var textPaint = new SKPaint
                        {
                            Color = isSel ? selectedColor : shapeColor,
                            IsAntialias = true,
                        };

                        canvas.DrawText(SKTextBlob.Create(r.Text ?? "New text", new SKFont()), r.X, r.Y + 12, textPaint);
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
            }

            if (selectedSet.Count > 0 && !isMarquee)
            {
                GetSelectionFrame(out var rect, out var rot);
                var multi = selectedSet.Count > 1;

                if (multi)
                {
                    if (selectionDashZoom != zoom)
                    {
                        selectionDashEffect?.Dispose();

                        selectionDashEffect = SKPathEffect.CreateDash(
                            new[] { 6f / zoom, 4f / zoom }, 0);

                        selectionDashZoom = zoom;
                        dash.PathEffect = selectionDashEffect;
                    }

                    dash.StrokeWidth = 1f / zoom;
                    canvas.DrawRect(rect, dash);
                }

                DrawHandles(canvas, rect, rot, showRotate: !multi);
            }

            if (MarqueeRect is SKRect m)
            {
                border.StrokeWidth = 1f / zoom;
                canvas.DrawRect(m, fill);
                canvas.DrawRect(m, border);
            }

            canvas.Restore();
        }

        // Ritar endast gcode preview; ingen select, hendles, mm...
        void DrawGcode(SKCanvas canvas, int pw, int ph)
        {
            if (ShapeObjectLayer.ActualWidth <= 0 || ShapeObjectLayer.ActualHeight <= 0) return;
            var dpiX = pw / (float)ShapeObjectLayer.ActualWidth;
            var dpiY = ph / (float)ShapeObjectLayer.ActualHeight;

            canvas.Save();
            canvas.Scale(dpiX, dpiY);
            canvas.Translate(pan.X, pan.Y);
            canvas.Scale(zoom);

            DrawGrid(canvas);
            DrawOrigin(canvas);

            var v = (int)GcodeSlider.Value;

            if (exportArrays.Count == 0 || v <= 0)
            {
                canvas.Restore();
                return;
            }

            var showDraw = ShowDrawPaths.IsChecked == true;
            var showTravel = ShowTravelPaths.IsChecked == true;

            drawPaint.StrokeWidth = 1.5f / zoom + .05f;
            travelPaint.StrokeWidth = 1.15f / zoom;

            var idx = Array.BinarySearch(cumulative, v);
            if (idx < 0) idx = ~idx;
            if (idx >= exportArrays.Count) idx = exportArrays.Count - 1;

            var before = idx == 0 ? 0 : cumulative[idx - 1];
            var take = Math.Clamp(v - before, 1, exportArrays[idx].Length);

            if (donePaths > idx)
            {
                doneDrawBuilder.Reset();
                doneTravelBuilder.Reset();
                donePaths = 0;
                doneDirty = true;
            }

            while (donePaths < idx)
            {
                var a = exportArrays[donePaths];
                doneDrawBuilder.AddPoly(a, false);

                if (donePaths > 0)
                {
                    doneTravelBuilder.MoveTo(exportArrays[donePaths - 1][^1]);
                    doneTravelBuilder.LineTo(a[0]);
                }

                donePaths++;
                doneDirty = true;
            }

            if (doneDirty)
            {
                doneDraw?.Dispose();
                doneTravel?.Dispose();
                doneDraw = doneDrawBuilder.Snapshot();
                doneTravel = doneTravelBuilder.Snapshot();
                doneDirty = false;
            }

            var cur = exportArrays[idx];

            if (showTravel)
            {
                var originPt = origin switch
                {
                    "OriginTopLeft" => new SKPoint(0, 0),
                    "OriginTopRight" => new SKPoint((float)BuildPlate.Width, 0),
                    "OriginBottomLeft" => new SKPoint(0, (float)BuildPlate.Height),
                    _ => new SKPoint((float)BuildPlate.Width, (float)BuildPlate.Height)
                };

                canvas.DrawLine(originPt, exportArrays[0][0], travelPaint);

                if (doneTravel != null) canvas.DrawPath(doneTravel, travelPaint);

                if (idx > 0)
                    canvas.DrawLine(exportArrays[idx - 1][^1], cur[0], travelPaint);
            }

            if (showDraw)
            {
                if (doneDraw != null) canvas.DrawPath(doneDraw, drawPaint);

                if (take >= 2)
                {
                    using var pb = new SKPathBuilder();
                    pb.MoveTo(cur[0]);
                    for (int j = 1; j < take; j++) pb.LineTo(cur[j]);
                    using var partial = pb.Detach();
                    canvas.DrawPath(partial, drawPaint);
                }
            }

            if (ShowPen.IsChecked == true)
                canvas.DrawCircle(cur[take - 1], 5f / zoom, penPaint);

            canvas.Restore();
        }

        // rendera handles baserat på ShapeObjects outline
        void DrawHandles(SKCanvas canvas, SKRect rect, float rot, bool showRotate)
        {
            var h = HandleHalf;

            handleOutlinePaint.StrokeWidth = 1.5f / zoom;
            handleStemPaint.StrokeWidth = 1f / zoom;

            var pts = GetHandlePoints(rect, rot);

            if (showRotate)
                canvas.DrawLine(
                    pts[5].X, pts[5].Y,
                    pts[9].X, pts[9].Y,
                    handleStemPaint
                );

            for (int i = 0; i < pts.Length; i++)
            {
                if (i == 9 && !showRotate) continue;

                var p = pts[i];

                if (i == 9)
                {
                    canvas.DrawCircle(p.X, p.Y, h, handleFillPaint);
                    canvas.DrawCircle(p.X, p.Y, h, handleOutlinePaint);
                }
                else
                {
                    var hr = new SKRect(
                        p.X - h, p.Y - h,
                        p.X + h, p.Y + h
                    );

                    canvas.DrawRect(hr, handleFillPaint);
                    canvas.DrawRect(hr, handleOutlinePaint);
                }
            }
        }

        void EnsureGridPaths(float w, float h)
        {
            if (gridMinorPath != null && gridCachedW == w && gridCachedH == h) return;

            gridMinorPath?.Dispose();
            gridMajorPath?.Dispose();

            using var minor = new SKPathBuilder();
            using var major = new SKPathBuilder();

            for (int x = 0; x <= (int)w; x++)
            {
                var b = x % 10 == 0 ? major : minor;
                b.MoveTo(x, 0);
                b.LineTo(x, h);
            }

            for (int y = 0; y <= (int)h; y++)
            {
                var b = y % 10 == 0 ? major : minor;
                b.MoveTo(0, y);
                b.LineTo(w, y);
            }

            gridMinorPath = minor.Detach();
            gridMajorPath = major.Detach();
            gridCachedW = w;
            gridCachedH = h;
        }

        void DrawGrid(SKCanvas canvas)
        {
            var w = (float)BuildPlate.Width;
            var h = (float)BuildPlate.Height;
            if (w <= 0 || h <= 0) return;

            bedBorderPaint.StrokeWidth = 1.5f / zoom;
            canvas.DrawRect(-0.5f / zoom, -0.5f / zoom, w + 1f / zoom, h + 1f / zoom, bedBorderPaint);

            if (ShowGridCheckbox.IsChecked != true) return;

            EnsureGridPaths(w, h);

            if (zoom >= 3f)
                canvas.DrawPath(gridMinorPath!, gridMinorPaint);

            canvas.DrawPath(gridMajorPath!, gridMajorPaint);
        }

        void DrawOrigin(SKCanvas canvas)
        {
            canvas.Save();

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

            canvas.DrawLine(startX, endX, originPaintX);
            canvas.DrawLine(startY, endY, originPaintY);

            canvas.DrawCircle(centerC, 5f / zoom, originPaintCenter);

            canvas.Restore();
        }

        void EditorMode(bool c = false)
        {
            mode = "editor";
            PreviewGcodeCheckbox.IsChecked = false;
            RequestRedraw();
            GcodeTextColumn.Width = new GridLength(0);
            Controls.Visibility = Visibility.Hidden;
            if (c) CenterView();
        }

        void GcodeMode()
        {
            mode = "gcode";
            PreviewGcodeCheckbox.IsChecked = true;
            GcodeSlider.Maximum = exportPoints.Sum(p => p?.Count ?? 0);
            GcodeSlider.Value = GcodeSlider.Maximum;
            Select(null);
            FillGcodeList();
            GcodeTextColumn.Width = new GridLength(320);
            Controls.Visibility = Visibility.Visible;
            HighlightGcodeLine();
        }

        sealed class PathCache
        {
            public SKPath Path = null!;
            public float X, Y, W, H, Scale;
            public int Count;
        }

        readonly System.Runtime.CompilerServices.ConditionalWeakTable<ShapeObject, PathCache> pathCache = new();

        PathCache GetPathCache(ShapeObject r)
        {
            if (!pathCache.TryGetValue(r, out var c))
            {
                c = new PathCache();
                pathCache.Add(r, c);
            }

            if (c.Path == null || c.W != r.Width || c.H != r.Height || c.Scale != r.Scale || c.Count != r.points.Count)
            {
                c.Path?.Dispose();
                using var pb = new SKPathBuilder();

                foreach (var contour in r.ToSKContours())
                    pb.AddPoly(contour, false);

                c.Path = pb.Detach();
                c.X = r.X; c.Y = r.Y; c.W = r.Width; c.H = r.Height; c.Scale = r.Scale; c.Count = r.points.Count;
            }

            return c;
        }

        sealed class FillCache
        {
            public SKPath Path = null!;
            public float X, Y, W, H, Scale, Rotation, Radius, Spacing, Angle, PenWidth;
            public FillMode Mode;
            public int PointCount, InsetCount;
        }

        readonly System.Runtime.CompilerServices.ConditionalWeakTable<ShapeObject, FillCache> fillCache = new();

        readonly SKPaint fillPreviewPaint = new()
        {
            Style = SKPaintStyle.Stroke,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            IsAntialias = true
        };

        SKPath GetFillCache(ShapeObject r, out float dx, out float dy)
        {
            var c = fillCache.GetValue(r, _ => new FillCache());

            if (c.Path == null ||
                c.W != r.Width || c.H != r.Height ||
                c.Scale != r.Scale || c.Rotation != r.Rotation ||
                c.Radius != r.Radius || c.Mode != r.Fill ||
                c.Spacing != r.FillSpacing || c.Angle != r.FillAngle ||
                c.PenWidth != r.PenWidth || c.InsetCount != r.InsetCount ||
                c.PointCount != r.points.Count)
            {
                c.Path?.Dispose();
                using var pb = new SKPathBuilder();

                foreach (var line in ShapeFill.GenerateFillPaths(r))
                    if (line.Count >= 2)
                        pb.AddPoly(line.ToArray(), false);

                c.Path = pb.Detach();

                c.X = r.X; c.Y = r.Y; c.W = r.Width; c.H = r.Height;
                c.Scale = r.Scale; c.Rotation = r.Rotation; c.Radius = r.Radius;
                c.Mode = r.Fill; c.Spacing = r.FillSpacing; c.Angle = r.FillAngle;
                c.PenWidth = r.PenWidth; c.InsetCount = r.InsetCount;
                c.PointCount = r.points.Count;
            }

            dx = r.X - c.X;
            dy = r.Y - c.Y;
            return c.Path;
        }

        void InvalidateShapeCache(ShapeObject s)
        {
            pathCache.Remove(s);
            fillCache.Remove(s);
        }
    }
}