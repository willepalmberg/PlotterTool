using System.Windows;
using System.Windows.Input;

namespace PlotterTool.UI.Input
{
    /// <summary>
    /// Musgester-kännare för avancerad interaktion.
    /// </summary>
    public class MouseGestures
    {
        private Point _dragStart;
        private bool _isDragging;
        private UIElement? _target;

        public event Action<Point>? DragStarted;
        public event Action<Point, Point>? DragDelta; // start, current
        public event Action<Point>? DragCompleted;
        public event Action<Point>? RightClick;

        public void Attach(UIElement element)
        {
            _target = element;
            element.MouseLeftButtonDown += OnMouseDown;
            element.MouseMove += OnMouseMove;
            element.MouseLeftButtonUp += OnMouseUp;
            element.MouseRightButtonUp += OnRightClick;
        }

        public void Detach()
        {
            if (_target == null) return;
            _target.MouseLeftButtonDown -= OnMouseDown;
            _target.MouseMove -= OnMouseMove;
            _target.MouseLeftButtonUp -= OnMouseUp;
            _target.MouseRightButtonUp -= OnRightClick;
            _target = null;
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            _dragStart = e.GetPosition(_target);
            _isDragging = true;
            _target?.CaptureMouse();
            DragStarted?.Invoke(_dragStart);
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging) return;

            var current = e.GetPosition(_target);
            DragDelta?.Invoke(_dragStart, current);
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;

            _isDragging = false;
            _target?.ReleaseMouseCapture();
            var current = e.GetPosition(_target);
            DragCompleted?.Invoke(current);
        }

        private void OnRightClick(object sender, MouseButtonEventArgs e)
        {
            var pos = e.GetPosition(_target);
            RightClick?.Invoke(pos);
        }
    }
}