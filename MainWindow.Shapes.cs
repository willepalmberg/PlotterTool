using Material.Icons;
using PlotterTool.Models;
using System.Windows;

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
        }

        private void DeleteSelected(object sender, RoutedEventArgs e)
        {
            foreach (var s in selectedSet.ToList())
            {
                ShapeObjects.Remove(s);
                selectionHistory.Remove(s);
            }
            Select(null);
        }

        private void SnappingToggle(object sender, RoutedEventArgs e)
        {
            snappingEnabled = !snappingEnabled;
            ToggledIcon.Kind = snappingEnabled ? MaterialIconKind.MagnetOn : MaterialIconKind.Magnet;
        }


        private void Union(object sender, RoutedEventArgs e) { } // TODO
        private void Difference(object sender, RoutedEventArgs e) { } // TODO
        private void Intersection(object sender, RoutedEventArgs e) { } // TODO
    }
}