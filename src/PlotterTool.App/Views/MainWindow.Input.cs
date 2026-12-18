using PlotterTool.Core.Domain.Shapes;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PlotterTool.App.Views
{
    public partial class MainWindow
    {
        // ----------------------------- Transient input state -----------------------------
        private bool _isPanning;
        private Point _panStartPoint;

        private bool _isDraggingSelected;
        private SKPoint _dragMouseStart;
        private SKPoint _dragRectStart;

        private bool _isMarquee;
        private SKPoint _marqueeStart;
        private SKPoint _marqueeEnd;
        private HashSet<ShapeObject> _marqueeBase = new();

        private bool _isResizing;
        private int _resizeHandle = -1;
        private SKRect _resizeFrame;
        private float _resizeFrameRot;
        private SKPoint _resizeAnchor;
        private Dictionary<ShapeObject, (float X, float Y, float W, float H)> _resizeStart = new();

        private bool _isRotating;
        private bool _isDraggingGroup;
        private SKPoint _dragMouseStartGroup;
        private Dictionary<ShapeObject, SKPoint> _groupDragStart = new();

        private const float HandleScreenSize = 8f;
        private float HandleHalf => HandleScreenSize / 2f / _zoom;
        private const float RotateHandleScreenOffset = 25f;

        private float _zoom => _viewModel == null ? 1f : (float)_viewModel.Zoom;
        private float _panX => _viewModel == null ? 0f : (float)_viewModel.PanX;
        private float _panY => _viewModel == null ? 0f : (float)_viewModel.PanY;

        // ----------------------------- View helpers -----------------------------
        private SKPoint ScreenToWorld(Point p) => new(
            ((float)p.X - _panX) / _zoom,
            ((float)p.Y - _panY) / _zoom);

        private bool ShouldSnap(ShapeObject? s) => s != null;

        private float SnapValue(float val)
        {
            var step = 1f;
            return MathF.Round(val / step) * step;
        }

        private SKRect? MarqueeRect => !_isMarquee ? null : new SKRect(
            (float)Math.Min(_marqueeStart.X, _marqueeEnd.X),
            (float)Math.Min(_marqueeStart.Y, _marqueeEnd.Y),
            (float)Math.Max(_marqueeStart.X, _marqueeEnd.X),
            (float)Math.Max(_marqueeStart.Y, _marqueeEnd.Y));

        private void GetSelectionFrame(out SKRect rect, out float rotation)
        {
            if (_viewModel?.SelectedShapes.Count == 1 && _viewModel.SelectedShapes[0] != null)
            {
                var s = _viewModel.SelectedShapes[0];
                rect = s.Bounds;
                rotation = s.Rotation;
                return;
            }
            rect = SKRect.Empty;
            var first = true;
            foreach (var s in _viewModel.SelectedShapes)
            {
                var b = s.Bounds;
                if (first) { rect = b; first = false; }
                else rect.Union(b);
            }
            rotation = 0f;
        }

        private SKPoint[] GetHandlePoints(SKRect rect, float rotation)
        {
            var m = SKMatrix.CreateRotationDegrees(rotation, rect.MidX, rect.MidY);
            var zoom = _zoom;
            var rotOffset = RotateHandleScreenOffset / zoom;
            return new[]
            {
                m.MapPoint(rect.Left, rect.Top),
                m.MapPoint(rect.Right, rect.Top),
                m.MapPoint(rect.Right, rect.Bottom),
                m.MapPoint(rect.Left, rect.Bottom),
                new SKPoint(rect.MidX, rect.MidY),
                m.MapPoint(rect.MidX, rect.Top),
                m.MapPoint(rect.Right, rect.MidY),
                m.MapPoint(rect.MidX, rect.Bottom),
                m.MapPoint(rect.Left, rect.MidY),
                m.MapPoint(rect.MidX, rect.Top - rotOffset)
            };
        }

        private static int OppositeHandle(int h) => h < 4 ? (h + 2) % 4 : 5 + (h - 5 + 2) % 4;

        private int HitTestHandle(float x, float y)
        {
            if (_viewModel?.SelectedShapes.Count == 0 || _isMarquee) return -1;
            GetSelectionFrame(out var rect, out var rot);
            var pts = GetHandlePoints(rect, rot);
            var h = HandleHalf;
            var multi = _viewModel.SelectedShapes.Count > 1;
            for (int i = 0; i < pts.Length; i++)
            {
                if (multi && i == 9) continue;
                if (Math.Abs(x - pts[i].X) <= h && Math.Abs(y - pts[i].Y) <= h)
                    return i;
            }
            return -1;
        }

        private void Select(ShapeObject? r)
        {
            if (_viewModel == null) return;
            foreach (var s in _viewModel.Shapes) s.IsSelected = false;
            _viewModel.SelectedShapes.Clear();
            if (r != null)
            {
                _viewModel.SelectedShapes.Add(r);
                r.IsSelected = true;
            }
            RequestRedraw();
        }

        private void ToggleSelection(ShapeObject s)
        {
            if (_viewModel == null) return;
            if (_viewModel.SelectedShapes.Remove(s))
            {
                s.IsSelected = false;
            }
            else
            {
                _viewModel.SelectedShapes.Add(s);
                s.IsSelected = true;
            }
            RequestRedraw();
        }

        private void StartMarquee(float x, float y, bool additive)
        {
            _isMarquee = true;
            _marqueeStart = _marqueeEnd = new SKPoint(x, y);
            _marqueeBase = additive ? new HashSet<ShapeObject>(_viewModel?.SelectedShapes ?? Enumerable.Empty<ShapeObject>()) : new HashSet<ShapeObject>();
            if (!additive) Select(null);
            ShapeObjectLayer.CaptureMouse();
        }

        private void UpdateMarqueeSelection()
        {
            if (MarqueeRect is not SKRect rect) return;
            if (_viewModel == null) return;
            _viewModel.SelectedShapes.Clear();
            foreach (var s in _marqueeBase) { _viewModel.SelectedShapes.Add(s); s.IsSelected = true; }
            foreach (var s in _viewModel.Shapes)
                if (rect.IntersectsWith(s.Bounds)) { _viewModel.SelectedShapes.Add(s); s.IsSelected = true; }
            RequestRedraw();
        }

        private void BeginGroupDrag(float x, float y)
        {
            _isDraggingGroup = true;
            _dragMouseStartGroup = new SKPoint(x, y);
            _groupDragStart = new Dictionary<ShapeObject, SKPoint>();
            if (_viewModel != null)
                foreach (var s in _viewModel.SelectedShapes)
                    _groupDragStart[s] = new SKPoint(s.X, s.Y);
            ShapeObjectLayer.CaptureMouse();
        }

        // ----------------------------- Mouse handlers -----------------------------
        private void ShapeObjectLayer_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_viewModel == null || e.ChangedButton != MouseButton.Left) return;

            var pos = e.GetPosition(ShapeObjectLayer);
            var world = ScreenToWorld(pos);

            if (_viewModel.SelectedShapes.Count > 0)
            {
                var handle = HitTestHandle(world.X, world.Y);
                var multi = _viewModel.SelectedShapes.Count > 1;

                if (handle == 4)
                {
                    if (multi)
                        BeginGroupDrag(world.X, world.Y);
                    else
                    {
                        _isDraggingSelected = true;
                        _dragMouseStart = world;
                        _dragRectStart = new SKPoint(_viewModel.SelectedShapes[0].X, _viewModel.SelectedShapes[0].Y);
                        ShapeObjectLayer.CaptureMouse();
                    }
                    return;
                }

                if (handle == 9)
                {
                    _isRotating = true;
                    ShapeObjectLayer.CaptureMouse();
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
                    _resizeStart = new Dictionary<ShapeObject, (float, float, float, float)>();
                    foreach (var s in _viewModel.SelectedShapes)
                        _resizeStart[s] = (s.X, s.Y, s.Width, s.Height);
                    ShapeObjectLayer.CaptureMouse();
                    return;
                }
            }

            var hits = new List<ShapeObject>();
            for (int i = _viewModel.Shapes.Count - 1; i >= 0; i--)
                if (_viewModel.Shapes[i].ContainsPoint(world))
                    hits.Add(_viewModel.Shapes[i]);

            var additive = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ||
                           Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

            if (additive)
            {
                if (hits.Count > 0) ToggleSelection(hits[0]);
                else StartMarquee(world.X, world.Y, additive: true);
                return;
            }

            if (hits.Count > 0)
            {
                if (_viewModel.SelectedShapes.Count > 1 && hits.Any(_viewModel.SelectedShapes.Contains))
                {
                    BeginGroupDrag(world.X, world.Y);
                    return;
                }
                Select(hits[0]);
                return;
            }

            StartMarquee(world.X, world.Y, additive: false);
        }

        private void ShapeObjectLayer_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Right) return;
            _isPanning = true;
            _panStartPoint = e.GetPosition(ShapeObjectLayer);
            ShapeObjectLayer.CaptureMouse();
        }

        private void ShapeObjectLayer_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Right) return;
            _isPanning = false;
            ShapeObjectLayer.ReleaseMouseCapture();
            RequestRedraw();
        }

        private void ShapeObjectLayer_MouseMove(object sender, MouseEventArgs e)
        {
            if (_viewModel == null) return;

            // Marquee
            if (_isMarquee)
            {
                var p = e.GetPosition(ShapeObjectLayer);
                _marqueeEnd = ScreenToWorld(p);
                UpdateMarqueeSelection();
                RequestRedraw();
                return;
            }

            // Group drag
            if (_isDraggingGroup)
            {
                var p = e.GetPosition(ShapeObjectLayer);
                var w = ScreenToWorld(p);
                var dx = w.X - _dragMouseStartGroup.X;
                var dy = w.Y - _dragMouseStartGroup.Y;
                foreach (var (s, start) in _groupDragStart)
                {
                    s.X = start.X + dx;
                    s.Y = start.Y + dy;
                    if (ShouldSnap(s)) { s.X = SnapValue(s.X); s.Y = SnapValue(s.Y); }
                }
                RequestRedraw();
                return;
            }

            // Rotate
            if (_isRotating && _viewModel.SelectedShapes.Count > 0)
            {
                var p = e.GetPosition(ShapeObjectLayer);
                var w = ScreenToWorld(p);
                var s = _viewModel.SelectedShapes[0];
                var c = s.Center;
                var deg = Math.Atan2(w.Y - c.Y, w.X - c.X) * 180.0 / Math.PI + 90.0;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    deg = Math.Round(deg / 15.0) * 15.0;
                deg = ((deg + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
                s.Rotation = ShouldSnap(s) ? MathF.Round((float)deg) : (float)deg;
                RequestRedraw();
                return;
            }

            // Cursor hover when idle
            if (!_isDraggingSelected && !_isResizing && !_isRotating && !_isMarquee && !_isDraggingGroup && !_isPanning)
            {
                var p = e.GetPosition(ShapeObjectLayer);
                var w = ScreenToWorld(p);
                UpdateCursor(w.X, w.Y);
            }

            // Resize
            if (_isResizing && _viewModel.SelectedShapes.Count > 0)
            {
                var p = e.GetPosition(ShapeObjectLayer);
                var w = ScreenToWorld(p);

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

                var dx = w.X - anchor.X;
                var dy = w.Y - anchor.Y;
                var lx = dx * cos + dy * sin;
                var ly = -dx * sin + dy * cos;

                var isCorner = _resizeHandle < 4;
                var moveW = isCorner || _resizeHandle == 6 || _resizeHandle == 8;
                var moveH = isCorner || _resizeHandle == 5 || _resizeHandle == 7;

                var mult = symmetric ? 2f : 1f;
                var nw = moveW ? Math.Max(minSize, Math.Abs(lx) * mult) : fw;
                var nh = moveH ? Math.Max(minSize, Math.Abs(ly) * mult) : fh;

                if (keepAspect)
                {
                    var s = moveW && moveH ? Math.Max(nw / fw, nh / fh)
                            : moveW ? nw / fw
                            : nh / fh;
                    nw = fw * s;
                    nh = fh * s;
                }

                var lcx = !symmetric && moveW ? (lx >= 0 ? 1 : -1) * nw / 2f : 0f;
                var lcy = !symmetric && moveH ? (ly >= 0 ? 1 : -1) * nh / 2f : 0f;

                var cx = anchor.X + lcx * cos - lcy * sin;
                var cy = anchor.Y + lcx * sin + lcy * cos;

                if (_viewModel.SelectedShapes.Count == 1)
                {
                    var s = _viewModel.SelectedShapes[0];
                    s.Width = nw;
                    s.Height = nh;
                    s.X = cx - nw / 2f;
                    s.Y = cy - nh / 2f;
                }
                else
                {
                    float sx = nw / fw, sy = nh / fh;
                    float newLeft = cx - nw / 2f, newTop = cy - nh / 2f;
                    foreach (var (s, st) in _resizeStart)
                    {
                        float ow = st.W, oh = st.H;
                        var u = (st.X + ow / 2f - f.Left) / fw;
                        var v = (st.Y + oh / 2f - f.Top) / fh;
                        var ncx = newLeft + u * nw;
                        var ncy = newTop + v * nh;
                        var r = ((s.Rotation % 180f) + 180f) % 180f;
                        float nw2, nh2;
                        if (r < 1f || r > 179f) { nw2 = ow * sx; nh2 = oh * sy; }
                        else if (Math.Abs(r - 90f) < 1f) { nw2 = oh * sx; nh2 = ow * sy; }
                        else { var k = MathF.Sqrt(sx * sy); nw2 = ow * k; nh2 = oh * k; }
                        s.Width = nw2;
                        s.Height = nh2;
                        s.X = ncx - nw2 / 2f;
                        s.Y = ncy - nh2 / 2f;
                    }
                }
                RequestRedraw();
                return;
            }

            // Drag selected
            if (_isDraggingSelected && _viewModel.SelectedShapes.Count > 0)
            {
                var p = e.GetPosition(ShapeObjectLayer);
                var w = ScreenToWorld(p);
                var s = _viewModel.SelectedShapes[0];
                s.X = _dragRectStart.X + (w.X - _dragMouseStart.X);
                s.Y = _dragRectStart.Y + (w.Y - _dragMouseStart.Y);
                if (ShouldSnap(s)) { s.X = SnapValue(s.X); s.Y = SnapValue(s.Y); }
                RequestRedraw();
                return;
            }

            // Pan (right drag)
            if (_isPanning)
            {
                var current = e.GetPosition(ShapeObjectLayer);
                _viewModel.PanX += (float)(current.X - _panStartPoint.X);
                _viewModel.PanY += (float)(current.Y - _panStartPoint.Y);
                _panStartPoint = current;
                RequestRedraw();
                return;
            }
        }

        private void ShapeObjectLayer_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_isMarquee)
            {
                _isMarquee = false;
                ShapeObjectLayer.ReleaseMouseCapture();
                RequestRedraw();
                return;
            }
            if (_isDraggingGroup)
            {
                _isDraggingGroup = false;
                ShapeObjectLayer.ReleaseMouseCapture();
                RequestRedraw();
                return;
            }
            if (_isRotating)
            {
                _isRotating = false;
                ShapeObjectLayer.ReleaseMouseCapture();
                return;
            }
            if (_isResizing)
            {
                _isResizing = false;
                _resizeHandle = -1;
                ShapeObjectLayer.ReleaseMouseCapture();
                return;
            }
            if (!_isDraggingSelected || _viewModel?.SelectedShapes.Count == 0) return;
            var s = _viewModel.SelectedShapes[0];
            if (ShouldSnap(s)) { s.X = SnapValue(s.X); s.Y = SnapValue(s.Y); }
            _isDraggingSelected = false;
            ShapeObjectLayer.ReleaseMouseCapture();
            RequestRedraw();
        }

        private void ShapeObjectLayer_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (_viewModel == null) return;
            var pos = e.GetPosition(ShapeObjectLayer);
            var mouse = new SKPoint((float)pos.X, (float)pos.Y);
            var oldZoom = _zoom;
            var factor = e.Delta > 0 ? 1.1f : (1f / 1.1f);
            var newZoom = oldZoom * factor;
            var pan = new SKPoint(_panX, _panY);
            var world = new SKPoint((mouse.X - pan.X) / oldZoom, (mouse.Y - pan.Y) / oldZoom);
            _viewModel.PanX = mouse.X - world.X * newZoom;
            _viewModel.PanY = mouse.Y - world.Y * newZoom;
            _viewModel.Zoom = newZoom;
            RequestRedraw();
        }

        private void UpdateCursor(float x, float y)
        {
            if (_viewModel == null) return;
            var handle = HitTestHandle(x, y);
            if (handle == 9) { ShapeObjectLayer.Cursor = Cursors.Hand; return; }
            if (handle == 4) { ShapeObjectLayer.Cursor = Cursors.SizeAll; return; }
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
                ShapeObjectLayer.Cursor =
                    angle < 22.5f || angle >= 157.5f ? Cursors.SizeWE :
                    angle < 67.5f ? Cursors.SizeNWSE :
                    angle < 112.5f ? Cursors.SizeNS :
                    Cursors.SizeNESW;
                return;
            }
            ShapeObjectLayer.Cursor = Cursors.Arrow;
        }
    }
}
