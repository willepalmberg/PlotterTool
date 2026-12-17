using PlotterTool.Core.Domain.Shapes;
using PlotterTool.Core.Domain.GCode;
using PlotterTool.Core.Domain.Fill;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace PlotterTool.UI.Rendering
{
    /// <summary>
    /// Huvud-renderingmotor som koordinerar alla renderers.
    /// </summary>
    public class RenderEngine
    {
        private readonly ShapeRenderer _shapeRenderer = new();
        private readonly GCodeRenderer _gcodeRenderer = new();
        private readonly GridRenderer _gridRenderer = new();
        private readonly SelectionRenderer _selectionRenderer = new();

        // View transform
        private SKMatrix _viewMatrix = SKMatrix.CreateIdentity();
        private float _zoom = 1f;
        private float _panX, _panY;

        // Settings
        public SKColor BackgroundColor { get; set; } = new SKColor(0x1e, 0x1e, 0x1e);
        public SKColor GridColor { get; set; } = new SKColor(0x33, 0x33, 0x33);
        public SKColor GridMajorColor { get; set; } = new SKColor(0x44, 0x44, 0x44);
        public float GridSize { get; set; } = 10f;
        public int GridDivisions { get; set; } = 10;
        public float BedWidth { get; set; } = 200f;
        public float BedHeight { get; set; } = 200f;
        public bool ShowGrid { get; set; } = true;
        public bool IsGCodeMode { get; set; }

        // Data
        public List<ShapeObject> Shapes { get; set; } = new();
        public GCodeResult? GCodeResult { get; set; }
        public bool ShowGCodePreview { get; set; }
        public bool ShowDrawPaths { get; set; } = true;
        public bool ShowTravelPaths { get; set; } = true;
        public bool ShowPen { get; set; } = true;

        // Selection
        public SKRect? SelectionRect { get; set; }

        public void UpdateViewMatrix(float zoom, float panX, float panY)
        {
            _zoom = zoom;
            _panX = panX;
            _panY = panY;

            _viewMatrix = SKMatrix.CreateIdentity();
            _viewMatrix = _viewMatrix.PostConcat(SKMatrix.CreateTranslation(_panX, _panY));
            _viewMatrix = _viewMatrix.PostConcat(SKMatrix.CreateScale(_zoom, _zoom));
        }

        public void OnPaintSurface(SKPaintSurfaceEventArgs e)
        {
            var canvas = e.Surface.Canvas;
            canvas.Clear(BackgroundColor);

            // Save and apply view transform
            canvas.Save();
            canvas.Concat(ref _viewMatrix);

            // Draw grid (behind everything)
            if (ShowGrid)
                _gridRenderer.Draw(canvas, BedWidth, BedHeight, GridSize, GridDivisions, GridColor, GridMajorColor);

            // Draw bed border
            DrawBedBorder(canvas);

            if (IsGCodeMode)
            {
                // G-code mode
                if (ShowGCodePreview && GCodeResult != null)
                {
                    _gcodeRenderer.Draw(canvas, GCodeResult, ShowDrawPaths, ShowTravelPaths, ShowPen);
                }
            }
            else
            {
                // Editor mode
                // Draw fill paths first (behind outlines)
                _shapeRenderer.DrawFills(canvas, Shapes);

                // Draw shapes
                _shapeRenderer.DrawShapes(canvas, Shapes);

                // Draw selection handles
                _selectionRenderer.DrawHandles(canvas, Shapes);

                // Draw selection rectangle
                if (SelectionRect.HasValue)
                    _selectionRenderer.DrawSelectionRect(canvas, SelectionRect.Value);
            }

            canvas.Restore();
        }

        private void DrawBedBorder(SKCanvas canvas)
        {
            using var paint = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                Color = new SKColor(0x88, 0x88, 0x88),
                StrokeWidth = 2f / _zoom,
                IsAntialias = true
            };
            canvas.DrawRect(0, 0, BedWidth, BedHeight, paint);
        }

        // Coordinate conversion
        public SKPoint ScreenToWorld(Point screenPoint)
        {
            var inv = _viewMatrix;
            inv.TryInvert(out inv);
            return inv.MapPoint(new SKPoint((float)screenPoint.X, (float)screenPoint.Y));
        }

        public Point WorldToScreen(SKPoint worldPoint)
        {
            var screen = _viewMatrix.MapPoint(worldPoint);
            return new Point(screen.X, screen.Y);
        }

        public void FitToBounds(SKRect bounds, float padding = 20f)
        {
            // TODO: Implement fit to bounds
        }
    }
}