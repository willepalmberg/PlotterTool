using Material.Icons;
using PlotterTool.Models;
using SkiaSharp;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PlotterTool
{
    public partial class MainWindow
    {
        private List<ShapeObject> ShapeObjects = new List<ShapeObject>();
        private bool booleanBusy;

        private void AddShapeObject(string ShapeObject, float radius = 0f, string text = "New text")
        {
            EditorMode(false);
            float offset = selected == null ? 0 : 10;
            float x = (selected?.X ?? 20) + offset;
            float y = (selected?.Y ?? 20) + offset;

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


        private void AddTextShape(string text, float x, float y, float fontSize = 12f)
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

        private bool RebuildText(ShapeObject t)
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
            return true;
        }


        private static ShapeObject? BuildTextObject(string text, string family, float size)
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



        private static List<List<PathPoint>> BuildTextContours(string text, string family, float size)
        {
            using var typeface = SKTypeface.FromFamilyName(family) ?? SKTypeface.Default;
            using var font = new SKFont(typeface, size);

            var result = new List<List<PathPoint>>();
            var lines = text.Replace("\r", "").Split('\n');

            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length == 0) continue;
                float dy = i * font.Spacing;

                using var linePath = font.GetTextPath(lines[i], SKPoint.Empty);
                foreach (var c in Flatten(linePath))
                {
                    var simple = SimplifyContour(c.Select(p => new SKPoint(p.X, p.Y)).ToArray(), 0.02f, true);
                    result.Add(simple.Select(p => new PathPoint { X = p.X, Y = p.Y + dy }).ToList());
                }
            }
            return result;
        }

        private void TextProps_Commit(object sender, RoutedEventArgs e)
        {
            if (updatingTextPanel || selected == null || !selected.isText) return;
            var t = selected;

            string text = TextContent.Text;
            string family = FontFamilyBox.SelectedItem as string ?? t.FontFamily;
            float size = float.TryParse(FontSizeText.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var s) && s >= 1f
                ? s : t.FontSize;

            if (text == t.Text && family == t.FontFamily && size == t.FontSize) return;
            if (string.IsNullOrWhiteSpace(text)) { RefreshTextPanel(); return; }

            t.Text = text;
            t.FontFamily = family;
            t.FontSize = size;

            if (RebuildText(t))
            {
                RequestRedraw();
                CommitState();
            }
            RefreshTextPanel();
        }

        private bool updatingTextPanel;

        private void RefreshTextPanel()
        {
            var t = (selectedSet.Count == 1 && selected != null && selected.isText) ? selected : null;
            TextPanel.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
            if (t == null) return;

            updatingTextPanel = true;
            TextContent.Text = t.Text;
            FontSizeText.Text = Fmt(t.FontSize);
            FontFamilyBox.SelectedItem = t.FontFamily;
            updatingTextPanel = false;
        }


        private void AddRectangle_Click(object s, RoutedEventArgs e) => AddShapeObject("rect");
        private void AddRoundedRectangle_Click(object s, RoutedEventArgs e) => AddShapeObject("roundrect", 2);
        private void AddCircle_Click(object s, RoutedEventArgs e) => AddShapeObject("circle");
        private void AddTriangle_Click(object s, RoutedEventArgs e) => AddShapeObject("triangle");
        private void AddText_Click(object s, RoutedEventArgs e) => AddShapeObject("text", text: "New text");

        private void ImportImage_Click(object sender, RoutedEventArgs e)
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

        private void CopySelected(object sender, RoutedEventArgs e)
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

        private void DeleteSelected(object sender, RoutedEventArgs e)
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

        private void SnappingToggle(object sender, RoutedEventArgs e)
        {
            snappingEnabled = !snappingEnabled;
            ToggledIcon.Kind = snappingEnabled ? MaterialIconKind.MagnetOn : MaterialIconKind.Magnet;
        }

        private void ApplyGroup(TextBox box, float v)
        {
            GetSelectionFrame(out var r, out _);

            if (box == XText || box == YText)
            {
                float dx = box == XText ? v - r.Left : 0f;
                float dy = box == YText ? v - r.Top : 0f;
                foreach (var s in selectedSet) { s.X += dx; s.Y += dy; }
            }
            else if ((box == WidthText || box == HeightText) && v > 0 && r.Width > 0 && r.Height > 0)
            {
                float sx = box == WidthText ? v / r.Width : 1f;
                float sy = box == HeightText ? v / r.Height : 1f;
                ScaleGroup(r, sx, sy);
            }
        }

        private void ScaleGroup(SKRect f, float sx, float sy)
        {
            foreach (var s in selectedSet)
            {
                float ow = s.Width * s.Scale, oh = s.Height * s.Scale;
                float ncx = f.Left + (s.X + ow / 2f - f.Left) * sx;
                float ncy = f.Top + (s.Y + oh / 2f - f.Top) * sy;

                float rot = ((s.Rotation % 180f) + 180f) % 180f;
                float nw, nh;
                if (rot < 1f || rot > 179f) { nw = ow * sx; nh = oh * sy; }
                else if (Math.Abs(rot - 90f) < 1f) { nw = ow * sy; nh = oh * sx; }
                else { float k = MathF.Sqrt(sx * sy); nw = ow * k; nh = oh * k; }

                s.Width = nw / s.Scale;
                s.Height = nh / s.Scale;
                s.X = ncx - nw / 2f;
                s.Y = ncy - nh / 2f;
            }
        }

        private void FlipHorizontal(object sender, RoutedEventArgs e) => FlipSelected(horizontal: true);
        private void FlipVertical(object sender, RoutedEventArgs e) => FlipSelected(horizontal: false);

        private void FlipSelected(bool horizontal)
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
            }

            RequestRedraw();
        }

        private void Union(object sender, RoutedEventArgs e) => BooleanOperation(SKPathOp.Union);
        private void Difference(object sender, RoutedEventArgs e) => BooleanOperation(SKPathOp.Difference);
        private void Intersection(object sender, RoutedEventArgs e) => BooleanOperation(SKPathOp.Intersect);

        private async void BooleanOperation(SKPathOp op)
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

                        return Flatten(result);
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
        

        // Konverterar shapeobjects till punkter och linjer
        private static List<List<PathPoint>> Flatten(SKPath path)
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
                            float w = it.ConicWeight();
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
        private static SKPath? ReduceBalanced(List<SKPath> input, SKPathOp op)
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
        private static SKPath? SubtractAll(List<SKPath> input)
        {
            if (input.Count == 1) return input[0];

            var rest = ReduceBalanced(input.Skip(1).ToList(), SKPathOp.Union);
            if (rest == null) return null;

            return input[0].Op(rest, SKPathOp.Difference);
        }

        private static SKPath BuildOpPath(ShapeObject s, float tolerance)
        {
            if (!s.isPath) return s.ToSKPath();

            using var b = new SKPathBuilder();
            foreach (var c in s.ToSKContours())
                b.AddPoly(SimplifyPolyline(c, tolerance), true);
            var path = b.Detach();

            if (s.Rotation != 0f)
            {
                var r = s.ToSKRect();
                path.Transform(SKMatrix.CreateRotationDegrees(s.Rotation, r.MidX, r.MidY));
            }
            return path;
        }

        private static SKPoint[] SimplifyPolyline(SKPoint[] pts, float tol)
        {
            int n = pts.Length;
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
                float len2 = dx * dx + dy * dy;

                float maxD = 0f;
                int idx = -1;
                for (int i = a + 1; i < b; i++)
                {
                    float px = pts[i].X - A.X, py = pts[i].Y - A.Y;
                    float t = len2 < 1e-12f ? 0f : Math.Clamp((px * dx + py * dy) / len2, 0f, 1f);
                    float ex = px - t * dx, ey = py - t * dy;
                    float d = MathF.Sqrt(ex * ex + ey * ey);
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

        private static SKPoint[] SimplifyContour(SKPoint[] pts, float tol, bool closed)
        {
            if (pts.Length < 4) return pts;

            if (!closed) return SimplifyPolyline(pts, tol);

            var loop = SKPoint.Distance(pts[0], pts[^1]) < 1e-4f
                ? pts
                : pts.Append(pts[0]).ToArray();

            int far = 1;
            float best = 0f;
            for (int i = 1; i < loop.Length - 1; i++)
            {
                float d = SKPoint.DistanceSquared(loop[0], loop[i]);
                if (d > best) { best = d; far = i; }
            }

            var a = SimplifyPolyline(loop[..(far + 1)], tol);
            var b = SimplifyPolyline(loop[far..], tol);
            return a.Concat(b.Skip(1)).ToArray();
        }
    }
}