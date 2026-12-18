using PlotterTool.Core.Domain.Shapes;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace PlotterTool.UI.Input
{
    /// <summary>
    /// Hanterar mus- och tangentbordsinteraktion för arbetsytan.
    /// Stödjer val, förflyttning, skalning, rotation, gruppdrag, markering och panorering.
    /// </summary>
    public class InputHandler
    {
        // --- Konstanter ---
        private const float HandleScreenSize = 8f;
        private const float RotateHandleScreenOffset = 25f;
        private const float HitInflation = 5f;

        // --- Data ---
        private readonly IList<ShapeObject> _shapes;
        private readonly Func<Point, SKPoint> _screenToWorld;
        private readonly Action? _requestRedraw;

        // --- Interaktionsstate ---
        private Point _lastMousePos;
        private SKPoint _lastWorldPos;
        private ShapeObject? _hoveredShape;
        private ShapeObject? _primarySelected; // "selected" i gamla koden

        private bool _isPanning;
        private bool _isDraggingSelected;
        private bool _isResizing;
        private bool _isRotating;
        private bool _isMarquee;
        private bool _isDraggingGroup;

        private SKPoint _dragMouseStart;
        private SKPoint _dragRectStart;
        private Point _selectionStart;
        private SKPoint _marqueeStart, _marqueeEnd;
        private HashSet<ShapeObject> _marqueeBase = new();

        private int _resizeHandle = -1;
        private SKRect _resizeFrame;
        private float _resizeFrameRot;
        private SKPoint _resizeAnchor;
        private Dictionary<ShapeObject, (float X, float Y, float W, float H)> _resizeStart = new();
        private Dictionary<ShapeObject, SKPoint> _groupDragStart = new();

        private readonly HashSet<ShapeObject> _selectedSet = new();
        private readonly List<ShapeObject> _selectionHistory = new();
        private readonly List<ShapeObject> _selectionOrder = new();

        private bool _snappingEnabled = true;
        private float _snapGridSize = 10f;

        // --- Events ---
        public event Action<ShapeObject?>? HoverChanged;
        public event Action<ShapeObject?>? SelectionChanged;
        public event Action<List<ShapeObject>>? MultiSelectionChanged;
        public event Action<double, double>? ViewChanged; // panX, panY
        public event Action<double, Point>? ZoomChanged; // zoomfaktor, musposition på skärm
        public event Action? CommitRequested; // Spara till undo-stack
        public event Action<Cursor?>? CursorChanged;

        // --- Publika properties ---
        public IReadOnlySet<ShapeObject> SelectedSet => _selectedSet;
        public ShapeObject? PrimarySelected => _primarySelected;
        public SKRect? MarqueeRect => _isMarquee
            ? new SKRect(
                MathF.Min(_marqueeStart.X, _marqueeEnd.X),
                MathF.Min(_marqueeStart.Y, _marqueeEnd.Y),
                MathF.Max(_marqueeStart.X, _marqueeEnd.X),
                MathF.Max(_marqueeStart.Y, _marqueeEnd.Y))
            : null;

        public InputHandler(IList<ShapeObject>? shapes = null, Func<Point, SKPoint>? screenToWorld = null, Action? requestRedraw = null)
        {
            _shapes = shapes ?? new List<ShapeObject>();
            _screenToWorld = screenToWorld ?? (_ => new SKPoint(0, 0));
            _requestRedraw = requestRedraw;
        }

        // ========================================================================
        // Mus-händelser
        // ========================================================================

        public void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            var element = sender as IInputElement;
            var pos = e.GetPosition(element);
            _lastMousePos = pos;
            _lastWorldPos = _screenToWorld(pos);

            var worldPos = _lastWorldPos;

            if (e.ChangedButton == MouseButton.Left)
            {
                // Kollar först om vi klickar på ett handtag (resize/rotate)
                if (_selectedSet.Count > 0 && !_isMarquee)
                {
                    var handle = HitTestHandle(worldPos);
                    if (handle == 4)
                    {
                        // Flytta vald/-a former
                        if (_selectedSet.Count > 1)
                        {
                            BeginGroupDrag(worldPos);
                        }
                        else
                        {
                            _isDraggingSelected = true;
                            _dragMouseStart = worldPos;
                            _dragRectStart = new SKPoint(_primarySelected!.X, _primarySelected!.Y);
                            (element as UIElement)?.CaptureMouse();
                        }
                        return;
                    }

                    if (handle == 9)
                    {
                        _isRotating = true;
                        (element as UIElement)?.CaptureMouse();
                        return;
                    }

                    if (handle >= 0)
                    {
                        GetSelectionFrame(out var rect, out var rot);
                        _isResizing = true;
                        _resizeHandle = handle;
                        _resizeFrame = rect;
                        _resizeFrameRot = rot;
                        _resizeAnchor = GetHandlePoints(rect, rot)[OppositeHandle(handle)];
                        _resizeStart = _selectedSet.ToDictionary(
                            s => s,
                            s => (s.X, s.Y, s.Width, s.Height));
                        (element as UIElement)?.CaptureMouse();
                        return;
                    }
                }

                var hits = new List<ShapeObject>();
                for (int i = _shapes.Count - 1; i >= 0; i--)
                    if (_shapes[i].ContainsPoint(worldPos))
                        hits.Add(_shapes[i]);

                var additive = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ||
                               Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

                if (additive)
                {
                    if (hits.Count > 0)
                        ToggleSelection(hits[0]);
                    else
                        StartMarquee(worldPos, additive: true);
                    _requestRedraw?.Invoke();
                    return;
                }

                if (hits.Count > 0)
                {
                    if (_selectedSet.Count > 1 && hits.Any(_selectedSet.Contains))
                    {
                        BeginGroupDrag(worldPos);
                        _requestRedraw?.Invoke();
                        return;
                    }

                    var current = _primarySelected != null ? hits.IndexOf(_primarySelected) : -1;
                    Select(current >= 0 ? hits[(current + 1) % hits.Count] : hits[0]);
                    _requestRedraw?.Invoke();
                    return;
                }

                StartMarquee(worldPos, additive: false);
            }
            else if (e.ChangedButton == MouseButton.Right)
            {
                _isPanning = true;
                _dragMouseStart = new SKPoint((float)pos.X, (float)pos.Y);
                (element as UIElement)?.CaptureMouse();
            }

            _requestRedraw?.Invoke();
            UpdateCursor(worldPos);
        }

        public void OnMouseMove(object sender, MouseEventArgs e)
        {
            var element = sender as IInputElement;
            var pos = e.GetPosition(element);
            var worldPos = _screenToWorld(pos);

            // Uppdatera hover om inget pågår
            if (!_isDraggingSelected && !_isResizing && !_isRotating && !_isMarquee && !_isDraggingGroup && !_isPanning)
            {
                var hit = HitTest(worldPos);
                if (hit != _hoveredShape)
                {
                    if (_hoveredShape != null) _hoveredShape.IsHovered = false;
                    _hoveredShape = hit;
                    if (_hoveredShape != null) _hoveredShape.IsHovered = true;
                    HoverChanged?.Invoke(_hoveredShape);
                }
                UpdateCursor(worldPos);
            }

            if (e.LeftButton == MouseButtonState.Pressed)
            {
                if (_isMarquee)
                {
                    _marqueeEnd = worldPos;
                    UpdateMarqueeSelection();
                    _requestRedraw?.Invoke();
                    return;
                }

                if (_isDraggingGroup)
                {
                    var dx = worldPos.X - _dragMouseStart.X;
                    var dy = worldPos.Y - _dragMouseStart.Y;

                    foreach (var (s, start) in _groupDragStart)
                    {
                        s.X = start.X + dx;
                        s.Y = start.Y + dy;
                        if (_snappingEnabled)
                        {
                            s.X = SnapValue(s.X);
                            s.Y = SnapValue(s.Y);
                        }
                    }
                    _requestRedraw?.Invoke();
                    return;
                }

                if (_isRotating && _primarySelected != null)
                {
                    var mx = worldPos.X;
                    var my = worldPos.Y;
                    var c = _primarySelected.Center;

                    var deg = Math.Atan2(my - c.Y, mx - c.X) * 180.0 / Math.PI + 90.0;

                    if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                        deg = Math.Round(deg / 15.0) * 15.0;

                    deg = ((deg + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;

                    _primarySelected.Rotation = _snappingEnabled
                        ? MathF.Round((float)deg)
                        : (float)deg;

                    _requestRedraw?.Invoke();
                    return;
                }

                if (_isResizing && _selectedSet.Count > 0)
                {
                    var mx = worldPos.X;
                    var my = worldPos.Y;

                    if (_selectedSet.All(s => _snappingEnabled))
                    {
                        mx = SnapValue(mx);
                        my = SnapValue(my);
                    }

                    var keepAspect = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
                    var symmetric = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

                    const float minSize = 0.01f;
                    var f = _resizeFrame;
                    var fw = Math.Max(f.Width, 0.0001f);
                    var fh = Math.Max(f.Height, 0.0001f);

                    var anchor = symmetric ? new SKPoint(f.MidX, f.MidY) : _resizeAnchor;

                    var rad = _resizeFrameRot * Math.PI / 180.0;
                    var cos = (float)Math.Cos(rad);
                    var sin = (float)Math.Sin(rad);

                    var dx = mx - anchor.X;
                    var dy = my - anchor.Y;
                    var lx = dx * cos + dy * sin;
                    var ly = -dx * sin + dy * cos;

                    var isCorner = _resizeHandle < 4;
                    var moveW = isCorner || _resizeHandle == 6 || _resizeHandle == 8;
                    var moveH = isCorner || _resizeHandle == 5 || _resizeHandle == 7;

                    var mult = symmetric ? 2f : 1f;
                    var w = moveW ? Math.Max(minSize, Math.Abs(lx) * mult) : fw;
                    var h = moveH ? Math.Max(minSize, Math.Abs(ly) * mult) : fh;

                    if (keepAspect)
                    {
                        var s = moveW && moveH ? Math.Max(w / fw, h / fh)
                                : moveW ? w / fw
                                : h / fh;
                        w = fw * s;
                        h = fh * s;
                    }

                    var lcx = !symmetric && moveW ? (lx >= 0 ? 1 : -1) * w / 2f : 0f;
                    var lcy = !symmetric && moveH ? (ly >= 0 ? 1 : -1) * h / 2f : 0f;

                    var cx = anchor.X + lcx * cos - lcy * sin;
                    var cy = anchor.Y + lcx * sin + lcy * cos;

                    if (_selectedSet.Count == 1)
                    {
                        var s = _primarySelected!;
                        s.Width = w;
                        s.Height = h;
                        s.X = cx - w / 2f;
                        s.Y = cy - h / 2f;
                    }
                    else
                    {
                        float sx = w / fw, sy = h / fh;
                        float newLeft = cx - w / 2f, newTop = cy - h / 2f;

                        foreach (var (s, st) in _resizeStart)
                        {
                            float ow = st.W, oh = st.H;

                            var u = (st.X + ow / 2f - f.Left) / fw;
                            var v = (st.Y + oh / 2f - f.Top) / fh;
                            var ncx = newLeft + u * w;
                            var ncy = newTop + v * h;

                            var r = ((s.Rotation % 180f) + 180f) % 180f;
                            float nw, nh;

                            if (r < 1f || r > 179f) { nw = ow * sx; nh = oh * sy; }
                            else if (Math.Abs(r - 90f) < 1f) { nw = ow * sy; nh = oh * sx; }
                            else { var k = MathF.Sqrt(sx * sy); nw = ow * k; nh = oh * k; }

                            s.Width = nw;
                            s.Height = nh;
                            s.X = ncx - nw / 2f;
                            s.Y = ncy - nh / 2f;
                        }
                    }

                    _requestRedraw?.Invoke();
                    return;
                }

                if (_isDraggingSelected && _primarySelected != null)
                {
                    _primarySelected.X = _dragRectStart.X + (worldPos.X - _dragMouseStart.X);
                    _primarySelected.Y = _dragRectStart.Y + (worldPos.Y - _dragMouseStart.Y);

                    if (_snappingEnabled)
                    {
                        _primarySelected.X = SnapValue(_primarySelected.X);
                        _primarySelected.Y = SnapValue(_primarySelected.Y);
                    }

                    // Flytta övriga valda med samma offset
                    var dx = worldPos.X - _dragMouseStart.X;
                    var dy = worldPos.Y - _dragMouseStart.Y;
                    foreach (var s in _shapes)
                    {
                        if (s.IsSelected && s != _primarySelected)
                        {
                            s.X += dx;
                            s.Y += dy;
                            if (_snappingEnabled)
                            {
                                s.X = SnapValue(s.X);
                                s.Y = SnapValue(s.Y);
                            }
                        }
                    }

                    _dragMouseStart = worldPos;
                    _dragRectStart = new SKPoint(_primarySelected.X, _primarySelected.Y);
                    _requestRedraw?.Invoke();
                    return;
                }

                if (_isPanning)
                {
                    var current = pos;
                    var dx = (float)(current.X - _lastMousePos.X);
                    var dy = (float)(current.Y - _lastMousePos.Y);
                    ViewChanged?.Invoke(dx, dy);
                    _lastMousePos = current;
                    return;
                }

                // Uppdatera cursor vid hover över handtag
                UpdateCursor(worldPos);
            }

            _lastMousePos = pos;
            _lastWorldPos = worldPos;
        }

        public void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            var element = sender as IInputElement;

            if (e.ChangedButton == MouseButton.Left)
            {
                if (_isMarquee)
                {
                    _isMarquee = false;
                    (element as UIElement)?.ReleaseMouseCapture();
                    _requestRedraw?.Invoke();
                    CommitRequested?.Invoke();
                    return;
                }

                if (_isDraggingGroup)
                {
                    _isDraggingGroup = false;
                    (element as UIElement)?.ReleaseMouseCapture();
                    CommitRequested?.Invoke();
                    return;
                }

                if (_isRotating)
                {
                    _isRotating = false;
                    (element as UIElement)?.ReleaseMouseCapture();
                    CommitRequested?.Invoke();
                    return;
                }

                if (_isResizing)
                {
                    _isResizing = false;
                    _resizeHandle = -1;
                    (element as UIElement)?.ReleaseMouseCapture();
                    CommitRequested?.Invoke();
                    return;
                }

                if (_isDraggingSelected && _primarySelected != null)
                {
                    if (_snappingEnabled)
                    {
                        _primarySelected.X = SnapValue(_primarySelected.X);
                        _primarySelected.Y = SnapValue(_primarySelected.Y);
                    }
                    _isDraggingSelected = false;
                    (element as UIElement)?.ReleaseMouseCapture();
                    CommitRequested?.Invoke();
                }
            }
            else if (e.ChangedButton == MouseButton.Right)
            {
                _isPanning = false;
                (element as UIElement)?.ReleaseMouseCapture();
            }

            _requestRedraw?.Invoke();
        }

        public void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            var element = sender as IInputElement;
            var pos = e.GetPosition(element);

            double zoomFactor = e.Delta > 0 ? 1.1 : 1 / 1.1;
            ZoomChanged?.Invoke(zoomFactor, pos);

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
                case Key.A when Keyboard.Modifiers.HasFlag(ModifierKeys.Control):
                    SelectAll();
                    break;
                case Key.Escape:
                    ClearSelection();
                    break;
            }
        }

        // ========================================================================
        // Selektion
        // ========================================================================

        private void Select(ShapeObject? shape)
        {
            _selectedSet.Clear();
            _primarySelected = null;

            if (shape != null)
            {
                _selectedSet.Add(shape);
                _primarySelected = shape;
                _selectionHistory.Remove(shape);
                _selectionHistory.Add(shape);
            }

            SelectionChanged?.Invoke(_primarySelected);
            _requestRedraw?.Invoke();
        }

        private void ToggleSelection(ShapeObject shape)
        {
            if (_selectedSet.Remove(shape))
            {
                if (_primarySelected == shape)
                    _primarySelected = _selectionHistory.LastOrDefault(_selectedSet.Contains);
            }
            else
            {
                _selectedSet.Add(shape);
                _primarySelected = shape;
                _selectionHistory.Remove(shape);
                _selectionHistory.Add(shape);
            }

            SelectionChanged?.Invoke(_primarySelected);
            _requestRedraw?.Invoke();
        }

        private void SelectMany(IEnumerable<ShapeObject> items)
        {
            _selectedSet.Clear();
            _primarySelected = null;

            foreach (var s in items)
            {
                _selectedSet.Add(s);
                _primarySelected = s;
                _selectionHistory.Remove(s);
                _selectionHistory.Add(s);
            }

            if (_selectedSet.Count > 1)
                MultiSelectionChanged?.Invoke(new List<ShapeObject>(_selectedSet));
            else
                SelectionChanged?.Invoke(_primarySelected);

            _requestRedraw?.Invoke();
        }

        private void ClearSelection()
        {
            _selectedSet.Clear();
            _primarySelected = null;
            SelectionChanged?.Invoke(null);
            _requestRedraw?.Invoke();
        }

        private void SelectAll()
        {
            _selectedSet.Clear();
            foreach (var s in _shapes)
            {
                _selectedSet.Add(s);
                _selectionHistory.Remove(s);
                _selectionHistory.Add(s);
            }
            _primarySelected = _selectedSet.FirstOrDefault();
            MultiSelectionChanged?.Invoke(new List<ShapeObject>(_selectedSet));
            _requestRedraw?.Invoke();
        }

        private void DeleteSelected()
        {
            var toRemove = _shapes.Where(s => _selectedSet.Contains(s)).ToList();
            foreach (var s in toRemove)
                _shapes.Remove(s);
            _selectedSet.Clear();
            _primarySelected = null;
            SelectionChanged?.Invoke(null);
            _requestRedraw?.Invoke();
            CommitRequested?.Invoke();
        }

        private void CopySelected()
        {
            var selected = _shapes.Where(s => _selectedSet.Contains(s)).ToList();
            foreach (var s in selected)
            {
                var copy = ShapeFactory.Duplicate(s, 5, 5);
                _shapes.Add(copy);
            }
            _requestRedraw?.Invoke();
            CommitRequested?.Invoke();
        }

        // ========================================================================
        // Markering (marquee)
        // ========================================================================

        private void StartMarquee(SKPoint start, bool additive)
        {
            _isMarquee = true;
            _marqueeStart = _marqueeEnd = start;
            _marqueeBase = additive ? new HashSet<ShapeObject>(_selectedSet) : new HashSet<ShapeObject>();

            if (!additive) Select(null);
        }

        private void UpdateMarqueeSelection()
        {
            if (MarqueeRect is not SKRect rect) return;

            _selectedSet.Clear();
            foreach (var s in _marqueeBase) _selectedSet.Add(s);

            foreach (var s in _shapes)
                if (rect.IntersectsWith(GetBounds(s)))
                    _selectedSet.Add(s);

            _primarySelected = _selectedSet.Count == 0
                ? null
                : _selectionHistory.LastOrDefault(_selectedSet.Contains) ?? _selectedSet.First();

            if (_selectedSet.Count > 1)
                MultiSelectionChanged?.Invoke(new List<ShapeObject>(_selectedSet));
            else
                SelectionChanged?.Invoke(_primarySelected);
        }

        // ========================================================================
        // Gruppdrag
        // ========================================================================

        private void BeginGroupDrag(SKPoint start)
        {
            _isDraggingGroup = true;
            _dragMouseStart = start;
            _groupDragStart = _selectedSet.ToDictionary(s => s, s => new SKPoint(s.X, s.Y));
        }

        // ========================================================================
        // Resize / Rotation helpers
        // ========================================================================

        private int HitTestHandle(SKPoint p)
        {
            if (_selectedSet.Count == 0 || _isMarquee) return -1;

            GetSelectionFrame(out var rect, out var rot);
            var pts = GetHandlePoints(rect, rot);
            var h = HandleScreenSize / 1.5f; // Större träffyta

            for (int i = 0; i < pts.Length; i++)
            {
                if (_selectedSet.Count > 1 && i == 9) continue; // Ingen rotation vid multi-select

                if (Math.Abs(p.X - pts[i].X) <= h && Math.Abs(p.Y - pts[i].Y) <= h)
                    return i;
            }

            return -1;
        }

        private void GetSelectionFrame(out SKRect rect, out float rotation)
        {
            if (_selectedSet.Count == 1 && _primarySelected != null)
            {
                rect = _primarySelected.Bounds;
                rotation = _primarySelected.Rotation;
                return;
            }

            rect = SKRect.Empty;
            var first = true;

            foreach (var s in _selectedSet)
            {
                var b = GetBounds(s);
                if (first) { rect = b; first = false; }
                else rect.Union(b);
            }

            rotation = 0f;
        }

        private SKPoint[] GetHandlePoints(SKRect rect, float rotation)
        {
            var m = SKMatrix.CreateRotationDegrees(rotation, rect.MidX, rect.MidY);
            var rotOffset = RotateHandleScreenOffset;

            return new[]
            {
                m.MapPoint(rect.Left,  rect.Top),     // 0: Top-left
                m.MapPoint(rect.Right, rect.Top),     // 1: Top-right
                m.MapPoint(rect.Right, rect.Bottom),  // 2: Bottom-right
                m.MapPoint(rect.Left,  rect.Bottom),  // 3: Bottom-left
                new SKPoint(rect.MidX, rect.MidY),    // 4: Center (move)
                m.MapPoint(rect.MidX,  rect.Top),     // 5: Top edge
                m.MapPoint(rect.Right, rect.MidY),    // 6: Right edge
                m.MapPoint(rect.MidX,  rect.Bottom),  // 7: Bottom edge
                m.MapPoint(rect.Left,  rect.MidY),    // 8: Left edge
                m.MapPoint(rect.MidX,  rect.Top - rotOffset) // 9: Rotate handle
            };
        }

        private static int OppositeHandle(int h) => h < 4 ? (h + 2) % 4 : 5 + (h - 5 + 2) % 4;

        private static SKRect GetBounds(ShapeObject s)
        {
            var hw = s.Width / 2f;
            var hh = s.Height / 2f;
            var c = s.Center;

            var rad = s.Rotation * Math.PI / 180.0;
            float cos = (float)Math.Cos(rad), sin = (float)Math.Sin(rad);

            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;

            foreach (var (lx, ly) in new[] { (-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh) })
            {
                var px = c.X + lx * cos - ly * sin;
                var py = c.Y + lx * sin + ly * cos;
                minX = Math.Min(minX, px); maxX = Math.Max(maxX, px);
                minY = Math.Min(minY, py); maxY = Math.Max(maxY, py);
            }

            return new SKRect(minX, minY, maxX, maxY);
        }

        // ========================================================================
        // Hjälpmetoder
        // ========================================================================

        private ShapeObject? HitTest(SKPoint worldPos)
        {
            for (int i = _shapes.Count - 1; i >= 0; i--)
            {
                if (_shapes[i].ContainsPoint(worldPos))
                    return _shapes[i];
            }
            return null;
        }

        private float SnapValue(float v) => MathF.Round(v / _snapGridSize) * _snapGridSize;

        private void UpdateCursor(SKPoint worldPos)
        {
            if (_selectedSet.Count > 0 && !_isMarquee)
            {
                var handle = HitTestHandle(worldPos);

                if (handle == 9)
                {
                    CursorChanged?.Invoke(Cursors.Hand);
                    return;
                }

                if (handle == 4)
                {
                    CursorChanged?.Invoke(Cursors.SizeAll);
                    return;
                }

                if (handle >= 0)
                {
                    var baseAngle = handle switch
                    {
                        0 or 2 => 45f,
                        1 or 3 => 135f,
                        5 or 7 => 90f,
                        _ => 0f
                    };

                    GetSelectionFrame(out _, out var frameRot);
                    var angle = ((baseAngle + frameRot) % 180f + 180f) % 180f;

                    CursorChanged?.Invoke(angle < 22.5f || angle >= 157.5f ? Cursors.SizeWE :
                                         angle < 67.5f ? Cursors.SizeNWSE :
                                         angle < 112.5f ? Cursors.SizeNS :
                                         Cursors.SizeNESW);
                    return;
                }
            }

            CursorChanged?.Invoke(Cursors.Arrow);
        }

        public void SetSnapping(bool enabled, float gridSize = 10f)
        {
            _snappingEnabled = enabled;
            _snapGridSize = gridSize;
        }

        public void ClearAll()
        {
            _selectedSet.Clear();
            _primarySelected = null;
            _selectionHistory.Clear();
            SelectionChanged?.Invoke(null);
            _requestRedraw?.Invoke();
        }
    }
}