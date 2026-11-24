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
        private bool updatingUi = false;

        private void UpdatePropertiesPanel()
        {
            updatingUi = true;
            try
            {
                int n = selectedSet.Count;
                RectPanel.IsEnabled = n > 0;

                if (n == 0)
                {
                    XText.Text = YText.Text = WidthText.Text = HeightText.Text =
                        RotationText.Text = RadiusText.Text = "";
                    return;
                }

                if (n == 1 && selected != null)
                {
                    XText.Text = Fmt(selected.X);
                    YText.Text = Fmt(selected.Y);
                    WidthText.Text = Fmt(selected.Width);
                    HeightText.Text = Fmt(selected.Height);
                    RotationText.Text = Fmt(selected.Rotation);
                    RadiusText.Text = Fmt(selected.Radius);
                }
                else
                {
                    GetSelectionFrame(out var r, out _);
                    XText.Text = Fmt(r.Left);
                    YText.Text = Fmt(r.Top);
                    WidthText.Text = Fmt(r.Width);
                    HeightText.Text = Fmt(r.Height);
                    RotationText.Text = "";
                    RadiusText.Text = "";
                }

                RotationText.IsEnabled = n == 1;
                RadiusText.IsEnabled = n == 1 && selected?.Shape == "roundrect";
            }
            finally { updatingUi = false; }
        }

        // Uppdatera endast när användaren tryckt ender eller esc
        private void Field_Commit(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox box) CommitField(box);
        }

        private void Field_KeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not TextBox box) return;

            if (e.Key == Key.Enter)
            {
                CommitField(box);
                CommitBedSize();
                box.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                UpdatePropertiesPanel(); 
                ShapeObjectLayer.Focus();
                e.Handled = true;
            }
        }

        private static bool TryParseFloat(string text, out float v) =>
            float.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float,
                           CultureInfo.InvariantCulture, out v) && float.IsFinite(v);

        private void CommitField(TextBox box)
        {
            if (updatingUi || selectedSet.Count == 0) return;

            if (!TryParseFloat(box.Text, out float v))
            {
                UpdatePropertiesPanel();
                return;
            }

            if (selectedSet.Count == 1 && selected != null)
                ApplySingle(selected, box, v);
            else
                ApplyGroup(box, v);


            UpdatePropertiesPanel();
            ShapeObjectLayer.InvalidateVisual();
        }

        private void CommitBedSize()
        {
            if (!IsLoaded || BuildPlate == null) return;

            if (double.TryParse(BedWidth.Text, out double width) && width > 0)
            {
                BuildPlate.Width = width;
                WorkspaceBorder.Width = width;
                UpdatePropertiesPanel();

            }

            if (double.TryParse(BedHeight.Text, out double height) && height > 0)
            {
                BuildPlate.Height = height;
                WorkspaceBorder.Height = height;
                UpdatePropertiesPanel();

            }

            CenterView();
        }

        private void Commit_BedSize(object sender, RoutedEventArgs e)
        {
            CommitBedSize();
        }


        private void ApplySingle(ShapeObject s, TextBox box, float v)
        {
            if (box == XText) s.X = v;
            else if (box == YText) s.Y = v;
            else if (box == WidthText && v > 0) s.Width = v;
            else if (box == HeightText && v > 0) s.Height = v;
            else if (box == RotationText) s.Rotation = ((v + 180f) % 360f + 360f) % 360f - 180f;
            else if (box == RadiusText && v >= 0) s.Radius = v;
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
    }
}