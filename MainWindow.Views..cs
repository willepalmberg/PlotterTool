using SkiaSharp;
using System.Windows;
using System.Windows.Input;

namespace PlotterTool
{
    public partial class MainWindow
    {
        private float fitZoom = 1f;
        private void ApplyView()
        {
            scale.ScaleX = scale.ScaleY = zoom;
            borderScale.ScaleX = borderScale.ScaleY = zoom;

            translate.X = borderTranslate.X = pan.X;
            translate.Y = borderTranslate.Y = pan.Y;

            UpdateZoomText();

            RequestRedraw();
        }

        private void CenterViewPressed(object sender, RoutedEventArgs e)
        {
            CenterView();
        }


        private void CenterView()
        {
            double viewportWidth = Workspace.ActualWidth;
            double viewportHeight = Workspace.ActualHeight;
            double bedWidth = BuildPlate.Width;
            double bedHeight = BuildPlate.Height;

            if (viewportWidth <= 0 || viewportHeight <= 0 || bedWidth <= 0 || bedHeight <= 0)
                return;

            double margin = 40;
            double fit = Math.Min(
                (viewportWidth - margin * 2) / bedWidth,
                (viewportHeight - margin * 2) / bedHeight);

            zoom = (float)fit;
            fitZoom = zoom;

            pan = new SKPoint(
                (float)((viewportWidth - bedWidth * fit) / 2),
                (float)((viewportHeight - bedHeight * fit) / 2));

            ApplyView();
        }
        private void UpdateZoomText()
        {
            float baseline = fitZoom > 0 ? fitZoom : 1f;
            StatusZoom.Text = $"Zoom: {zoom / baseline * 100f:0}%";
        }


        // Hantera zooming
        private void Workspace_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            Point p = e.GetPosition(ShapeObjectLayer);
            float mx = (float)p.X;
            float my = (float)p.Y;

            float factor = e.Delta > 0 ? 1.1f : 1f / 1.1f;
            float newZoom = Math.Clamp(zoom * factor, 0.1f, 100f);
            float ratio = newZoom / zoom;

            pan = new SKPoint(
                mx - (mx - pan.X) * ratio,
                my - (my - pan.Y) * ratio);
            zoom = newZoom;

            ApplyView();
        }
    }
}
