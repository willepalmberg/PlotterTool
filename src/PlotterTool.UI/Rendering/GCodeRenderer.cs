using PlotterTool.Core.Domain.GCode;
using SkiaSharp;
using System.Collections.Generic;

namespace PlotterTool.UI.Rendering
{
    /// <summary>
    /// Renderar G-kod förhandsgranskning.
    /// </summary>
    public class GCodeRenderer
    {
        private readonly SKPaint _drawPaint = new()
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            IsAntialias = true,
            Color = new SKColor(0x00, 0xff, 0x00, 0xe0) // Green for draw
        };

        private readonly SKPaint _travelPaint = new()
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1f,
            IsAntialias = true,
            Color = new SKColor(0xff, 0x88, 0x00, 0x80), // Orange for travel
            PathEffect = SKPathEffect.CreateDash(new float[] { 4f, 4f }, 0)
        };

        private readonly SKPaint _penPaint = new()
        {
            Style = SKPaintStyle.Fill,
            IsAntialias = true,
            Color = SKColors.Red
        };

        public void Draw(SKCanvas canvas, GCodeResult result, bool showDraw, bool showTravel, bool showPen)
        {
            if (showDraw && result.DrawSegments.Count > 0)
            {
                foreach (var segment in result.DrawSegments)
                {
                    if (segment.Points.Count < 2) continue;
                    using var path = new SKPath();
                    path.MoveTo(segment.Points[0].X, segment.Points[0].Y);
                    for (int i = 1; i < segment.Points.Count; i++)
                        path.LineTo(segment.Points[i].X, segment.Points[i].Y);
                    canvas.DrawPath(path, _drawPaint);
                }
            }

            if (showTravel && result.TravelSegments.Count > 0)
            {
                foreach (var segment in result.TravelSegments)
                {
                    if (segment.Points.Count < 2) continue;
                    using var path = new SKPath();
                    path.MoveTo(segment.Points[0].X, segment.Points[0].Y);
                    for (int i = 1; i < segment.Points.Count; i++)
                        path.LineTo(segment.Points[i].X, segment.Points[i].Y);
                    canvas.DrawPath(path, _travelPaint);
                }
            }

            if (showPen)
            {
                // Draw pen position at end of last draw segment
                var lastDraw = result.DrawSegments.Count > 0 ? result.DrawSegments[^1] : null;
                if (lastDraw?.Points.Count > 0)
                {
                    var p = lastDraw.Points[^1];
                    canvas.DrawCircle(p.X, p.Y, 3f, _penPaint);
                }
            }
        }
    }
}