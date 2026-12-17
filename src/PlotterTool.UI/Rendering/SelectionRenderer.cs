using PlotterTool.Core.Domain.Shapes;
using SkiaSharp;
using System.Collections.Generic;

namespace PlotterTool.UI.Rendering
{
    /// <summary>
    /// Renderar urvalsindikatorer (handtag, urvalsrektangel).
    /// </summary>
    public class SelectionRenderer
    {
        private readonly SKPaint _handlePaint = new()
        {
            Style = SKPaintStyle.Fill,
            Color = SKColors.White,
            IsAntialias = true
        };

        private readonly SKPaint _handleBorderPaint = new()
        {
            Style = SKPaintStyle.Stroke,
            Color = SKColors.Blue,
            StrokeWidth = 1.5f,
            IsAntialias = true
        };

        private readonly SKPaint _selectionRectPaint = new()
        {
            Style = SKPaintStyle.Stroke,
            Color = SKColors.Blue,
            StrokeWidth = 1f,
            IsAntialias = true,
            PathEffect = SKPathEffect.CreateDash(new float[] { 4f, 4f }, 0)
        };

        private const float HandleSize = 8f;

        public void DrawHandles(SKCanvas canvas, List<ShapeObject> shapes)
        {
            foreach (var shape in shapes)
            {
                if (!shape.IsSelected) continue;

                var bounds = shape.Bounds;
                var handles = new SKPoint[]
                {
                    new(bounds.Left, bounds.Top),           // Top-left
                    new(bounds.MidX, bounds.Top),           // Top-center
                    new(bounds.Right, bounds.Top),          // Top-right
                    new(bounds.Left, bounds.MidY),          // Middle-left
                    new(bounds.Right, bounds.MidY),         // Middle-right
                    new(bounds.Left, bounds.Bottom),        // Bottom-left
                    new(bounds.MidX, bounds.Bottom),        // Bottom-center
                    new(bounds.Right, bounds.Bottom)        // Bottom-right
                };

                foreach (var h in handles)
                {
                    var rect = new SKRect(h.X - HandleSize / 2f, h.Y - HandleSize / 2f,
                                         h.X + HandleSize / 2f, h.Y + HandleSize / 2f);
                    canvas.DrawRect(rect, _handlePaint);
                    canvas.DrawRect(rect, _handleBorderPaint);
                }

                // Rotation handle (above top-center)
                var rotHandle = new SKPoint(bounds.MidX, bounds.Top - 20f);
                var rotRect = new SKRect(rotHandle.X - HandleSize / 2f, rotHandle.Y - HandleSize / 2f,
                                        rotHandle.X + HandleSize / 2f, rotHandle.Y + HandleSize / 2f);
                canvas.DrawRect(rotRect, _handlePaint);
                canvas.DrawRect(rotRect, _handleBorderPaint);
            }
        }

        public void DrawSelectionRect(SKCanvas canvas, SKRect rect)
        {
            canvas.DrawRect(rect, _selectionRectPaint);
        }

        /// <summary>
        /// Kollar om en punkt är över ett handtag.
        /// </summary>
        public (ShapeObject shape, int handleIndex)? HitTestHandle(List<ShapeObject> shapes, SKPoint point, float zoom)
        {
            float scaledHandle = HandleSize / zoom * 1.5f; // Larger hit area

            foreach (var shape in shapes)
            {
                if (!shape.IsSelected) continue;

                var bounds = shape.Bounds;
                var handles = new SKPoint[]
                {
                    new(bounds.Left, bounds.Top),
                    new(bounds.MidX, bounds.Top),
                    new(bounds.Right, bounds.Top),
                    new(bounds.Left, bounds.MidY),
                    new(bounds.Right, bounds.MidY),
                    new(bounds.Left, bounds.Bottom),
                    new(bounds.MidX, bounds.Bottom),
                    new(bounds.Right, bounds.Bottom),
                    new(bounds.MidX, bounds.Top - 20f) // Rotation
                };

                for (int i = 0; i < handles.Length; i++)
                {
                    if (SKPoint.Distance(point, handles[i]) <= scaledHandle)
                        return (shape, i);
                }
            }
            return null;
        }
    }
}