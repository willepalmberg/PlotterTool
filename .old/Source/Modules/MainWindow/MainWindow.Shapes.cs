using MaterialDesignThemes.Wpf;
using PlotterTool.Modules.Paths;
using SkiaSharp;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PlotterTool
{
    public partial class MainWindow
    {
        List<ShapeObject> ShapeObjects = new List<ShapeObject>();
        bool booleanBusy;

        // --- Shape Alignment & Ordering ---
        public static class ShapeAlignment
        {
            public enum AlignMode { Left, Center, Right, Top, Middle, Bottom }
            public enum DistributeMode { Horizontal, Vertical }
            public enum OrderMode { BringToFront, BringForward, SendBackward, SendToBack }
            public enum MatchSizeMode { Width, Height, Both }

            public static void Align(List<ShapeObject> shapes, AlignMode mode)
            {
                if (shapes.Count < 2) return;

                var bounds = GetSelectionBounds(shapes);
                float targetX = 0, targetY = 0;

                switch (mode)
                {
                    case AlignMode.Left: targetX = bounds.Left; break;
                    case AlignMode.Center: targetX = bounds.MidX; break;
                    case AlignMode.Right: targetX = bounds.Right; break;
                    case AlignMode.Top: targetY = bounds.Top; break;
                    case AlignMode.Middle: targetY = bounds.MidY; break;
                    case AlignMode.Bottom: targetY = bounds.Bottom; break;
                }

                foreach (var s in shapes)
                {
                    var r = s.ToSKRect();
                    float dx = 0, dy = 0;

                    switch (mode)
                    {
                        case AlignMode.Left: dx = targetX - r.Left; break;
                        case AlignMode.Center: dx = targetX - r.MidX; break;
                        case AlignMode.Right: dx = targetX - r.Right; break;
                        case AlignMode.Top: dy = targetY - r.Top; break;
                        case AlignMode.Middle: dy = targetY - r.MidY; break;
                        case AlignMode.Bottom: dy = targetY - r.Bottom; break;
                    }

                    if (dx != 0 || dy != 0)
                    {
                        s.X += dx;
                        s.Y += dy;
                    }
                }
            }

            public static void Distribute(List<ShapeObject> shapes, DistributeMode mode)
            {
                if (shapes.Count < 3) return;

                // Sort by position
                var sorted = mode == DistributeMode.Horizontal
                    ? shapes.OrderBy(s => s.ToSKRect().MidX).ToList()
                    : shapes.OrderBy(s => s.ToSKRect().MidY).ToList();

                var first = sorted.First();
                var last = sorted.Last();
                var firstRect = first.ToSKRect();
                var lastRect = last.ToSKRect();

                float start = mode == DistributeMode.Horizontal ? firstRect.MidX : firstRect.MidY;
                float end = mode == DistributeMode.Horizontal ? lastRect.MidX : lastRect.MidY;
                float step = (end - start) / (sorted.Count - 1);

                for (int i = 1; i < sorted.Count - 1; i++)
                {
                    var s = sorted[i];
                    var r = s.ToSKRect();
                    float target = start + i * step;
                    float current = mode == DistributeMode.Horizontal ? r.MidX : r.MidY;
                    float delta = target - current;

                    if (mode == DistributeMode.Horizontal)
                        s.X += delta;
                    else
                        s.Y += delta;
                }
            }

            public static void Order(List<ShapeObject> shapes, OrderMode mode, List<ShapeObject> allShapes)
            {
                if (shapes.Count == 0) return;

                var indices = shapes.Select(s => allShapes.IndexOf(s)).Where(i => i >= 0).OrderBy(i => i).ToList();
                if (indices.Count == 0) return;

                switch (mode)
                {
                    case OrderMode.BringToFront:
                        // Move selected to end, preserving relative order
                        foreach (var idx in indices.OrderByDescending(i => i))
                        {
                            var s = allShapes[idx];
                            allShapes.RemoveAt(idx);
                            allShapes.Add(s);
                        }
                        break;

                    case OrderMode.BringForward:
                        // Move each selected up by one (if not at top)
                        foreach (var idx in indices.OrderByDescending(i => i))
                        {
                            if (idx < allShapes.Count - 1)
                            {
                                var s = allShapes[idx];
                                allShapes.RemoveAt(idx);
                                allShapes.Insert(idx + 1, s);
                            }
                        }
                        break;

                    case OrderMode.SendBackward:
                        // Move each selected down by one (if not at bottom)
                        foreach (var idx in indices.OrderBy(i => i))
                        {
                            if (idx > 0)
                            {
                                var s = allShapes[idx];
                                allShapes.RemoveAt(idx);
                                allShapes.Insert(idx - 1, s);
                            }
                        }
                        break;

                    case OrderMode.SendToBack:
                        // Move selected to start, preserving relative order
                        foreach (var idx in indices.OrderBy(i => i))
                        {
                            var s = allShapes[idx];
                            allShapes.RemoveAt(idx);
                            allShapes.Insert(0, s);
                        }
                        break;
                }
            }

            public static void MatchSize(List<ShapeObject> shapes, MatchSizeMode mode)
            {
                if (shapes.Count < 2) return;

                // Use first selected as reference
                var reference = shapes.First();
                var refRect = reference.ToSKRect();
                float refW = refRect.Width;
                float refH = refRect.Height;

                foreach (var s in shapes.Skip(1))
                {
                    var r = s.ToSKRect();
                    float scaleX = 1f, scaleY = 1f;

                    if (mode == MatchSizeMode.Width || mode == MatchSizeMode.Both)
                        scaleX = refW / r.Width;
                    if (mode == MatchSizeMode.Height || mode == MatchSizeMode.Both)
                        scaleY = refH / r.Height;

                    if (scaleX != 1f || scaleY != 1f)
                    {
                        // Scale around center
                        float cx = r.MidX, cy = r.MidY;
                        float newW = r.Width * scaleX;
                        float newH = r.Height * scaleY;
                        s.Width = newW / s.Scale;
                        s.Height = newH / s.Scale;
                        s.X = cx - newW / 2f;
                        s.Y = cy - newH / 2f;
                    }
                }
            }

            static SKRect GetSelectionBounds(IEnumerable<ShapeObject> shapes)
            {
                bool first = true;
                float minX = 0, minY = 0, maxX = 0, maxY = 0;

                foreach (var s in shapes)
                {
                    var r = s.ToSKRect();
                    if (first) { minX = r.Left; minY = r.Top; maxX = r.Right; maxY = r.Bottom; first = false; }
                    else { minX = Math.Min(minX, r.Left); minY = Math.Min(minY, r.Top); maxX = Math.Max(maxX, r.Right); maxY = Math.Max(maxY, r.Bottom); }
                }

                return SKRect.Create(minX, minY, maxX - minX, maxY - minY);
            }
        }

        void AddShapeObject(string ShapeObject, float radius = 0f, string text = "New text")
        {
            EditorMode(false);
            float offset = selected == null ? 0 : 10;
            var x = (selected?.X ?? 20) + offset;
            var y = (selected?.Y ?? 20) + offset;

            if (ShapeObject == "text")
            {
                AddTextShape(text, x, y);
                return;
            }

            var r = new ShapeObject
            {
                X = x,
                Y = y,
                Shape = ShapeObject,
                Radius = radius,
                Text = text
            };

            ShapeObjects.Add(r);
            Select(r);
            UpdateExportButton();
            CommitState();
        }

        void AddTextShape(string text, float x, float y, float fontSize = 12f)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            var t = BuildTextObject(text, "Arial", fontSize);
            if (t == null) return;
            t.X = x;
            t.Y = y;

            ShapeObjects.Add(t);
            Select(t);
            UpdateExportButton();
            CommitState();
        }

        bool RebuildText(ShapeObject t)
        {
            var n = BuildTextObject(t.Text, t.FontFamily, t.FontSize);
            if (n == null) return false;

            float kx = t.Width / t.baseW, ky = t.Height / t.baseH;
            var c = t.Center;

            t.points = n.points;
            t.Holes = n.Holes;
            t.baseW = n.baseW;
            t.baseH = n.baseH;
            t.Width = n.Width * kx;
            t.Height = n.Height * ky;
            t.X = c.X - t.Width * t.Scale / 2f;
            t.Y = c.Y - t.Height * t.Scale / 2f;

            InvalidateShapeCache(t);

            return true;
        }

        static ShapeObject? BuildTextObject(string text, string family, float size)
        {
            var contours = BuildTextContours(text, family, size);
            var merged = ShapeObject.MergeParts(ShapeObject.FromContours(contours));
            if (merged == null) return null;

            merged.isText = true;
            merged.Text = text;
            merged.FontFamily = family;
            merged.FontSize = size;
            return merged;
        }

        static List<List<PathPoint>> BuildTextContours(string text, string family, float size)
        {
            using var typeface = SKTypeface.FromFamilyName(family) ?? SKTypeface.Default;
            using var font = new SKFont(typeface, size);

            var result = new List<List<PathPoint>>();
            var lines = text.Replace("\r", "").Split('\n');

            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length == 0) continue;
                var dy = i * font.Spacing;

                using var linePath = font.GetTextPath(lines[i], SKPoint.Empty);

                foreach (var c in Flatten(linePath))
                {
                    var simple = SimplifyContour(c.Select(p => new SKPoint(p.X, p.Y)).ToArray(), 0.02f, true);
                    result.Add(simple.Select(p => new PathPoint { X = p.X, Y = p.Y + dy }).ToList());
                }
            }

            return result;
        }

        void AddRectangle_Click(object s, RoutedEventArgs e) => AddShapeObject("rect");

        void AddRoundedRectangle_Click(object s, RoutedEventArgs e) => AddShapeObject("roundrect", 2);

        void AddCircle_Click(object s, RoutedEventArgs e) => AddShapeObject("circle");

        void AddTriangle_Click(object s, RoutedEventArgs e) => AddShapeObject("triangle");

        void AddText_Click(object s, RoutedEventArgs e) => AddShapeObject("text", text: "New text");

        void ImportImage_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new EdgeDetectionWindow { Owner = this, TargetWidth = BuildPlate.Width, TargetHeight = BuildPlate.Height };
            if (dlg.ShowDialog() != true) return;

            EditorMode();

            var paths = new List<ShapeObject>();

            ShapeObject? last = null;

            foreach (var pts in dlg.Result)
            {
                if (pts.Count < 2) continue;

                last = ShapeObject.FromPoints(pts);
                last.points.Add(last.points[^1]);
                ShapeObjects.Add(last);
                paths.Add(last);
            }

            SelectMany(paths);
            UpdateExportButton();
            CommitState();
        }

        void CopySelected(object sender, RoutedEventArgs e)
        {
            if (selectedSet.Count == 0) return;

            var originals = ShapeObjects.Where(selectedSet.Contains).ToList();
            var copies = new List<ShapeObject>();

            foreach (var s in originals)
            {
                var copy = s.Clone();
                copy.X += 5f;
                copy.Y += 5f;

                ShapeObjects.Add(copy);
                copies.Add(copy);
            }

            SelectMany(copies);
            UpdateExportButton();
            CommitState();
        }

        void DeleteSelected(object sender, RoutedEventArgs e)
        {
            foreach (var s in selectedSet.ToList())
            {
                ShapeObjects.Remove(s);
                selectionHistory.Remove(s);
            }

            Select(null);
            UpdateExportButton();
            CommitState();
        }

        void SnappingToggle(object sender, RoutedEventArgs e)
        {
            snappingEnabled = !snappingEnabled;
            ToggledIcon.Kind = snappingEnabled ? PackIconKind.MagnetOn : PackIconKind.Magnet;
        }

        void ApplyGroup(TextBox box, float v)
        {
            GetSelectionFrame(out var r, out _);

            if (box == XText || box == YText)
            {
                var dx = box == XText ? v - r.Left : 0f;
                var dy = box == YText ? v - r.Top : 0f;
                foreach (var s in selectedSet) { s.X += dx; s.Y += dy; }
            }
            else if ((box == WidthText || box == HeightText) && v > 0 && r.Width > 0 && r.Height > 0)
            {
                var sx = box == WidthText ? v / r.Width : 1f;
                var sy = box == HeightText ? v / r.Height : 1f;
                ScaleGroup(r, sx, sy);
            }
        }

        void ScaleGroup(SKRect f, float sx, float sy)
        {
            foreach (var s in selectedSet)
            {
                float ow = s.Width * s.Scale, oh = s.Height * s.Scale;
                var ncx = f.Left + (s.X + ow / 2f - f.Left) * sx;
                var ncy = f.Top + (s.Y + oh / 2f - f.Top) * sy;

                var rot = ((s.Rotation % 180f) + 180f) % 180f;
                float nw, nh;

                if (rot < 1f || rot > 179f) { nw = ow * sx; nh = oh * sy; }
                else if (Math.Abs(rot - 90f) < 1f) { nw = ow * sy; nh = oh * sx; }
                else { var k = MathF.Sqrt(sx * sy); nw = ow * k; nh = oh * k; }

                s.Width = nw / s.Scale;
                s.Height = nh / s.Scale;
                s.X = ncx - nw / 2f;
                s.Y = ncy - nh / 2f;
            }
        }

        void FlipHorizontal(object sender, RoutedEventArgs e) => FlipSelected(horizontal: true);

        void FlipVertical(object sender, RoutedEventArgs e) => FlipSelected(horizontal: false);

        void FlipSelected(bool horizontal)
        {
            if (selectedSet.Count == 0) return;

            GetSelectionFrame(out var f, out _);

            foreach (var s in selectedSet)
            {
                var c = s.Center;

                if (horizontal)
                {
                    s.FlipHorizontal();
                    s.X = (2f * f.MidX - c.X) - s.Width * s.Scale / 2f;
                }
                else
                {
                    s.FlipVertical();
                    s.Y = (2f * f.MidY - c.Y) - s.Height * s.Scale / 2f;
                }

                InvalidateShapeCache(s);
            }

            RequestRedraw();
        }

        // --- Align & Distribute ---
        void AlignLeft(object sender, RoutedEventArgs e) => Align(ShapeAlignment.AlignMode.Left);
        void AlignCenter(object sender, RoutedEventArgs e) => Align(ShapeAlignment.AlignMode.Center);
        void AlignRight(object sender, RoutedEventArgs e) => Align(ShapeAlignment.AlignMode.Right);
        void AlignTop(object sender, RoutedEventArgs e) => Align(ShapeAlignment.AlignMode.Top);
        void AlignMiddle(object sender, RoutedEventArgs e) => Align(ShapeAlignment.AlignMode.Middle);
        void AlignBottom(object sender, RoutedEventArgs e) => Align(ShapeAlignment.AlignMode.Bottom);

        void Align(ShapeAlignment.AlignMode mode)
        {
            if (selectedSet.Count < 2) return;
            ShapeAlignment.Align(selectedSet.ToList(), mode);
            RequestRedraw();
            CommitState();
        }

        void DistributeHorizontal(object sender, RoutedEventArgs e) => Distribute(ShapeAlignment.DistributeMode.Horizontal);
        void DistributeVertical(object sender, RoutedEventArgs e) => Distribute(ShapeAlignment.DistributeMode.Vertical);

        void Distribute(ShapeAlignment.DistributeMode mode)
        {
            if (selectedSet.Count < 3) return;
            ShapeAlignment.Distribute(selectedSet.ToList(), mode);
            RequestRedraw();
            CommitState();
        }

        // --- Order (Z-index) ---
        void BringToFront(object sender, RoutedEventArgs e) => Order(ShapeAlignment.OrderMode.BringToFront);
        void BringForward(object sender, RoutedEventArgs e) => Order(ShapeAlignment.OrderMode.BringForward);
        void SendBackward(object sender, RoutedEventArgs e) => Order(ShapeAlignment.OrderMode.SendBackward);
        void SendToBack(object sender, RoutedEventArgs e) => Order(ShapeAlignment.OrderMode.SendToBack);

        void Order(ShapeAlignment.OrderMode mode)
        {
            if (selectedSet.Count == 0) return;
            ShapeAlignment.Order(selectedSet.ToList(), mode, ShapeObjects);
            RequestRedraw();
            CommitState();
        }

        // --- Match Size ---
        void MatchWidth(object sender, RoutedEventArgs e) => MatchSize(ShapeAlignment.MatchSizeMode.Width);
        void MatchHeight(object sender, RoutedEventArgs e) => MatchSize(ShapeAlignment.MatchSizeMode.Height);
        void MatchBoth(object sender, RoutedEventArgs e) => MatchSize(ShapeAlignment.MatchSizeMode.Both);

        void MatchSize(ShapeAlignment.MatchSizeMode mode)
        {
            if (selectedSet.Count < 2) return;
            ShapeAlignment.MatchSize(selectedSet.ToList(), mode);
            RequestRedraw();
            CommitState();
        }

        void Union(object sender, RoutedEventArgs e) => BooleanOperation(SKPathOp.Union);

        void Difference(object sender, RoutedEventArgs e) => BooleanOperation(SKPathOp.Difference);

        void Intersection(object sender, RoutedEventArgs e) => BooleanOperation(SKPathOp.Intersect);

        async void BooleanOperation(SKPathOp op)
        {
            if (booleanBusy) return;

            var hist = new HashSet<ShapeObject>(selectionHistory);

            var items = selectionHistory.Where(selectedSet.Contains)
                .Concat(ShapeObjects.Where(s => selectedSet.Contains(s) && !hist.Contains(s)))
                .ToList();

            if (items.Count < 2) return;

            booleanBusy = true;
            Mouse.OverrideCursor = Cursors.Wait;
            List<List<PathPoint>> contours;

            try
            {
                var paths = items.Select(s => BuildOpPath(s, 0.05f)).ToList();

                contours = await Task.Run(() =>
                {
                    try
                    {
                        using var result = op == SKPathOp.Difference
                            ? SubtractAll(paths)
                            : ReduceBalanced(paths, op);

                        if (result == null || result.IsEmpty)
                            return new List<List<PathPoint>>();

                        var flat = Flatten(result);
                        // NEW: Clean up contours to prevent invalid geometry on repeated operations
                        return CleanContours(flat);
                    }
                    finally
                    {
                        foreach (var p in paths) p.Dispose();
                    }
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Boolean operation failed: " + ex.Message);
                return;
            }
            finally
            {
                booleanBusy = false;
                Mouse.OverrideCursor = null;
            }

            var created = ShapeObject.FromContours(contours);

            if (created.Count == 0)
            {
                MessageBox.Show("The operation produced no geometry (the shapes may not overlap).");
                return;
            }

            var remove = items.ToHashSet();
            ShapeObjects.RemoveAll(remove.Contains);
            selectionHistory.RemoveAll(remove.Contains);
            ShapeObjects.AddRange(created);

            SelectMany(created);
            UpdateExportButton();
            CommitState();
        }

        // Clean up contours after boolean operations to prevent invalid geometry
        // Removes degenerate contours, fixes self-intersections, ensures valid winding
        static List<List<PathPoint>> CleanContours(List<List<PathPoint>> contours)
        {
            var cleaned = new List<List<PathPoint>>();
            const float MinArea = 0.001f; // mm²
            const float MinEdgeLen = 0.01f;

            foreach (var contour in contours)
            {
                if (contour.Count < 4) continue; // Need at least 3 unique points + closing point

                // Check area
                float area = 0;
                for (int i = 0; i < contour.Count - 1; i++)
                {
                    var p = contour[i];
                    var q = contour[i + 1];
                    area += (q.X - p.X) * (q.Y + p.Y);
                }
                if (MathF.Abs(area) < MinArea) continue;

                // Check for degenerate edges
                bool hasValidEdges = false;
                for (int i = 0; i < contour.Count - 1; i++)
                {
                    var p = contour[i];
                    var q = contour[i + 1];
                    float dx = q.X - p.X, dy = q.Y - p.Y;
                    if (dx * dx + dy * dy > MinEdgeLen * MinEdgeLen)
                    {
                        hasValidEdges = true;
                        break;
                    }
                }
                if (!hasValidEdges) continue;

                // Ensure closed
                var pts = new List<PathPoint>(contour);
                if (pts.Count > 0)
                {
                    var first = pts[0];
                    var last = pts[^1];
                    if (MathF.Abs(first.X - last.X) > 1e-4f || MathF.Abs(first.Y - last.Y) > 1e-4f)
                        pts.Add(new PathPoint { X = first.X, Y = first.Y });
                }

                // Use SKPath to simplify and fix self-intersections
                using var builder = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
                if (pts.Count >= 2)
                {
                    builder.MoveTo(pts[0].X, pts[0].Y);
                    for (int i = 1; i < pts.Count; i++)
                        builder.LineTo(pts[i].X, pts[i].Y);
                }
                using var path = builder.Detach();

                using var simple = path.Simplify();
                if (simple != null && !simple.IsEmpty)
                {
                    // Extract simplified contours
                    var simpleContours = ExtractContoursFromPath(simple);
                    foreach (var sc in simpleContours)
                    {
                        if (sc.Count >= 4) // At least triangle + closing
                            cleaned.Add(sc);
                    }
                }
                else if (pts.Count >= 4)
                {
                    // Fallback: keep original if simplification failed
                    cleaned.Add(pts);
                }
            }

            return cleaned;
        }

        static List<List<PathPoint>> ExtractContoursFromPath(SKPath path)
        {
            const int Steps = 8;
            var contours = new List<List<PathPoint>>();
            List<PathPoint>? cur = null;

            void AddPoint(SKPoint p)
            {
                if (cur == null) return;
                if (cur.Count == 0 || SKPoint.DistanceSquared(new SKPoint(cur[^1].X, cur[^1].Y), p) > 1e-8f)
                    cur.Add(new PathPoint { X = p.X, Y = p.Y });
            }

            void Finish()
            {
                if (cur != null && cur.Count >= 3)
                {
                    float minX = cur.Min(p => p.X), maxX = cur.Max(p => p.X);
                    float minY = cur.Min(p => p.Y), maxY = cur.Max(p => p.Y);
                    if (maxX - minX > 0.01f || maxY - minY > 0.01f)
                    {
                        cur.Add(new PathPoint { X = cur[0].X, Y = cur[0].Y });
                        contours.Add(cur);
                    }
                }
                cur = null;
            }

            using var it = path.CreateRawIterator();
            var pts = new SKPoint[4];
            SKPathVerb verb;

            while ((verb = it.Next(pts)) != SKPathVerb.Done)
            {
                switch (verb)
                {
                    case SKPathVerb.Move:
                        Finish();
                        cur = new List<PathPoint> { new PathPoint { X = pts[0].X, Y = pts[0].Y } };
                        break;
                    case SKPathVerb.Line:
                        AddPoint(pts[1]);
                        break;
                    case SKPathVerb.Quad:
                        for (int i = 1; i <= Steps; i++)
                        {
                            float t = i / (float)Steps, u = 1 - t;
                            AddPoint(new SKPoint(
                                u * u * pts[0].X + 2 * u * t * pts[1].X + t * t * pts[2].X,
                                u * u * pts[0].Y + 2 * u * t * pts[1].Y + t * t * pts[2].Y));
                        }
                        break;
                    case SKPathVerb.Conic:
                        {
                            var w = it.ConicWeight();
                            for (int i = 1; i <= Steps; i++)
                            {
                                float t = i / (float)Steps, u = 1 - t;
                                float a = u * u, b = 2 * u * t * w, c = t * t, d = a + b + c;
                                AddPoint(new SKPoint(
                                    (a * pts[0].X + b * pts[1].X + c * pts[2].X) / d,
                                    (a * pts[0].Y + b * pts[1].Y + c * pts[2].Y) / d));
                            }
                            break;
                        }
                    case SKPathVerb.Cubic:
                        for (int i = 1; i <= Steps; i++)
                        {
                            float t = i / (float)Steps, u = 1 - t;
                            float a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
                            AddPoint(new SKPoint(
                                a * pts[0].X + b * pts[1].X + c * pts[2].X + d * pts[3].X,
                                a * pts[0].Y + b * pts[1].Y + c * pts[2].Y + d * pts[3].Y));
                        }
                        break;
                    case SKPathVerb.Close:
                        Finish();
                        break;
                }
            }
            Finish();
            return contours;
        }

        // Konverterar shapeobjects till punkter och linjer
        static List<List<PathPoint>> Flatten(SKPath path)
        {
            const int CurveSteps = 16;
            var contours = new List<List<PathPoint>>();
            List<SKPoint>? cur = null;

            void Add(SKPoint p)
            {
                if (cur == null) return;
                if (cur.Count > 0 && SKPoint.Distance(cur[^1], p) < 1e-4f) return;
                cur.Add(p);
            }

            void Finish()
            {
                if (cur != null && cur.Count > 1)
                {
                    if (SKPoint.Distance(cur[0], cur[^1]) > 1e-4f) cur.Add(cur[0]);
                    contours.Add(cur.Select(p => new PathPoint { X = p.X, Y = p.Y }).ToList());
                }

                cur = null;
            }

            using var it = path.CreateRawIterator();
            var pts = new SKPoint[4];
            SKPathVerb verb;

            while ((verb = it.Next(pts)) != SKPathVerb.Done)
            {
                switch (verb)
                {
                    case SKPathVerb.Move:
                        Finish();
                        cur = new List<SKPoint>();
                        Add(pts[0]);
                        break;

                    case SKPathVerb.Line:
                        Add(pts[1]);
                        break;

                    case SKPathVerb.Quad:
                        for (int i = 1; i <= CurveSteps; i++)
                        {
                            float t = i / (float)CurveSteps, u = 1 - t;

                            Add(new SKPoint(
                                u * u * pts[0].X + 2 * u * t * pts[1].X + t * t * pts[2].X,
                                u * u * pts[0].Y + 2 * u * t * pts[1].Y + t * t * pts[2].Y));
                        }

                        break;

                    case SKPathVerb.Conic:
                        {
                            var w = it.ConicWeight();

                            for (int i = 1; i <= CurveSteps; i++)
                            {
                                float t = i / (float)CurveSteps, u = 1 - t;
                                float a = u * u, b = 2 * u * t * w, c = t * t, d = a + b + c;

                                Add(new SKPoint(
                                    (a * pts[0].X + b * pts[1].X + c * pts[2].X) / d,
                                    (a * pts[0].Y + b * pts[1].Y + c * pts[2].Y) / d));
                            }

                            break;
                        }

                    case SKPathVerb.Cubic:
                        for (int i = 1; i <= CurveSteps; i++)
                        {
                            float t = i / (float)CurveSteps, u = 1 - t;
                            float a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;

                            Add(new SKPoint(
                                a * pts[0].X + b * pts[1].X + c * pts[2].X + d * pts[3].X,
                                a * pts[0].Y + b * pts[1].Y + c * pts[2].Y + d * pts[3].Y));
                        }

                        break;

                    case SKPathVerb.Close:
                        Finish();
                        break;
                }
            }

            Finish();

            return contours;
        }

        // Union / Intersect: Alla former slås ihop till en form, eller bara den gemensamma delen behålls.
        static SKPath? ReduceBalanced(List<SKPath> input, SKPathOp op)
        {
            var cur = input.ToList();

            while (cur.Count > 1)
            {
                var next = new List<SKPath>((cur.Count + 1) / 2);

                for (int i = 0; i < cur.Count; i += 2)
                {
                    if (i + 1 == cur.Count) { next.Add(cur[i]); break; }

                    var merged = cur[i].Op(cur[i + 1], op);
                    if (merged == null) return null;
                    next.Add(merged);
                }

                cur = next;
            }

            return cur[0];
        }

        // Difference: Första formen minus alla andra former. Alla former måste överlappa för att det ska ge något resultat.
        static SKPath? SubtractAll(List<SKPath> input)
        {
            if (input.Count == 1) return input[0];

            var rest = ReduceBalanced(input.Skip(1).ToList(), SKPathOp.Union);
            if (rest == null) return null;

            return input[0].Op(rest, SKPathOp.Difference);
        }

        static SKPath BuildOpPath(ShapeObject s, float tolerance)
        {
            // For non-path shapes (rect, circle, roundrect, etc.), use native SKPath with true curves
            if (!s.isPath) return s.ToSKPath();

            // For paths, try to detect simple shapes (circle/ellipse) from contours
            // to preserve true curves for better boolean operations
            var contours = s.ToSKContours();
            if (contours.Count == 1 && IsApproxEllipse(contours[0], out var center, out var radiusX, out var radiusY))
            {
                using var builder1 = new SKPathBuilder();
                var r = new SKRect(center.X - radiusX, center.Y - radiusY, center.X + radiusX, center.Y + radiusY);
                builder1.AddOval(r);
                var ellipsePath = builder1.Detach();
                if (s.Rotation != 0f)
                {
                    var rect = s.ToSKRect();
                    ellipsePath.Transform(SKMatrix.CreateRotationDegrees(s.Rotation, rect.MidX, rect.MidY));
                }
                return ellipsePath;
            }

            // General path: simplify but preserve curves where possible
            using var builder2 = new SKPathBuilder();

            foreach (var c in contours)
            {
                // Check if contour has curves by checking point density
                // For now, use lighter simplification for all path contours
                var simplified = SimplifyPolyline(c, tolerance);
                builder2.AddPoly(simplified, true);
            }

            var generalPath = builder2.Detach();

            if (s.Rotation != 0f)
            {
                var r = s.ToSKRect();
                generalPath.Transform(SKMatrix.CreateRotationDegrees(s.Rotation, r.MidX, r.MidY));
            }

            return generalPath;
        }

        // Detect if a contour is approximately an ellipse
        static bool IsApproxEllipse(SKPoint[] pts, out SKPoint center, out float radiusX, out float radiusY)
        {
            center = default;
            radiusX = radiusY = 0f;

            if (pts.Length < 8) return false; // Need enough points

            // Compute centroid
            float cx = 0, cy = 0;
            foreach (var p in pts) { cx += p.X; cy += p.Y; }
            cx /= pts.Length; cy /= pts.Length;
            center = new SKPoint(cx, cy);

            // Compute radii in X and Y directions
            float maxRx = 0, maxRy = 0;
            foreach (var p in pts)
            {
                float dx = MathF.Abs(p.X - cx);
                float dy = MathF.Abs(p.Y - cy);
                if (dx > maxRx) maxRx = dx;
                if (dy > maxRy) maxRy = dy;
            }

            // Check if points lie on ellipse: (x-cx)²/rx² + (y-cy)²/ry² ≈ 1
            float rx2 = maxRx * maxRx;
            float ry2 = maxRy * maxRy;
            if (rx2 < 1e-4f || ry2 < 1e-4f) return false;

            int good = 0;
            foreach (var p in pts)
            {
                float dx = p.X - cx, dy = p.Y - cy;
                float val = (dx * dx) / rx2 + (dy * dy) / ry2;
                if (MathF.Abs(val - 1f) < 0.05f) good++;
            }

            // At least 80% of points should fit the ellipse
            if (good * 1.0f / pts.Length < 0.8f) return false;

            radiusX = maxRx;
            radiusY = maxRy;
            return true;
        }

        static SKPoint[] SimplifyPolyline(SKPoint[] pts, float tol)
        {
            var n = pts.Length;
            if (n < 3) return pts;

            var keep = new bool[n];
            keep[0] = keep[n - 1] = true;
            var stack = new Stack<(int a, int b)>();
            stack.Push((0, n - 1));

            while (stack.Count > 0)
            {
                var (a, b) = stack.Pop();
                var A = pts[a];
                float dx = pts[b].X - A.X, dy = pts[b].Y - A.Y;
                var len2 = dx * dx + dy * dy;

                var maxD = 0f;
                var idx = -1;

                for (int i = a + 1; i < b; i++)
                {
                    float px = pts[i].X - A.X, py = pts[i].Y - A.Y;
                    var t = len2 < 1e-12f ? 0f : Math.Clamp((px * dx + py * dy) / len2, 0f, 1f);
                    float ex = px - t * dx, ey = py - t * dy;
                    var d = MathF.Sqrt(ex * ex + ey * ey);
                    if (d > maxD) { maxD = d; idx = i; }
                }

                if (idx >= 0 && maxD > tol)
                {
                    keep[idx] = true;
                    stack.Push((a, idx));
                    stack.Push((idx, b));
                }
            }

            return pts.Where((_, i) => keep[i]).ToArray();
        }

        static SKPoint[] SimplifyContour(SKPoint[] pts, float tol, bool closed)
        {
            if (pts.Length < 4) return pts;

            if (!closed) return SimplifyPolyline(pts, tol);

            var loop = SKPoint.Distance(pts[0], pts[^1]) < 1e-4f
                ? pts
                : pts.Append(pts[0]).ToArray();

            var far = 1;
            var best = 0f;

            for (int i = 1; i < loop.Length - 1; i++)
            {
                var d = SKPoint.DistanceSquared(loop[0], loop[i]);
                if (d > best) { best = d; far = i; }
            }

            var a = SimplifyPolyline(loop[..(far + 1)], tol);
            var b = SimplifyPolyline(loop[far..], tol);
            return a.Concat(b.Skip(1)).ToArray();
        }
    }
}