using PlotterTool.Core.Domain.Shapes;
using PlotterTool.Core.Domain.Fill;
using SkiaSharp;
using System.Collections.Generic;

namespace PlotterTool.UI.Rendering
{
    /// <summary>
    /// Renderar former (konturer, fyllning, text).
    /// </summary>
    public class ShapeRenderer
    {
        private readonly SKPaint _outlinePaint = new()
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1f,
            IsAntialias = true,
            Color = SKColors.Cyan
        };

        private readonly SKPaint _selectedOutlinePaint = new()
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 2f,
            IsAntialias = true,
            Color = SKColors.Red
        };

        private readonly SKPaint _hoverPaint = new()
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            IsAntialias = true,
            Color = SKColors.Yellow,
            PathEffect = SKPathEffect.CreateDash(new float[] { 4f, 4f }, 0)
        };

        private readonly SKPaint _fillPaint = new()
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 0.5f,
            IsAntialias = true,
            Color = new SKColor(0x00, 0xff, 0x00, 0x80)
        };

        public void DrawShapes(SKCanvas canvas, List<ShapeObject> shapes)
        {
            foreach (var shape in shapes)
            {
                var paint = shape.IsSelected ? _selectedOutlinePaint : _outlinePaint;
                paint.StrokeWidth = shape.PenWidth;

                if (shape.IsHovered && !shape.IsSelected)
                {
                    DrawShapePath(canvas, shape, _hoverPaint);
                }

                DrawShapePath(canvas, shape, paint);
            }
        }

        public void DrawFills(SKCanvas canvas, List<ShapeObject> shapes)
        {
            foreach (var shape in shapes)
            {
                if (shape.Fill == FillMode.None) continue;
                if (shape.FillPaths == null || shape.FillPaths.Count == 0) continue;

                _fillPaint.Color = shape.IsSelected ? new SKColor(0xff, 0x00, 0x00, 0x80) : new SKColor(0x00, 0xff, 0x00, 0x60);
                _fillPaint.StrokeWidth = shape.PenWidth * 0.8f;

                foreach (var path in shape.FillPaths)
                {
                    if (path.Count < 2) continue;
                    using var skPath = new SKPath();
                    skPath.MoveTo(path[0]);
                    for (int i = 1; i < path.Count; i++)
                        skPath.LineTo(path[i]);
                    canvas.DrawPath(skPath, _fillPaint);
                }
            }
        }

        private void DrawShapePath(SKCanvas canvas, ShapeObject shape, SKPaint paint)
        {
            if (shape.IsPath && shape.PathData != null)
            {
                canvas.DrawPath(shape.PathData, paint);
            }
            else
            {
                var rect = shape.Bounds;
                switch (shape.ShapeType)
                {
                    case ShapeType.Rect:
                        canvas.DrawRect(rect, paint);
                        break;
                    case ShapeType.RoundRect:
                        var rad = MathF.Min(shape.Radius, MathF.Min(rect.Width, rect.Height) / 2f);
                        canvas.DrawRoundRect(rect, rad, rad, paint);
                        break;
                    case ShapeType.Circle:
                        canvas.DrawOval(rect.MidX, rect.MidY, rect.Width / 2f, rect.Height / 2f, paint);
                        break;
                    case ShapeType.Triangle:
                        {
                            using var path = new SKPath();
                            path.MoveTo(rect.Left, rect.Bottom);
                            path.LineTo(rect.Right, rect.Bottom);
                            path.LineTo(rect.MidX, rect.Top);
                            path.Close();
                            canvas.DrawPath(path, paint);
                            break;
                        }
                    case ShapeType.Text:
                        DrawText(canvas, shape, paint);
                        break;
                }
            }
        }

        private void DrawText(SKCanvas canvas, ShapeObject shape, SKPaint paint)
        {
            var typeface = SKTypeface.FromFamilyName(shape.FontFamily) ?? SKTypeface.Default;
            using var font = new SKFont(typeface, shape.FontSize);
            using var textPaint = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                Color = paint.Color,
                StrokeWidth = paint.StrokeWidth,
                IsAntialias = paint.IsAntialias,
                PathEffect = paint.PathEffect
            };
            var textPath = font.GetTextPath(shape.Text ?? "");
            var bounds = new SKRect();
            textPath.GetBounds(out bounds);
            var offsetX = shape.X + shape.Width / 2f - bounds.MidX;
            var offsetY = shape.Y + shape.Height / 2f - bounds.MidY;

            canvas.Save();
            canvas.Translate(offsetX, offsetY);
            if (shape.Rotation != 0f)
                canvas.RotateDegrees(shape.Rotation, shape.Center.X - offsetX, shape.Center.Y - offsetY);
            canvas.DrawPath(textPath, textPaint);
            canvas.Restore();
        }
    }
}