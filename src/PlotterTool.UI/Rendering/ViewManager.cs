using PlotterTool.Core.Domain.Shapes;
using SkiaSharp;
using System.Collections.Generic;
using System.Windows;

namespace PlotterTool.UI.Rendering
{
    /// <summary>
    /// Hanterar vyoperationer: zoom, pan, fit selection, center view.
    /// </summary>
    public class ViewManager
    {
        private float _zoom = 1f;
        private float _panX, _panY;
        private readonly float _minZoom = 0.01f;
        private readonly float _maxZoom = 100f;

        public float Zoom => _zoom;
        public float PanX => _panX;
        public float PanY => _panY;

        public event Action<float, float, float>? ViewChanged; // zoom, panX, panY

        public void ZoomAt(float factor, float centerX, float centerY)
        {
            var newZoom = MathF.Max(_minZoom, MathF.Min(_maxZoom, _zoom * factor));
            if (MathF.Abs(newZoom - _zoom) < 0.001f) return;

            // Adjust pan to keep center point fixed
            float dx = centerX - _panX;
            float dy = centerY - _panY;
            _panX = centerX - dx * (newZoom / _zoom);
            _panY = centerY - dy * (newZoom / _zoom);
            _zoom = newZoom;

            ViewChanged?.Invoke(_zoom, _panX, _panY);
        }

        public void Pan(float dx, float dy)
        {
            _panX += dx;
            _panY += dy;
            ViewChanged?.Invoke(_zoom, _panX, _panY);
        }

        public void SetZoom(float zoom, float? centerX = null, float? centerY = null)
        {
            zoom = MathF.Max(_minZoom, MathF.Min(_maxZoom, zoom));
            if (centerX.HasValue && centerY.HasValue)
            {
                float dx = centerX.Value - _panX;
                float dy = centerY.Value - _panY;
                _panX = centerX.Value - dx * (zoom / _zoom);
                _panY = centerY.Value - dy * (zoom / _zoom);
            }
            _zoom = zoom;
            ViewChanged?.Invoke(_zoom, _panX, _panY);
        }

        public void CenterView(float viewportWidth, float viewportHeight, float bedWidth, float bedHeight)
        {
            // Center the bed in the viewport
            _zoom = MathF.Min(viewportWidth / bedWidth, viewportHeight / bedHeight) * 0.9f;
            _panX = (viewportWidth - bedWidth * _zoom) / 2f;
            _panY = (viewportHeight - bedHeight * _zoom) / 2f;
            ViewChanged?.Invoke(_zoom, _panX, _panY);
        }

        public void FitSelection(List<ShapeObject> shapes, float viewportWidth, float viewportHeight, float padding = 20f)
        {
            var selected = shapes.FindAll(s => s.IsSelected);
            if (selected.Count == 0)
            {
                // Fit all shapes
                selected = new List<ShapeObject>(shapes);
            }
            if (selected.Count == 0) return;

            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;

            foreach (var s in selected)
            {
                var bounds = s.Bounds;
                if (bounds.Left < minX) minX = bounds.Left;
                if (bounds.Top < minY) minY = bounds.Top;
                if (bounds.Right > maxX) maxX = bounds.Right;
                if (bounds.Bottom > maxY) maxY = bounds.Bottom;
            }

            float contentW = maxX - minX;
            float contentH = maxY - minY;

            if (contentW <= 0 || contentH <= 0) return;

            float scaleX = (viewportWidth - 2 * padding) / contentW;
            float scaleY = (viewportHeight - 2 * padding) / contentH;
            _zoom = MathF.Min(scaleX, scaleY);

            _panX = -minX * _zoom + (viewportWidth - contentW * _zoom) / 2f;
            _panY = -minY * _zoom + (viewportHeight - contentH * _zoom) / 2f;

            ViewChanged?.Invoke(_zoom, _panX, _panY);
        }

        public SKMatrix GetViewMatrix()
        {
            var matrix = SKMatrix.CreateIdentity();
            matrix = matrix.PostConcat(SKMatrix.CreateTranslation(_panX, _panY));
            matrix = matrix.PostConcat(SKMatrix.CreateScale(_zoom, _zoom));
            return matrix;
        }

        public SKPoint ScreenToWorld(Point screenPoint, SKMatrix viewMatrix)
        {
            var inv = viewMatrix;
            inv.TryInvert(out inv);
            return inv.MapPoint(new SKPoint((float)screenPoint.X, (float)screenPoint.Y));
        }

        public Point WorldToScreen(SKPoint worldPoint, SKMatrix viewMatrix)
        {
            var screen = viewMatrix.MapPoint(worldPoint);
            return new Point(screen.X, screen.Y);
        }
    }
}