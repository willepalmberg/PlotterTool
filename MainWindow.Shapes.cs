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

        private void FlipHorizontal(object sender, RoutedEventArgs e)
        {

        }

        private void FlipVertical(object sender, RoutedEventArgs e)
        {

        }

        private void Union(object sender, RoutedEventArgs e)
        {
            // TODO: Implementera Union operation
            UpdateExportButton();
        }

        private void Difference(object sender, RoutedEventArgs e)
        {
            // TODO: Implementera Difference operation
            UpdateExportButton();
        }

        private void Intersection(object sender, RoutedEventArgs e)
        {
            // TODO: Implementera Intersection operation
            UpdateExportButton();
        }
    }
}