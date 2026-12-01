using PlotterTool.Models;
using SkiaSharp;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;


namespace PlotterTool
{
    public partial class MainWindow
    {
        public string? savePath;
        private string? currentFile;
        private bool isDirty;

        public class SaveFile
        {
            public float BedWidth { get; set; } = 200;
            public float BedHeight { get; set; } = 200;
            public string Origin { get; set; } = "OriginTopLeft";
            public List<ShapeObject> Shapes { get; set; } = new();
        }

        private static readonly JsonSerializerOptions SaveOptions = new()
        {
            IncludeFields = true,
            WriteIndented = false
        };

        public void SaveProject(object sender, RoutedEventArgs e) => Save(saveAs: false);
        public void SaveProjectAs(object sender, RoutedEventArgs e) => Save(saveAs: true);

        private void Save(bool saveAs)
        {
            string? path = currentFile;

            if (saveAs || path == null)
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    FileName = currentFile != null ? System.IO.Path.GetFileNameWithoutExtension(currentFile) : "Untitled",
                    DefaultExt = ".ptproject",
                    AddExtension = true,
                    Filter = "PlotterTool project (*.ptproject)|*.ptproject"
                };
                if (dlg.ShowDialog() != true) return;
                path = dlg.FileName;
            }

            try
            {
                var saveFile = new SaveFile
                {
                    BedWidth = (float)BuildPlate.Width,
                    BedHeight = (float)BuildPlate.Height,
                    Origin = origin,
                    Shapes = ShapeObjects
                };
                System.IO.File.WriteAllText(path, JsonSerializer.Serialize(saveFile, SaveOptions));

                currentFile = path;
                SetDirty(false);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not save project:\n{ex.Message}", "Save failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public void LoadProject(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                DefaultExt = ".json",
                Filter = "PlotterTool project (*.ptproject)|*.ptproject"
            };

            if (dlg.ShowDialog() != true) return;
            if (!ConfirmDiscardChanges()) return;

            try
            {
                var saveFile = JsonSerializer.Deserialize<SaveFile>(
                    System.IO.File.ReadAllText(dlg.FileName), SaveOptions);
                if (saveFile == null) return;

                Select(null);
                selectionHistory.Clear();
                ClearGcodePreview();

                BuildPlate.Width = saveFile.BedWidth;
                BuildPlate.Height = saveFile.BedHeight;
                WorkspaceBorder.Width = saveFile.BedWidth + 2;
                WorkspaceBorder.Height = saveFile.BedHeight + 2;
                BedWidth.Text = saveFile.BedWidth.ToString();
                BedHeight.Text = saveFile.BedHeight.ToString();

                origin = saveFile.Origin;
                if (FindName(origin) is RadioButton rb) rb.IsChecked = true;

                ShapeObjects.Clear();
                ShapeObjects.AddRange(saveFile.Shapes);

                EditorMode();
                UpdateExportButton();
                CommitState();
                ShapeObjectLayer.InvalidateVisual();

                savePath = dlg.FileName;
                currentFile = dlg.FileName;
                SetDirty(false);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not load project:\n{ex.Message}", "Load failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private bool ConfirmDiscardChanges()
        {
            if (!isDirty) return true;

            string name = currentFile == null ? "Untitled" : System.IO.Path.GetFileName(currentFile);
            var result = MessageBox.Show(
                $"Do you want to save changes to {name}?",
                "PlotterTool",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Warning);

            switch (result)
            {
                case MessageBoxResult.Yes:
                    Save(saveAs: false);
                    return !isDirty; 
                case MessageBoxResult.No:
                    return true;
                default:
                    return false; 
            }
        }

        private void SetDirty(bool value)
        {
            isDirty = value;
            UpdateTitle();
        }

        private void UpdateTitle()
        {
            string name = currentFile == null ? "Untitled" : System.IO.Path.GetFileName(currentFile);
            Title = $"{(isDirty ? "● " : "")}{name} - PlotterTool";
        }
    }
}
