using SkiaSharp;

namespace PlotterTool.UI.Rendering
{
    /// <summary>
    /// Renderar rutnät och bakgrund.
    /// </summary>
    public class GridRenderer
    {
        public void Draw(SKCanvas canvas, float width, float height, float gridSize, int divisions, SKColor minorColor, SKColor majorColor)
        {
            if (gridSize <= 0) return;

            float minorStep = gridSize / divisions;
            float majorStep = gridSize;

            using var minorPaint = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                Color = minorColor,
                StrokeWidth = 0.5f,
                IsAntialias = true
            };

            using var majorPaint = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                Color = majorColor,
                StrokeWidth = 1f,
                IsAntialias = true
            };

            // Vertical lines
            for (float x = 0; x <= width; x += minorStep)
            {
                bool isMajor = MathF.Abs(x % majorStep) < 0.001f;
                canvas.DrawLine(x, 0, x, height, isMajor ? majorPaint : minorPaint);
            }

            // Horizontal lines
            for (float y = 0; y <= height; y += minorStep)
            {
                bool isMajor = MathF.Abs(y % majorStep) < 0.001f;
                canvas.DrawLine(0, y, width, y, isMajor ? majorPaint : minorPaint);
            }
        }
    }
}