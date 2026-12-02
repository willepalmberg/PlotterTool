using PlotterTool.Models;
using SkiaSharp;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;



namespace PlotterTool
{
    public partial class MainWindow
    {
        private SKPoint pan = new SKPoint(0, 0);
        private bool isDragging = false;
        private float zoom = 1f;
        private bool isDraggingSelected = false;
        private SKPoint dragMouseStart;
        private SKPoint dragRectStart;
        private bool snappingEnabled = true;
        private bool isResizing = false;
        private int resizeHandle = -1;
        private SKPoint resizeAnchor;
        private bool isRotating = false;
        private Point startPoint;
        public readonly HashSet<ShapeObject> selectedSet = new();
        private bool isMarquee;
        private SKPoint marqueeStart, marqueeEnd;
        private HashSet<ShapeObject> marqueeBase = new();
        private bool isDraggingGroup;
        private Dictionary<ShapeObject, SKPoint> groupDragStart = new();
        private SKRect resizeFrame;
        private float resizeFrameRot;
        private Dictionary<ShapeObject, (float X, float Y, float W, float H)> resizeStart = new();
        private readonly List<ShapeObject> selectionOrder = new();


        // Configurera keybindings
        private static bool AdditiveKeyDown =>
            Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ||
            Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

        public readonly List<ShapeObject> selectionHistory = new List<ShapeObject>();

        public ShapeObject? selected = null;

        string origin = "OriginTopLeft";

        private bool ShouldSnap(ShapeObject? s) => snappingEnabled && s != null;

        private static int OppositeHandle(int h) => h < 4 ? (h + 2) % 4 : 5 + (h - 5 + 2) % 4;

        public SKRect? MarqueeRect => !isMarquee ? null : new SKRect(
            Math.Min(marqueeStart.X, marqueeEnd.X), Math.Min(marqueeStart.Y, marqueeEnd.Y),
            Math.Max(marqueeStart.X, marqueeEnd.X), Math.Max(marqueeStart.Y, marqueeEnd.Y));

        private void PreviewGcodeCheckbox_Click(object sender, RoutedEventArgs e)
        {
            if (PreviewGcodeCheckbox.IsChecked == null) return;

            if ((bool)PreviewGcodeCheckbox.IsChecked)
                GcodeMode();
            else
                EditorMode();

            ShapeObjectLayer.InvalidateVisual();
        }

        // När man klickar inom byggytan kollar vi om musen klickar/håller in en handle, objekt eller själva ytan
        // Baserat på vad som klickas på ska ett objekt väljas, börja flyttas/roteras/förflyttas, mm...
        private void ShapeObjectLayer_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            if (mode == "gcode") return;
            Keyboard.Focus(ShapeObjectLayer);

            Point pos = e.GetPosition(ShapeObjectLayer);
            float x = ((float)pos.X - pan.X) / zoom;
            float y = ((float)pos.Y - pan.Y) / zoom;

            if (selectedSet.Count > 0)
            {
                int handle = HitTestHandle(x, y);
                bool multi = selectedSet.Count > 1;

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

            bool additive = AdditiveKeyDown;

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

                int current = selected != null ? hits.IndexOf(selected) : -1;
                Select(current >= 0 ? hits[(current + 1) % hits.Count] : hits[0]);
                return;
            }

            StartMarquee(x, y, additive: false);

        }

        // Börjar dra plattan
        private void Workspace_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Right) return;

            isDragging = true;
            startPoint = e.GetPosition(ShapeObjectLayer);
            ShapeObjectLayer.CaptureMouse();
        }

        // Slutar dra plattan
        private void Workspace_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Right) return;

            isDragging = false;
            ShapeObjectLayer.ReleaseMouseCapture();
        }

        private void UpdateSelectedText()
        {
            StatusSelection.Text = selectedSet.Count == 0 ? "No selection" :
                selectedSet.Count == 1 ? ($"Selected: {selected!.Shape}") :
                $"Selected: {selectedSet.Count} objects";
        }

        // Om musen håller in på någon handle ska det skalas/roteras/förflyttas baserat på
        // vilken handle som klickats på och hur musen rör på sig.

        // hanterar även dragging för att flytta hela plattan på skärmen och markerings fältet.
        private void Workspace_MouseMove(object sender, MouseEventArgs e)
        {
            // Skapa markeringfält
            if (isMarquee)
            {
                Point p = e.GetPosition(ShapeObjectLayer);
                marqueeEnd = new SKPoint(((float)p.X - pan.X) / zoom, ((float)p.Y - pan.Y) / zoom);
                UpdateMarqueeSelection();
                ShapeObjectLayer.InvalidateVisual();
                return;
            }

            // Flytta en grupp ShapeObjects
            if (isDraggingGroup)
            {
                Point p = e.GetPosition(ShapeObjectLayer);
                float dx = ((float)p.X - pan.X) / zoom - dragMouseStart.X;
                float dy = ((float)p.Y - pan.Y) / zoom - dragMouseStart.Y;

                foreach (var (s, start) in groupDragStart)
                {
                    s.X = start.X + dx;
                    s.Y = start.Y + dy;
                    if (ShouldSnap(s))
                    {
                        s.X = float.Round(s.X);
                        s.Y = float.Round(s.Y);
                    }
                }

                UpdatePropertiesPanel();
                ShapeObjectLayer.InvalidateVisual();
                return;
            }

            // Rotera ShapeObject
            if (isRotating && selected != null)
            {
                Point p = e.GetPosition(ShapeObjectLayer);
                float mx = ((float)p.X - pan.X) / zoom;
                float my = ((float)p.Y - pan.Y) / zoom;

                var c = selected.Center;

                double deg = Math.Atan2(my - c.Y, mx - c.X) * 180.0 / Math.PI + 90.0;

                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    deg = Math.Round(deg / 15.0) * 15.0;

                deg = ((deg + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;

                selected.Rotation = ShouldSnap(selected) ? MathF.Round((float)deg) : (float)deg;

                UpdatePropertiesPanel();
                ShapeObjectLayer.InvalidateVisual();
                return;
            }

            // Uppdatera musen om inget annat händer
            if (!isDragging && !isDraggingSelected && !isResizing && !isRotating && !isMarquee && !isDraggingGroup)
            {
                Point hp = e.GetPosition(ShapeObjectLayer);
                UpdateCursor(
                    ((float)hp.X - pan.X) / zoom,
                    ((float)hp.Y - pan.Y) / zoom);
            }

            // Skala fera ShapeObjects samtidigt
            if (isResizing && selectedSet.Count > 0)
            {
                Point p = e.GetPosition(ShapeObjectLayer);
                float mx = ((float)p.X - pan.X) / zoom;
                float my = ((float)p.Y - pan.Y) / zoom;

                if (selectedSet.All(ShouldSnap))
                {
                    mx = float.Round(mx);
                    my = float.Round(my);
                }

                bool keepAspect = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
                bool symmetric = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);

                const float minSize = 0.01f;
                var f = resizeFrame;
                float fw = Math.Max(f.Width, 0.0001f);
                float fh = Math.Max(f.Height, 0.0001f);

                var anchor = symmetric ? new SKPoint(f.MidX, f.MidY) : resizeAnchor;

                double rad = resizeFrameRot * Math.PI / 180.0;
                float cos = (float)Math.Cos(rad);
                float sin = (float)Math.Sin(rad);

                float dx = mx - anchor.X;
                float dy = my - anchor.Y;
                float lx = dx * cos + dy * sin;
                float ly = -dx * sin + dy * cos;

                bool isCorner = resizeHandle < 4;
                bool moveW = isCorner || resizeHandle == 6 || resizeHandle == 8;
                bool moveH = isCorner || resizeHandle == 5 || resizeHandle == 7;

                float mult = symmetric ? 2f : 1f;
                float w = moveW ? Math.Max(minSize, Math.Abs(lx) * mult) : fw;
                float h = moveH ? Math.Max(minSize, Math.Abs(ly) * mult) : fh;

                if (keepAspect)
                {
                    float s = moveW && moveH ? Math.Max(w / fw, h / fh)
                            : moveW ? w / fw
                            : h / fh;
                    w = fw * s;
                    h = fh * s;
                }

                float lcx = !symmetric && moveW ? (lx >= 0 ? 1 : -1) * w / 2f : 0f;
                float lcy = !symmetric && moveH ? (ly >= 0 ? 1 : -1) * h / 2f : 0f;

                float cx = anchor.X + lcx * cos - lcy * sin;
                float cy = anchor.Y + lcx * sin + lcy * cos;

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

                        float u = (st.X + ow / 2f - f.Left) / fw;
                        float v = (st.Y + oh / 2f - f.Top) / fh;
                        float ncx = newLeft + u * w;
                        float ncy = newTop + v * h;

                        float r = ((s.Rotation % 180f) + 180f) % 180f;
                        float nw, nh;
                        if (r < 1f || r > 179f) { nw = ow * sx; nh = oh * sy; }
                        else if (Math.Abs(r - 90f) < 1f) { nw = ow * sy; nh = oh * sx; }
                        else { float k = MathF.Sqrt(sx * sy); nw = ow * k; nh = oh * k; }

                        s.Width = nw / s.Scale;
                        s.Height = nh / s.Scale;
                        s.X = ncx - nw / 2f;
                        s.Y = ncy - nh / 2f;
                    }
                }

                UpdatePropertiesPanel();
                ShapeObjectLayer.InvalidateVisual();
                return;
            }

            // Flytta ShapeObject
            if (isDraggingSelected && selected != null)
            {
                Point p = e.GetPosition(ShapeObjectLayer);
                float mx = ((float)p.X - pan.X) / zoom;
                float my = ((float)p.Y - pan.Y) / zoom;

                selected.X = dragRectStart.X + (mx - dragMouseStart.X);
                selected.Y = dragRectStart.Y + (my - dragMouseStart.Y);

                if (ShouldSnap(selected))
                {
                    selected.X = float.Round(selected.X);
                    selected.Y = float.Round(selected.Y);
                }

                UpdatePropertiesPanel();
                ShapeObjectLayer.InvalidateVisual();
                return;
            }

            // Flytta plattan
            if (isDragging)
            {
                Point current = e.GetPosition(ShapeObjectLayer);
                pan = new SKPoint(
                    pan.X + (float)(current.X - startPoint.X),
                    pan.Y + (float)(current.Y - startPoint.Y));
                startPoint = current;

                ApplyView();
            }
        }

        // Avsluta skalning, rotation och förflyttning om musen släpps 
        private void ShapeObjectLayer_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            MouseLeftButtonUpCore(sender, e);
            CommitState();
        }

        private void MouseLeftButtonUpCore(object sender, MouseButtonEventArgs e)
        {
            if (isMarquee)
            {
                isMarquee = false;
                ShapeObjectLayer.ReleaseMouseCapture();
                UpdatePropertiesPanel();
                ShapeObjectLayer.InvalidateVisual();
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
                selected.X = float.Round(selected.X);
                selected.Y = float.Round(selected.Y);
            }

            isDraggingSelected = false;
            ShapeObjectLayer.ReleaseMouseCapture();
            UpdatePropertiesPanel();
            UpdateExportButton();
            CommitState();
        }

        // Testar om en position är inom en handle, används för att se om musen överlappar en handle
        private int HitTestHandle(float x, float y)
        {
            if (selectedSet.Count == 0 || isMarquee) return -1;

            GetSelectionFrame(out var rect, out var rot);
            var pts = GetHandlePoints(rect, rot);
            float h = HandleHalf * 1.5f;
            bool multi = selectedSet.Count > 1;

            for (int i = 0; i < pts.Length; i++)
            {
                if (multi && i == 9) continue;
                if (Math.Abs(x - pts[i].X) <= h && Math.Abs(y - pts[i].Y) <= h)
                    return i;
            }
            return -1;
        }

        // Ändrar musen baserat på vilken handle den överlappar
        private void UpdateCursor(float x, float y)
        {
            if (mode == "gcode") return;

            int handle = HitTestHandle(x, y);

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
                float baseAngle = handle switch
                {
                    0 or 2 => 45f,
                    1 or 3 => 135f,
                    5 or 7 => 90f,
                    _ => 0f
                };

                GetSelectionFrame(out _, out var frameRot);
                float angle = ((baseAngle + frameRot) % 180f + 180f) % 180f;

                ShapeObjectLayer.Cursor =
                    angle < 22.5f || angle >= 157.5f ? Cursors.SizeWE :
                    angle < 67.5f ? Cursors.SizeNWSE :
                    angle < 112.5f ? Cursors.SizeNS :
                    Cursors.SizeNESW;
                return;
            }

            ShapeObjectLayer.Cursor = Cursors.Arrow;


            float bw = (float)BuildPlate.Width;
            float bh = (float)BuildPlate.Height;

            float nx = origin is "OriginTopLeft" or "OriginBottomLeft" ? y : bw - x;
            float ny = origin is "OriginTopLeft" or "OriginTopRight" ? y : bh - x;

            StatusCursor.Text = $"X: {nx:0.0}   Y: {ny:0.0}  mm";

        }

        // Väljer det shape object refereras
        private void Select(ShapeObject? r)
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
            ShapeObjectLayer.InvalidateVisual();
        }

        // Väljer en grupp ShapeObjects som refererats
        private void SelectMany(IEnumerable<ShapeObject> items)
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
            ShapeObjectLayer.InvalidateVisual();
        }

        // Uppdaterar ordningen på valda ShapeObjects, används för att veta vilken som är "bottom-most" vid boolean operations
        private void SyncSelectionOrder()
        {
            selectionOrder.RemoveAll(s => !selectedSet.Contains(s));
            foreach (var s in selectedSet)
                if (!selectionOrder.Contains(s)) selectionOrder.Add(s);
        }


        // Gör en rektangel runt alla valda ShapeObjects för skalning, rotation och förflyttning
        private void GetSelectionFrame(out SKRect rect, out float rotation)
        {
            if (selectedSet.Count == 1 && selected != null)
            {
                rect = selected.ToSKRect();
                rotation = selected.Rotation;
                return;
            }

            rect = SKRect.Empty;
            bool first = true;
            foreach (var s in selectedSet)
            {
                var b = GetBounds(s);
                if (first) { rect = b; first = false; }
                else rect.Union(b);
            }
            rotation = 0f;
        }

        // Får en lista med punkter vart alla handles ska vara 
        private SKPoint[] GetHandlePoints(SKRect rect, float rotation)
        {
            var m = SKMatrix.CreateRotationDegrees(rotation, rect.MidX, rect.MidY);
            float rotOffset = RotateHandleScreenOffset / zoom;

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

        private void ToggleSelection(ShapeObject s)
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
            ShapeObjectLayer.InvalidateVisual();
        }

        // Skapar en rektangel runt input ShapeObject
        private static SKRect GetBounds(ShapeObject s)
        {
            float hw = s.Width * s.Scale / 2f;
            float hh = s.Height * s.Scale / 2f;
            var c = s.Center;

            double rad = s.Rotation * Math.PI / 180.0;
            float cos = (float)Math.Cos(rad), sin = (float)Math.Sin(rad);

            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;

            foreach (var (lx, ly) in new[] { (-hw, -hh), (hw, -hh), (hw, hh), (-hw, hh) })
            {
                float px = c.X + lx * cos - ly * sin;
                float py = c.Y + lx * sin + ly * cos;
                minX = Math.Min(minX, px); maxX = Math.Max(maxX, px);
                minY = Math.Min(minY, py); maxY = Math.Max(maxY, py);
            }
            return new SKRect(minX, minY, maxX, maxY);
        }

        // Påbörja markering
        private void StartMarquee(float x, float y, bool additive)
        {
            isMarquee = true;
            marqueeStart = marqueeEnd = new SKPoint(x, y);
            marqueeBase = additive ? new HashSet<ShapeObject>(selectedSet) : new HashSet<ShapeObject>();

            if (!additive) Select(null);
            ShapeObjectLayer.CaptureMouse();
        }

        // Uppdatera om nya ShapeObjects finns inom markeringen eller om någon finns utanför
        private void UpdateMarqueeSelection()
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

        private void BeginGroupDrag(float x, float y)
        {
            isDraggingGroup = true;
            dragMouseStart = new SKPoint(x, y);
            groupDragStart = selectedSet.ToDictionary(s => s, s => new SKPoint(s.X, s.Y));
            ShapeObjectLayer.CaptureMouse();
        }

        private void ClearWorkspace(object sender, EventArgs e)
        {
            ShapeObjects.Clear();
            selectionHistory.Clear();
            selectedSet.Clear();
            Select(null);
            ClearGcodePreview();
            UpdateExportButton();
            EditorMode();
            CommitState();
            ShapeObjectLayer.InvalidateVisual();
        }

        private void ShowGridCheckbox_Click(object sender, EventArgs e)
        {
            if (ShowGridCheckbox.IsChecked == null) return;
            BuildPlate.Opacity = (bool)ShowGridCheckbox.IsChecked ? 1 : 0;
        }

        private void UpdateGcodeVisualSetting_Click(object sender, EventArgs e) =>
            ShapeObjectLayer.InvalidateVisual();

        private void OriginChange_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton rb) return;
            origin = rb.Name;
            ClearGcodePreview();
        }

        private void PreviousPoint_Click(object sender, RoutedEventArgs e)
        {
            if (GcodeSlider.Value > 0)
                GcodeSlider.Value--;
        }

        private void NextPoint_Click(object sender, RoutedEventArgs e)
        {
            if (GcodeSlider.Value < GcodeSlider.Maximum)
                GcodeSlider.Value++;
        }

        private void PauseGcode_Click(object sender, RoutedEventArgs e)
        {
            playTimer.Stop();
        }

        private void PlayGcode_Click(object sender, RoutedEventArgs e)
        {
            if (GcodeSlider.Value >= GcodeSlider.Maximum)
                GcodeSlider.Value = GcodeSlider.Minimum;

            playTimer.Start();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBox) return;

            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            bool editor = mode == "editor";

            switch (e.Key)
            {
                case Key.Z when ctrl:
                    if (shift) Redo(); else Undo();
                    break;

                case Key.Y when ctrl:
                    Redo();
                    break;

                case Key.D0 when ctrl:
                case Key.NumPad0 when ctrl:
                    CenterView();
                    break;

                case Key.A when ctrl && editor:
                    if (InteractionActive) return;
                    SelectMany(ShapeObjects.ToList());
                    break;

                case Key.D when ctrl && editor:
                    CopySelected(this, e);
                    break;

                case Key.H when ctrl && shift && editor:
                    FlipSelected(horizontal: true);
                    CommitState();
                    break;

                case Key.V when ctrl && shift && editor:
                    FlipSelected(horizontal: false);
                    CommitState();
                    break;

                case Key.Delete when editor:
                case Key.Back when editor:
                    if (InteractionActive || selectedSet.Count == 0) return;
                    DeleteSelected(this, e);
                    break;

                case Key.Escape when editor:
                    if (InteractionActive) return;
                    Select(null);
                    break;

                case Key.Left when editor:
                case Key.Right when editor:
                case Key.Up when editor:
                case Key.Down when editor:
                    if (InteractionActive || selectedSet.Count == 0) return;
                    float step = shift ? 10f : ctrl ? 0.1f : 1f;
                    float dx = e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0f;
                    float dy = e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0f;
                    NudgeSelected(dx, dy);
                    break;

                case Key.S when ctrl:
                    SaveProject(this, e);
                    break;

                case Key.O when ctrl:
                    LoadProject(this, e);
                    break;

                default:
                    return;
            }

            e.Handled = true;
        }

    }
}
