using PlotterTool.Models;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using FluentDialogs;
using FluentDialogs.Services;
using FluentDialogs.Models;
using FluentDialogs.Abstractions;
using FluentDialogs.Enums;

using MessageBoxOptions = FluentDialogs.Models.MessageBoxOptions;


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

        // Event-handler wrappers (async void is fine for handlers only)
        public async void SaveProject(object sender, RoutedEventArgs e) => await SaveAsync(saveAs: false);
        public async void NewProject(object sender, RoutedEventArgs e) => await NewAsync();
        public async void SaveProjectAs(object sender, RoutedEventArgs e) => await SaveAsync(saveAs: true);

        private async Task NewAsync(bool confirmDiscard = true)
        {
            if (confirmDiscard && !await ConfirmDiscardChangesAsync()) return;

            Select(null);
            selectionHistory.Clear();
            ClearGcodePreview();
            BuildPlate.Width = 200;
            BuildPlate.Height = 200;
            WorkspaceBorder.Width = 202;
            WorkspaceBorder.Height = 202;
            BedWidth.Text = "200";
            BedHeight.Text = "200";
            origin = "OriginTopLeft";
            if (FindName(origin) is RadioButton rb) rb.IsChecked = true;
            ShapeObjects.Clear();
            EditorMode();
            UpdateExportButton();
            CommitState();
            RequestRedraw();
            savePath = null;
            currentFile = null;
            SetDirty(false);
        }

        private async Task<bool> SaveAsync(bool saveAs)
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
                if (dlg.ShowDialog() != true) return false;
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
                return true;
            }
            catch (Exception ex)
            {
                await _dialogs.ShowAsync(new MessageBoxOptions
                {
                    Title = "Save failed",
                    Message = $"Could not save project:\n{ex.Message}",
                    Icon = MessageBoxIcon.Error
                });
                return false;
            }
        }

        public async void LoadProject(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                DefaultExt = ".json",
                Filter = "PlotterTool project (*.ptproject)|*.ptproject"
            };

            if (dlg.ShowDialog() != true) return;
            if (!await ConfirmDiscardChangesAsync()) return;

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
                RequestRedraw();

                savePath = dlg.FileName;
                currentFile = dlg.FileName;
                SetDirty(false);
            }
            catch (Exception ex)
            {
                await _dialogs.ShowAsync(new MessageBoxOptions
                {
                    Title = "Load failed",
                    Message = $"Could not load project:\n{ex.Message}",
                    Icon = MessageBoxIcon.Error
                });
            }
        }

        private async Task<bool> ConfirmDiscardChangesAsync()
        {
            if (!isDirty) return true;

            string name = currentFile == null ? "Untitled" : System.IO.Path.GetFileName(currentFile);
            var result = await _dialogs.ShowAsync(new MessageBoxOptions
            {
                Title = "PlotterTool",
                Message = $"Do you want to save changes to {name}?",
                Icon = MessageBoxIcon.Warning,
                CustomButtons =
                [
                    new() { Text = "Save",       Result = MessageBoxResult.Yes, Style = ButtonStyle.Primary, IsDefault = true },
                    new() { Text = "Don't save", Result = MessageBoxResult.No },
                    new() { Text = "Cancel",     Result = MessageBoxResult.Cancel, IsCancel = true },
                ]
            });

            return result switch
            {
                MessageBoxResult.Yes => await SaveAsync(saveAs: false),
                MessageBoxResult.No => true,
                _ => false
            };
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
