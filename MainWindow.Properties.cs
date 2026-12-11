using PlotterTool.Models;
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
                UpdateSelectedText();

                int n = selectedSet.Count;
                RectPanel.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
                NoSelectionText.Visibility = n > 0 ? Visibility.Collapsed : Visibility.Visible;

                if (n == 0)
                {
                    XText.Text = YText.Text = WidthText.Text = HeightText.Text =
                        RotationText.Text = RadiusText.Text = "";
                    return;
                }

                var first = (n == 1 && selected != null) ? selected : selectedSet.First();
                bool sameMode = selectedSet.All(s => s.Fill == first.Fill);


                FillModeBox.SelectedIndex = sameMode ? (int)first.Fill : -1;
                FillSpacingText.Text = Fmt(first.FillSpacing);
                PenWidthText.Text = Fmt(first.PenWidth);
                FillAngleText.Text = Fmt(first.FillAngle);
                InsetCountText.Text = first.InsetCount.ToString();
                DrawOutlineCheck.IsChecked = selectedSet.All(s => s.DrawOutline);

                bool any = !sameMode || first.Fill != FillMode.None;
                FillOptions.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
                FillSpacingText.IsEnabled = any;
                PenWidthText.IsEnabled = any;
                FillAngleText.Visibility = (!sameMode || first.Fill is FillMode.Scanline or FillMode.Crosshatch)
                    ? Visibility.Visible : Visibility.Collapsed; InsetCountText.IsEnabled = !sameMode || first.Fill == FillMode.Inset;
                InsetCountText.Visibility = (!sameMode || first.Fill == FillMode.Inset)
                    ? Visibility.Visible : Visibility.Collapsed;
                RotationText.IsEnabled = n == 1;
                RadiusText.IsEnabled = n == 1 && selected?.Shape == "roundrect";
            }
            finally { updatingUi = false; }
        }

        // Uppdatera endast när användaren tryckt ender eller esc
        private void Field_Commit(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox box) CommitField(box);
            UpdateExportButton();
        }

        private void Field_KeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not TextBox box) return;

            if (e.Key == Key.Enter)
            {
                if (box == FillSpacingText || box == FillAngleText ||
                        box == PenWidthText || box == InsetCountText)
                    FillField_Commit(box, e);
                else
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
            RequestRedraw();
            CommitState();
        }

        private const double BorderT = 1;
        private void CommitBedSize()
        {
            if (!IsLoaded || BuildPlate == null) return;

            if (double.TryParse(BedWidth.Text, out double width) && width > 0)
            {
                BuildPlate.Width = width;
                WorkspaceBorder.Width = width;
                WorkspaceBorder.Width = BuildPlate.Width + 2 * BorderT;
                Canvas.SetLeft(WorkspaceBorder, -BorderT);

                UpdatePropertiesPanel();
            }

            if (double.TryParse(BedHeight.Text, out double height) && height > 0)
            {
                BuildPlate.Height = height;
                WorkspaceBorder.Height = height;
                WorkspaceBorder.Height = BuildPlate.Height + 2 * BorderT;
                Canvas.SetTop(WorkspaceBorder, -BorderT);

                UpdatePropertiesPanel();
            }
        }

        private void Commit_BedSize(object sender, RoutedEventArgs e)
        {
            CommitBedSize();
        }

        private void FillProps_Changed(object sender, RoutedEventArgs e)
        {
            if (updatingUi || selectedSet.Count == 0) return;

            var mode = FillModeBox.SelectedIndex >= 0 ? (FillMode)FillModeBox.SelectedIndex : FillMode.None;

            foreach (var s in selectedSet)
            {
                if (FillModeBox.SelectedIndex >= 0) s.Fill = mode;
                s.DrawOutline = DrawOutlineCheck.IsChecked == true;
            }

            UpdatePropertiesPanel();
            UpdateExportButton();
            RequestRedraw();
            CommitState();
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
        private void FillField_Commit(object sender, RoutedEventArgs e)
        {
            if (updatingUi || selectedSet.Count == 0 || sender is not TextBox box) return;

            if (!TryParseFloat(box.Text, out float v))
            {
                UpdatePropertiesPanel();
                return;
            }

            foreach (var s in selectedSet)
            {
                if (box == FillSpacingText && v >= 0.05f)
                    s.FillSpacing = v;
                else if (box == PenWidthText && v >= 0.05f)
                    s.PenWidth = v;
                else if (box == FillAngleText)
                    s.FillAngle = ((v + 180f) % 360f + 360f) % 360f - 180f;
                else if (box == InsetCountText)
                    s.InsetCount = Math.Clamp((int)MathF.Round(v), 1, 100);
            }

            UpdatePropertiesPanel();
            UpdateExportButton();
            RequestRedraw();
            CommitState();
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

        private void GcodeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (ShapeObjectLayer == null) return;
            RequestRedraw();
            RequestHighlight();
        }

        private void UpdateSelectedText() =>
            StatusSelection.Text = selectedSet.Count == 0
            ? "No selection"
            : selectedSet.Count == 1 ? ($"Selected: {selected!.Shape}")
            : $"Selected: {selectedSet.Count} objects";

        private void OpenSettingsClick(object sender, RoutedEventArgs e)
        {
            var settingsWindow = new SettingsWindow();
            settingsWindow.Owner = this;
            settingsWindow.ShowDialog();
        }
    }
}