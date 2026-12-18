using FluentDialogs.Enums;
using PlotterTool.Modules.Paths;
using PlotterTool.src.Modules.MainWindow;
using SkiaSharp;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MessageBoxOptions = FluentDialogs.Models.MessageBoxOptions;

namespace PlotterTool
{
    public partial class MainWindow
    {
        SKPoint pan = new SKPoint(0, 0);
        bool isDragging;
        float zoom = 1f;
        bool isDraggingSelected;
        SKPoint dragMouseStart;
        SKPoint dragRectStart;
        bool snappingEnabled = AppSettings.Current.SnapByDefault;
        bool isResizing;
        int resizeHandle = -1;
        SKPoint resizeAnchor;
        bool isRotating;
        Point startPoint;
        public readonly HashSet<ShapeObject> selectedSet = new();
        bool isMarquee;
        SKPoint marqueeStart, marqueeEnd;
        HashSet<ShapeObject> marqueeBase = new();
        bool isDraggingGroup;
        Dictionary<ShapeObject, SKPoint> groupDragStart = new();
        SKRect resizeFrame;
        float resizeFrameRot;
        Dictionary<ShapeObject, (float X, float Y, float W, float H)> resizeStart = new();
        readonly List<ShapeObject> selectionOrder = new();

        // Configurera keybindings
        static bool AdditiveKeyDown =>
            Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ||
            Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

        public readonly List<ShapeObject> selectionHistory = new List<ShapeObject>();

        public ShapeObject? selected;

        string origin = "OriginTopLeft";

        bool ShouldSnap(ShapeObject? s) => snappingEnabled && s != null;

        static int OppositeHandle(int h) => h < 4 ? (h + 2) % 4 : 5 + (h - 5 + 2) % 4;

        static float SnapValue(float val)
        {
            float step = (float)Math.Max(0.01, AppSettings.Current.SnapDistance);
            return MathF.Round(val / step) * step;
        }

        public SKRect? MarqueeRect => !isMarquee ? null : new SKRect(
            Math.Min(marqueeStart.X, marqueeEnd.X), Math.Min(marqueeStart.Y, marqueeEnd.Y),
            Math.Max(marqueeStart.X, marqueeEnd.X), Math.Max(marqueeStart.Y, marqueeEnd.Y));

        void PreviewGcodeCheckbox_Click(object sender, RoutedEventArgs e)
        {
            if (PreviewGcodeCheckbox.IsChecked == null) return;

            if ((bool)PreviewGcodeCheckbox.IsChecked)
                GcodeMode();
            else
                EditorMode();

            RequestRedraw();
        }

        // När man klickar inom byggytan kollar vi om musen klickar/håller in en handle, objekt eller själva ytan
        // Baserat på vad som klickas på ska ett objekt väljas, börja flyttas/roteras/förflyttas, mm...
        void ShapeObjectLayer_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;

            var pos = e.GetPosition(ShapeObjectLayer);
            var x = ((float)pos.X - pan.X) / zoom;
            var y = ((float)pos.Y - pan.Y) / zoom;

            // Auto-switch to editor mode when clicking on a shape in gcode mode
            if (mode == "gcode")
            {
                var hit = ShapeObjects.LastOrDefault(s => s.Contains(x, y));
                if (hit != null)
                {
                    EditorMode();
                    Keyboard.Focus(ShapeObjectLayer);
                }
                else
                {
                    return; // Clicked empty space in gcode mode - ignore
                }
            }

            if (selectedSet.Count > 0)
            {
                var handle = HitTestHandle(x, y);
                var multi = selectedSet.Count > 1;

                if (handle == 4)
                {
                    if (multi)
                    {
                        BeginGroupDrag(x, y);
                    }
                    else
                    {
                        isDraggingSelected = true;
                        dragMouseStart = new SKPoint(x, y);
                        dragRectStart = new SKPoint(selected!.X, selected.Y);
                        ShapeObjectLayer.CaptureMouse();
                    }

                    return;
                }

                if (handle == 9)
                {
                    isRotating = true;
                    ShapeObjectLayer.CaptureMouse();
                    return;
                }

                if (handle >= 0)
                {
                    GetSelectionFrame(out var rect, out var rot);

                    isResizing = true;
                    resizeHandle = handle;
                    resizeFrame = rect;
                    resizeFrameRot = rot;
                    resizeAnchor = GetHandlePoints(rect, rot)[OppositeHandle(handle)];
                    resizeStart = selectedSet.ToDictionary(s => s, s => (s.X, s.Y, s.Width, s.Height));

                    ShapeObjectLayer.CaptureMouse();
                    return;
                }
            }

            var hits = new List<ShapeObject>();

            for (int i = ShapeObjects.Count - 1; i >= 0; i--)
                if (ShapeObjects[i].Contains(x, y))
                    hits.Add(ShapeObjects[i]);

            var additive = AdditiveKeyDown;

            if (additive)
            {
                if (hits.Count > 0) ToggleSelection(hits[0]);
                else StartMarquee(x, y, additive: true);

                return;
            }

            if (hits.Count > 0)
            {
                if (selectedSet.Count > 1 && hits.Any(selectedSet.Contains))
                {
                    BeginGroupDrag(x, y);
                    return;
                }

                var current = selected != null ? hits.IndexOf(selected) : -1;
                Select(current >= 0 ? hits[(current + 1) % hits.Count] : hits[0]);
                return;
            }

            StartMarquee(x, y, additive: false);
        }

        // Börjar dra plattan
        void Workspace_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Right) return;

            isDragging = true;
            startPoint = e.GetPosition(ShapeObjectLayer);
            ShapeObjectLayer.CaptureMouse();
        }

        // Slutar dra plattan
        void Workspace_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Right) return;

            isDragging = false;

            ShapeObjectLayer.ReleaseMouseCapture();

            RequestRedraw();
        }

        // Om musen håller in på någon handle ska det skalas/roteras/förflyttas baserat på
        // vilken handle som klickats på och hur musen rör på sig.

        // hanterar även dragging för att flytta hela plattan på skärmen och markerings fältet.
        void Workspace_MouseMove(object sender, MouseEventArgs e)
        {
            var sw = Stopwatch.StartNew();
            // Skapa markeringfält
            if (isMarquee)
            {
                var p = e.GetPosition(ShapeObjectLayer);
                marqueeEnd = new SKPoint(((float)p.X - pan.X) / zoom, ((float)p.Y - pan.Y) / zoom);
                UpdateMarqueeSelection();
                RequestRedraw();
                return;
            }

            // Flytta en grupp ShapeObjects
            if (isDraggingGroup)
            {
                var p = e.GetPosition(ShapeObjectLayer);
                var dx = ((float)p.X - pan.X) / zoom - dragMouseStart.X;
                var dy = ((float)p.Y - pan.Y) / zoom - dragMouseStart.Y;

                foreach (var (s, start) in groupDragStart)
                {
                    s.X = start.X + dx;
                    s.Y = start.Y + dy;

                    if (ShouldSnap(s))
                    {
                        s.X = SnapValue(s.X);
                        s.Y = SnapValue(s.Y);
                    }
                }

                UpdatePropertiesPanel();
                RequestRedraw();
                return;
            }

            // Rotera ShapeObject
            if (isRotating && selected != null)
            {
                var p = e.GetPosition(ShapeObjectLayer);
                var mx = ((float)p.X - pan.X) / zoom;
                var my = ((float)p.Y - pan.Y) / zoom;

                var c = selected.Center;

                var deg = Math.Atan2(my - c.Y, mx - c.X) * 180.0 / Math.PI + 90.0;

                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    deg = Math.Round(deg / 15.0) * 15.0;

                deg = ((deg + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;

                selected.Rotation = ShouldSnap(selected) ? MathF.Round((float)deg) : (float)deg;

                UpdatePropertiesPanel();
                RequestRedraw();
                return;
            }

            // Uppdatera musen om inget annat händer
            if (!isDragging && !isDraggingSelected && !isResizing && !isRotating && !isMarquee && !isDraggingGroup)
            {
                var hp = e.GetPosition(ShapeObjectLayer);

                UpdateCursor(
                    ((float)hp.X - pan.X) / zoom,
                    ((float)hp.Y - pan.Y) / zoom);
            }

            // Skala fera ShapeObjects samtidigt
            if (isResizing && selectedSet.Count > 0)
            {
                var p = e.GetPosition(ShapeObjectLayer);
                var mx = ((float)p.X - pan.X) / zoom;
                var my = ((float)p.Y - pan.Y) / zoom;

                if (selectedSet.All(ShouldSnap))
                {
                    mx = SnapValue(mx);
                    my = SnapValue(my);
                }

                var keepAspect = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || LockAspectToggle?.IsChecked == true;
                var symmetric = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

                const float minSize = 0.01f;
                var f = resizeFrame;
                var fw = Math.Max(f.Width, 0.0001f);
                var fh = Math.Max(f.Height, 0.0001f);

                var anchor = symmetric ? new SKPoint(f.MidX, f.MidY) : resizeAnchor;

                var rad = resizeFrameRot * Math.PI / 180.0;
                var cos = (float)Math.Cos(rad);
                var sin = (float)Math.Sin(rad);

                var dx = mx - anchor.X;
                var dy = my - anchor.Y;
                var lx = dx * cos + dy * sin;
                var ly = -dx * sin + dy * cos;

                var isCorner = resizeHandle < 4;
                var moveW = isCorner || resizeHandle == 6 || resizeHandle == 8;
                var moveH = isCorner || resizeHandle == 5 || resizeHandle == 7;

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

                if (selectedSet.Count == 1)
                {
                    var s = selected!;
                    s.Width = w / s.Scale;
                    s.Height = h / s.Scale;
                    s.X = cx - w / 2f;
                    s.Y = cy - h / 2f;
                }
                else
                {
                    float sx = w / fw, sy = h / fh;
                    float newLeft = cx - w / 2f, newTop = cy - h / 2f;

                    foreach (var (s, st) in resizeStart)
                    {
                        float ow = st.W * s.Scale, oh = st.H * s.Scale;

                        var u = (st.X + ow / 2f - f.Left) / fw;
                        var v = (st.Y + oh / 2f - f.Top) / fh;
                        var ncx = newLeft + u * w;
                        var ncy = newTop + v * h;

                        var r = ((s.Rotation % 180f) + 180f) % 180f;
                        float nw, nh;

                        if (r < 1f || r > 179f) { nw = ow * sx; nh = oh * sy; }
                        else if (Math.Abs(r - 90f) < 1f) { nw = ow * sy; nh = oh * sx; }
                        else { var k = MathF.Sqrt(sx * sy); nw = ow * k; nh = oh * k; }

                        s.Width = nw / s.Scale;
                        s.Height = nh / s.Scale;
                        s.X = ncx - nw / 2f;
                        s.Y = ncy - nh / 2f;
                    }
                }

                UpdatePropertiesPanel();
                RequestRedraw();
                return;
            }

            // Flytta ShapeObject
            if (isDraggingSelected && selected != null)
            {
                var p = e.GetPosition(ShapeObjectLayer);
                var mx = ((float)p.X - pan.X) / zoom;
                var my = ((float)p.Y - pan.Y) / zoom;

                selected.X = dragRectStart.X + (mx - dragMouseStart.X);
                selected.Y = dragRectStart.Y + (my - dragMouseStart.Y);

                if (ShouldSnap(selected))
                {
                    selected.X = SnapValue(selected.X);
                    selected.Y = SnapValue(selected.Y);
                }

                UpdatePropertiesPanel();
                RequestRedraw();
                return;
            }

            // Flytta plattan
            if (isDragging)
            {
                var current = e.GetPosition(ShapeObjectLayer);

                pan.X += (float)(current.X - startPoint.X);
                pan.Y += (float)(current.Y - startPoint.Y);

                startPoint = current;

                ApplyView();
                return;
            }

            UpdateSelectedText();
        }

        // Avsluta skalning, rotation och förflyttning om musen släpps 
        void ShapeObjectLayer_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            MouseLeftButtonUpCore(sender, e);
            CommitState();
        }

        void MouseLeftButtonUpCore(object sender, MouseButtonEventArgs e)
        {
            if (isMarquee)
            {
                isMarquee = false;
                ShapeObjectLayer.ReleaseMouseCapture();
                UpdatePropertiesPanel();
                RequestRedraw();
                return;
            }

            if (isDraggingGroup)
            {
                isDraggingGroup = false;
                ShapeObjectLayer.ReleaseMouseCapture();
                UpdatePropertiesPanel();
                return;
            }

            if (isRotating)
            {
                isRotating = false;
                ShapeObjectLayer.ReleaseMouseCapture();
                return;
            }

            if (isResizing)
            {
                isResizing = false;
                resizeHandle = -1;
                ShapeObjectLayer.ReleaseMouseCapture();
                return;
            }

            if (!isDraggingSelected || selected == null) return;

            if (ShouldSnap(selected))
            {
                selected.X = SnapValue(selected.X);
                selected.Y = SnapValue(selected.Y);
            }

            isDraggingSelected = false;
            ShapeObjectLayer.ReleaseMouseCapture();
            UpdatePropertiesPanel();
            UpdateExportButton();
            CommitState();
        }

        // Testar om en position är inom en handle, används för att se om musen överlappar en handle
        int HitTestHandle(float x, float y)
        {
            if (selectedSet.Count == 0 || isMarquee) return -1;

            GetSelectionFrame(out var rect, out var rot);
            var pts = GetHandlePoints(rect, rot);
            var h = HandleHalf * 1.5f;
            var multi = selectedSet.Count > 1;

            for (int i = 0; i < pts.Length; i++)
            {
                if (multi && i == 9) continue;

                if (Math.Abs(x - pts[i].X) <= h && Math.Abs(y - pts[i].Y) <= h)
                    return i;
            }

            return -1;
        }

        // Ändrar musen baserat på vilken handle den överlappar
        void UpdateCursor(float x, float y)
        {
            if (mode == "gcode") return;

            var handle = HitTestHandle(x, y);

            if (handle == 9)
            {
                ShapeObjectLayer.Cursor = Cursors.Hand;
                return;
            }

            if (handle == 4)
            {
                ShapeObjectLayer.Cursor = Cursors.SizeAll;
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

                ShapeObjectLayer.Cursor =
                    angle < 22.5f || angle >= 157.5f ? Cursors.SizeWE :
                    angle < 67.5f ? Cursors.SizeNWSE :
                    angle < 112.5f ? Cursors.SizeNS :
                    Cursors.SizeNESW;

                return;
            }

            ShapeObjectLayer.Cursor = Cursors.Arrow;

            var bw = (float)BuildPlate.Width;
            var bh = (float)BuildPlate.Height;

            var nx = origin is "OriginTopLeft" or "OriginBottomLeft" ? y : bw - x;
            var ny = origin is "OriginTopLeft" or "OriginTopRight" ? y : bh - x;

            StatusCursor.Text = $"X: {nx:0.0}  mm   Y: {ny:0.0}  mm";
        }

        // Väljer det shape object refereras
        void Select(ShapeObject? r)
        {
            selectedSet.Clear();
            selected = null;

            if (r != null)
            {
                selectedSet.Add(r);
                selected = r;
                selectionHistory.Remove(r);
                selectionHistory.Add(r);
            }

            UpdatePropertiesPanel();
            RefreshTextPanel();
            RequestRedraw();
        }

        // Väljer en grupp ShapeObjects som refererats
        void SelectMany(IEnumerable<ShapeObject> items)
        {
            selectedSet.Clear();
            selected = null;

            foreach (var s in items)
            {
                selectedSet.Add(s);
                selected = s;
                selectionHistory.Remove(s);
                selectionHistory.Add(s);
            }

            UpdatePropertiesPanel();
            RefreshTextPanel();
            RequestRedraw();
        }

        // Uppdaterar ordningen på valda ShapeObjects, används för att veta vilken som är "bottom-most" vid boolean operations
        void SyncSelectionOrder()
        {
            selectionOrder.RemoveAll(s => !selectedSet.Contains(s));

            foreach (var s in selectedSet)
                if (!selectionOrder.Contains(s)) selectionOrder.Add(s);
        }

        // Gör en rektangel runt alla valda ShapeObjects för skalning, rotation och förflyttning
        void GetSelectionFrame(out SKRect rect, out float rotation)
        {
            if (selectedSet.Count == 1 && selected != null)
            {
                rect = selected.ToSKRect();
                rotation = selected.Rotation;
                return;
            }

            rect = SKRect.Empty;
            var first = true;

            foreach (var s in selectedSet)
            {
                var b = GetBounds(s);

                if (first) { rect = b; first = false; }
                else rect.Union(b);
            }

            rotation = 0f;
        }

        // Får en lista med punkter vart alla handles ska vara 
        SKPoint[] GetHandlePoints(SKRect rect, float rotation)
        {
            var m = SKMatrix.CreateRotationDegrees(rotation, rect.MidX, rect.MidY);
            var rotOffset = RotateHandleScreenOffset / zoom;

            return new[]
            {
                m.MapPoint(rect.Left,  rect.Top),
                m.MapPoint(rect.Right, rect.Top),
                m.MapPoint(rect.Right, rect.Bottom),
                m.MapPoint(rect.Left,  rect.Bottom),
                new SKPoint(rect.MidX, rect.MidY),
                m.MapPoint(rect.MidX,  rect.Top),
                m.MapPoint(rect.Right, rect.MidY),
                m.MapPoint(rect.MidX,  rect.Bottom),
                m.MapPoint(rect.Left,  rect.MidY),
                m.MapPoint(rect.MidX,  rect.Top - rotOffset)
            };
        }

        void ToggleSelection(ShapeObject s)
        {
            if (selectedSet.Remove(s))
            {
                if (selected == s)
                    selected = selectionHistory.LastOrDefault(selectedSet.Contains);
            }
            else
            {
                selectedSet.Add(s);
                selected = s;
                selectionHistory.Remove(s);
                selectionHistory.Add(s);
            }

            UpdatePropertiesPanel();
            RequestRedraw();
        }

        // Skapar en rektangel runt input ShapeObject
        static SKRect GetBounds(ShapeObject s)
        {
            var hw = s.Width * s.Scale / 2f;
            var hh = s.Height * s.Scale / 2f;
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

        // Påbörja markering
        void StartMarquee(float x, float y, bool additive)
        {
            isMarquee = true;
            marqueeStart = marqueeEnd = new SKPoint(x, y);
            marqueeBase = additive ? new HashSet<ShapeObject>(selectedSet) : new HashSet<ShapeObject>();

            if (!additive) Select(null);
            ShapeObjectLayer.CaptureMouse();
        }

        // Uppdatera om nya ShapeObjects finns inom markeringen eller om någon finns utanför
        void UpdateMarqueeSelection()
        {
            if (MarqueeRect is not SKRect rect) return;

            selectedSet.Clear();
            foreach (var s in marqueeBase) selectedSet.Add(s);

            foreach (var s in ShapeObjects)
                if (rect.IntersectsWith(GetBounds(s)))
                    selectedSet.Add(s);

            selected = selectedSet.Count == 0
                ? null
                : selectionHistory.LastOrDefault(selectedSet.Contains) ?? selectedSet.First();
        }

        void BeginGroupDrag(float x, float y)
        {
            isDraggingGroup = true;
            dragMouseStart = new SKPoint(x, y);
            groupDragStart = selectedSet.ToDictionary(s => s, s => new SKPoint(s.X, s.Y));
            ShapeObjectLayer.CaptureMouse();
        }

        async void ClearWorkspace(object sender, EventArgs e)
        {
            if (ShapeObjects.Count == 0) return;

            if (AppSettings.Current.ConfirmBeforeClear)
            {
                var result = await _dialogs.ShowAsync(new MessageBoxOptions
                {
                    Title = "Clear workspace",
                    Message = "Are you sure you want to remove all shapes from the workspace?",
                    Icon = MessageBoxIcon.Warning,
                    CustomButtons =
                    [
                        new() { Text = "Clear",  Result = MessageBoxResult.Yes, Style = ButtonStyle.Primary, IsDefault = true },
                        new() { Text = "Cancel", Result = MessageBoxResult.Cancel, IsCancel = true },
                    ]
                });

                if (result != MessageBoxResult.Yes) return;
            }

            ShapeObjects.Clear();
            selectionHistory.Clear();
            selectedSet.Clear();
            Select(null);
            ClearGcodePreview();
            UpdateExportButton();
            EditorMode();
            CommitState();
            RequestRedraw();
        }

        void ShowGridCheckbox_Click(object sender, EventArgs e) => RequestRedraw();

        void UpdateGcodeVisualSetting_Click(object sender, EventArgs e) =>
            RequestRedraw();

        void OriginChange_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton rb) return;
            origin = rb.Name;
            ClearGcodePreview();
        }

        void PreviousPoint_Click(object sender, RoutedEventArgs e)
        {
            if (GcodeSlider.Value > 0) GcodeSlider.Value--;
        }

        void NextPoint_Click(object sender, RoutedEventArgs e)
        {
            if (GcodeSlider.Value < GcodeSlider.Maximum)
                GcodeSlider.Value++;
        }

        void PauseGcode_Click(object sender, RoutedEventArgs e) => playTimer.Stop();

        void PlayGcode_Click(object sender, RoutedEventArgs e)
        {
            if (GcodeSlider.Value >= GcodeSlider.Maximum)
                GcodeSlider.Value = GcodeSlider.Minimum;

            playTimer.Start();
        }

        void TextProps_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;

            if (sender == TextContent && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;

            e.Handled = true;
            TextProps_Commit(sender, e);
            ShapeObjectLayer.Focus();
        }

        void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBox) return;

            var editor = mode == "editor";
            var held = HeldMods;

            var hk = hotKeys.FirstOrDefault(h =>
                h.Mods == held &&
                h.Keys.Contains(e.Key) &&
                (!h.EditorOnly || editor));

            if (hk == null || !(hk.CanRun?.Invoke() ?? true)) return;

            hk.Run(e);
            e.Handled = true;
        }
    }
}