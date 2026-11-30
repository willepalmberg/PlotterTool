using Material.Icons;
using PlotterTool.Models;
using SkiaSharp;
using System.Windows;
using System.Windows.Controls;

namespace PlotterTool
{
    public partial class MainWindow
    {
        private List<ShapeObject> ShapeObjects = new List<ShapeObject>();

        private void AddShapeObject(string ShapeObject, float radius = 0f)
        {
            EditorMode();
            float offset = selected == null ? 0 : 10;
            var r = new ShapeObject
            {
                X = (selected?.X ?? 20) + offset,
                Y = (selected?.Y ?? 20) + offset,
                Shape = ShapeObject,
                Radius = radius
            };

            ShapeObjects.Add(r);
            Select(r);
            UpdateExportButton();
            CommitState();
        }

        private void AddRectangle_Click(object s, RoutedEventArgs e) => AddShapeObject("rect");
        private void AddRoundedRectangle_Click(object s, RoutedEventArgs e) => AddShapeObject("roundrect", 2);
        private void AddCircle_Click(object s, RoutedEventArgs e) => AddShapeObject("circle");
        private void AddTriangle_Click(object s, RoutedEventArgs e) => AddShapeObject("triangle");

        private void ImportImage_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new EdgeDetectionWindow { Owner = this, TargetWidth = BuildPlate.ActualWidth, TargetHeight = BuildPlate.ActualHeight };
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

            ShapeObjectLayer.InvalidateVisual();
        }

        private void Union(object sender, RoutedEventArgs e) => BooleanOperation(SKPathOp.Union);
        private void Difference(object sender, RoutedEventArgs e) => BooleanOperation(SKPathOp.Difference);
        private void Intersection(object sender, RoutedEventArgs e) => BooleanOperation(SKPathOp.Intersect);

        private void BooleanOperation(SKPathOp op)
        {
            var items = selectionHistory.Where(selectedSet.Contains)
                .Concat(ShapeObjects.Where(s => selectedSet.Contains(s) && !selectionHistory.Contains(s)))
                .ToList(); if (items.Count < 2) return;

            SKPath? result = items[0].ToSKPath();
            for (int i = 1; i < items.Count && result != null; i++)
            {
                using var next = items[i].ToSKPath();
                var combined = result.Op(next, op); 
                result.Dispose();
                result = combined;
            }

            if (result == null || result.IsEmpty)
            {
                result?.Dispose();
                MessageBox.Show("The operation produced no geometry (the shapes may not overlap).");
                return;
            }

            var created = new List<ShapeObject>();
            foreach (var contour in Flatten(result))
            {
                if (contour.Count < 3) continue;
                created.Add(ShapeObject.FromPoints(contour));
            }
            result.Dispose();

            if (created.Count == 0) return;

            foreach (var s in items)
            {
                ShapeObjects.Remove(s);
                selectionHistory.Remove(s);
            }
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
    }
}