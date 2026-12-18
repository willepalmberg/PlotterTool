using SkiaSharp;
using System.Windows;
using System.Windows.Input;

namespace PlotterTool
{
    public partial class MainWindow
    {
        float fitZoom = 1f;

        void FitSelection(object sender, RoutedEventArgs e) => FitSelection();
        void ApplyView()
        {
            scale.ScaleX = scale.ScaleY = zoom;
            borderScale.ScaleX = borderScale.ScaleY = zoom;

            translate.X = borderTranslate.X = pan.X;
            translate.Y = borderTranslate.Y = pan.Y;

            UpdateZoomText();

            RequestRedraw();
        }

        void CenterViewPressed(object sender, RoutedEventArgs e) => CenterView();

        void CenterView()
        {
            var viewportWidth = Workspace.ActualWidth;
            var viewportHeight = Workspace.ActualHeight;
            var bedWidth = BuildPlate.Width;
            var bedHeight = BuildPlate.Height;

            if (viewportWidth <= 0 || viewportHeight <= 0 || bedWidth <= 0 || bedHeight <= 0) return;

            double margin = 40;

            var fit = Math.Min(
                (viewportWidth - margin * 2) / bedWidth,
                (viewportHeight - margin * 2) / bedHeight);

            zoom = (float)fit;
            fitZoom = zoom;

            pan = new SKPoint(
                (float)((viewportWidth - bedWidth * fit) / 2),
                (float)((viewportHeight - bedHeight * fit) / 2));

            ApplyView();
        }

        void FitSelection()
        {
            if (selectedSet.Count == 0) { CenterView(); return; }

            var viewportWidth = Workspace.ActualWidth;
            var viewportHeight = Workspace.ActualHeight;
            if (viewportWidth <= 0 || viewportHeight <= 0) return;

            double margin = 40;

            // Calculate bounds of all selected shapes
            bool first = true;
            float minX = 0, minY = 0, maxX = 0, maxY = 0;
            foreach (var s in selectedSet)
            {
                var r = s.ToSKRect();
                if (first) { minX = r.Left; minY = r.Top; maxX = r.Right; maxY = r.Bottom; first = false; }
                else { minX = Math.Min(minX, r.Left); minY = Math.Min(minY, r.Top); maxX = Math.Max(maxX, r.Right); maxY = Math.Max(maxY, r.Bottom); }
            }

            float selWidth = maxX - minX;
            float selHeight = maxY - minY;
            if (selWidth <= 0 || selHeight <= 0) { CenterView(); return; }

            var fit = Math.Min(
                (viewportWidth - margin * 2) / selWidth,
                (viewportHeight - margin * 2) / selHeight);

            zoom = (float)fit;
            fitZoom = zoom;

            // Center on selection
            float selCenterX = (minX + maxX) / 2f;
            float selCenterY = (minY + maxY) / 2f;

            pan = new SKPoint(
                (float)(viewportWidth / 2 - selCenterX * fit),
                (float)(viewportHeight / 2 - selCenterY * fit));

            ApplyView();
        }

        void UpdateZoomText()
        {
            var baseline = fitZoom > 0 ? fitZoom : 1f;
            StatusZoom.Text = $"Zoom: {zoom / baseline * 100f:0}%";
        }

        // Hantera zooming
        void Workspace_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            var p = e.GetPosition(ShapeObjectLayer);
            var mx = (float)p.X;
            var my = (float)p.Y;

            var factor = e.Delta > 0 ? 1.1f : 1f / 1.1f;
            var newZoom = Math.Clamp(zoom * factor, 0.1f, 100f);
            var ratio = newZoom / zoom;

            pan = new SKPoint(
                mx - (mx - pan.X) * ratio,
                my - (my - pan.Y) * ratio);

            zoom = newZoom;

            ApplyView();
        }
    }
}