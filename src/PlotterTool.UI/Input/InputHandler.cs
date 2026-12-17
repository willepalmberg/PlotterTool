using PlotterTool.Core.Domain.Shapes;
using SkiaSharp;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;

namespace PlotterTool.UI.Input
{
    /// <summary>
    /// Hanterar mus- och tangentbordsinteraktion för arbetsytan.
    /// </summary>
    public class InputHandler
    {
        private readonly List<ShapeObject> _shapes;
        private readonly Func<Point, SKPoint> _screenToWorld;
        private readonly Action? _requestRedraw;

        // State
        private Point _lastMousePos;
        private SKPoint _lastWorldPos;
        private ShapeObject? _hoveredShape;
        private ShapeObject? _draggedShape;
        private bool _isPanning;
        private bool _isSelecting;
        private Point _selectionStart;
        private bool _snappingEnabled = true;
        private float _snapGridSize = 10f;

        public event Action<ShapeObject?>? HoverChanged;
        public event Action<ShapeObject?>? SelectionChanged;
        public event Action<List<ShapeObject>>? MultiSelectionChanged;
        public event Action<double, double>? ViewChanged; // panX, panY
        public event Action<double>? ZoomChanged;

        public InputHandler(List<ShapeObject> shapes, Func<Point, SKPoint> screenToWorld, Action? requestRedraw = null)
        {
            _shapes = shapes;
            _screenToWorld = screenToWorld;
            _requestRedraw = requestRedraw;
        }

        public void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(sender as IInputElement);
            _lastMousePos = pos;
            _lastWorldPos = _screenToWorld(pos);

            var hitShape = HitTest(_lastWorldPos);

            if (e.ChangedButton == MouseButton.Left)
            {
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && hitShape != null)
                {
                    // Toggle selection with Ctrl+Click
                    hitShape.IsSelected = !hitShape.IsSelected;
                    SelectionChanged?.Invoke(hitShape);
                }
                else if (hitShape != null)
                {
                    // Start drag
                    _draggedShape = hitShape;
                    if (!hitShape.IsSelected)
                    {
                        ClearSelection();
                        hitShape.IsSelected = true;
                        SelectionChanged?.Invoke(hitShape);
                    }
                }
                else
                {
                    // Start selection rectangle
                    _isSelecting = true;
                    _selectionStart = pos;
                    ClearSelection();
                }
            }
            else if (e.ChangedButton == MouseButton.Right)
            {
                // Start pan
                _isPanning = true;
            }

            _requestRedraw?.Invoke();
        }

        public void OnMouseMove(object sender, MouseEventArgs e)
        {
            var pos = e.GetPosition(sender as IInputElement);
            var worldPos = _screenToWorld(pos);

            // Update hover
            var hitShape = HitTest(worldPos);
            if (hitShape != _hoveredShape)
            {
                if (_hoveredShape != null) _hoveredShape.IsHovered = false;
                _hoveredShape = hitShape;
                if (_hoveredShape != null) _hoveredShape.IsHovered = true;
                HoverChanged?.Invoke(_hoveredShape);
            }

            if (e.LeftButton == MouseButtonState.Pressed)
            {
                if (_isSelecting)
                {
                    // Update selection rectangle
                    _requestRedraw?.Invoke();
                }
                else if (_draggedShape != null)
                {
                    // Drag selected shapes
                    float dx = worldPos.X - _lastWorldPos.X;
                    float dy = worldPos.Y - _lastWorldPos.Y;

                    if (_snappingEnabled)
                    {
                        dx = Snap(dx);
                        dy = Snap(dy);
                    }

                    foreach (var s in _shapes)
                    {
                        if (s.IsSelected)
                        {
                            s.X += dx;
                            s.Y += dy;
                        }
                    }
                    _lastWorldPos = worldPos;
                    _requestRedraw?.Invoke();
                }
            }
            else if (e.RightButton == MouseButtonState.Pressed && _isPanning)
            {
                // Pan view
                double dx = pos.X - _lastMousePos.X;
                double dy = pos.Y - _lastMousePos.Y;
                ViewChanged?.Invoke(dx, dy);
                _lastMousePos = pos;
            }

            _lastMousePos = pos;
        }

        public void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(sender as IInputElement);

            if (e.ChangedButton == MouseButton.Left)
            {
                if (_isSelecting)
                {
                    // Finish selection rectangle
                    var rect = GetSelectionRect(_selectionStart, pos);
                    SelectInRect(rect);
                    _isSelecting = false;
                }
                _draggedShape = null;
            }
            else if (e.ChangedButton == MouseButton.Right)
            {
                _isPanning = false;
            }

            _requestRedraw?.Invoke();
        }

        public void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var pos = e.GetPosition(sender as IInputElement);
            var worldBefore = _screenToWorld(pos);

            double zoomFactor = e.Delta > 0 ? 1.1 : 1 / 1.1;
            ZoomChanged?.Invoke(zoomFactor);

            var worldAfter = _screenToWorld(pos);
            double dx = worldAfter.X - worldBefore.X;
            double dy = worldAfter.Y - worldBefore.Y;
            ViewChanged?.Invoke(-dx, -dy);

            _requestRedraw?.Invoke();
        }

        public void OnKeyDown(KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Delete:
                    DeleteSelected();
                    break;
                case Key.C when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                    CopySelected();
                    break;
                case Key.Z when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                    // Undo handled by ViewModel
                    break;
                case Key.Y when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                    // Redo handled by ViewModel
                    break;
                case Key.A when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                    SelectAll();
                    break;
                case Key.Escape:
                    ClearSelection();
                    break;
            }
        }

        private ShapeObject? HitTest(SKPoint worldPos)
        {
            // Check in reverse order (topmost first)
            for (int i = _shapes.Count - 1; i >= 0; i--)
            {
                var shape = _shapes[i];
                if (ContainsPoint(shape, worldPos))
                    return shape;
            }
            return null;
        }

        private bool ContainsPoint(ShapeObject shape, SKPoint p)
        {
            var bounds = shape.Bounds;
            // Expand slightly for easier hitting
            bounds.Inflate(5, 5);
            return bounds.Contains(p.X, p.Y);
        }

        private float Snap(float v) => MathF.Round(v / _snapGridSize) * _snapGridSize;

        private SKRect GetSelectionRect(Point p1, Point p2)
        {
            var w1 = _screenToWorld(p1);
            var w2 = _screenToWorld(p2);
            float left = MathF.Min(w1.X, w2.X);
            float top = MathF.Min(w1.Y, w2.Y);
            float right = MathF.Max(w1.X, w2.X);
            float bottom = MathF.Max(w1.Y, w2.Y);
            return new SKRect(left, top, right, bottom);
        }

        private void SelectInRect(SKRect rect)
        {
            var selected = new List<ShapeObject>();
            foreach (var s in _shapes)
            {
                if (rect.IntersectsWith(s.Bounds))
                {
                    s.IsSelected = true;
                    selected.Add(s);
                }
            }
            if (selected.Count > 0)
                MultiSelectionChanged?.Invoke(selected);
        }

        private void ClearSelection()
        {
            foreach (var s in _shapes)
                s.IsSelected = false;
            SelectionChanged?.Invoke(null);
        }

        private void SelectAll()
        {
            foreach (var s in _shapes)
                s.IsSelected = true;
            MultiSelectionChanged?.Invoke(new List<ShapeObject>(_shapes));
        }

        private void DeleteSelected()
        {
            var toRemove = _shapes.Where(s => s.IsSelected).ToList();
            foreach (var s in toRemove)
                _shapes.Remove(s);
            SelectionChanged?.Invoke(null);
            _requestRedraw?.Invoke();
        }

        private void CopySelected()
        {
            var selected = _shapes.Where(s => s.IsSelected).ToList();
            foreach (var s in selected)
            {
                var copy = ShapeFactory.Duplicate(s, 5, 5);
                _shapes.Add(copy);
            }
            _requestRedraw?.Invoke();
        }

        public void SetSnapping(bool enabled, float gridSize = 10f)
        {
            _snappingEnabled = enabled;
            _snapGridSize = gridSize;
        }
    }
}