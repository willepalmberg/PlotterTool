using SkiaSharp;
using System.Windows;
using System.Windows.Input;

namespace PlotterTool
{
    public partial class MainWindow
    {
        float fitZoom = 1f;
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