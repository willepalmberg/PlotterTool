using FluentDialogs.Enums;
using PlotterTool.Models;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using MessageBoxOptions = FluentDialogs.Models.MessageBoxOptions;

namespace PlotterTool
{
    public partial class MainWindow
    {
        public string? savePath;
        string? currentFile;
        bool isDirty;

        DispatcherTimer? _autoSaveTimer;
        bool _isAutoSaving;

        // Bump when the file format changes in a way that needs converting on load
        private const int ProjectVersion = 2;

        static string RecoveryFilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PlotterTool", "Recovery", "autosave.ptproject");

        public class SaveFile
        {
            // Missing in old files, so they load as 0
            public int Version { get; set; }
            public float BedWidth { get; set; } = 200;
            public float BedHeight { get; set; } = 200;
            public string Origin { get; set; } = "OriginTopLeft";
            public float DrawFeed { get; set; } = 1500;     // mm/min while drawing
            public float TravelFeed { get; set; } = 5000;   // mm/min while moving with the pen up
            public List<ShapeObject> Shapes { get; set; } = new();
        }

        static readonly JsonSerializerOptions SaveOptions = new()
        {
            IncludeFields = true,
            WriteIndented = false,

            // Save enums by name ("Concentric"), so reordering an enum never breaks old files.
            // Numbers are still accepted when reading, for files saved before this change.
            Converters = { new JsonStringEnumConverter() },

            // A NaN or infinity in a shape would otherwise make saving throw
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        // Event-handler wrappers (async void is fine for handlers only)
        public async void SaveProject(object sender, RoutedEventArgs e) => await SaveAsync(saveAs: false);

        public async void NewProject(object sender, RoutedEventArgs e) => await NewAsync();

        public async void SaveProjectAs(object sender, RoutedEventArgs e) => await SaveAsync(saveAs: true);

        async Task NewAsync(bool confirmDiscard = true)
        {
            if (confirmDiscard && !await ConfirmDiscardChangesAsync()) return;

            var s = AppSettings.Current;

            Select(null);
            selectionHistory.Clear();
            ClearGcodePreview();

            BedWidth.Text = Fmt((float)s.DefaultBedWidth);
            BedHeight.Text = Fmt((float)s.DefaultBedHeight);
            CommitBedSize();

            origin = "OriginTopLeft";
            if (FindName(origin) is RadioButton rb) rb.IsChecked = true;

            SetSpeeds((float)s.DefaultDrawSpeed, (float)s.DefaultTravelSpeed);

            ShapeObjects.Clear();
            EditorMode();
            UpdateExportButton();
            CommitState();
            RequestRedraw();

            savePath = null;
            currentFile = null;
            SetDirty(false);
            ClearAutoSaveRecovery();
        }

        SaveFile CreateSaveSnapshot() => new()
        {
            Version = ProjectVersion,
            BedWidth = (float)BuildPlate.Width,
            BedHeight = (float)BuildPlate.Height,
            Origin = origin,
            DrawFeed = feedDraw,
            TravelFeed = feedTravel,
            Shapes = ShapeObjects
        };

        async Task<bool> SaveAsync(bool saveAs)
        {
            var path = currentFile;

            if (saveAs || path == null)
            {
                var dlg = new Microsoft.Win32.SaveFileDialog
                {
                    FileName = currentFile != null ? Path.GetFileNameWithoutExtension(currentFile) : "Untitled",
                    DefaultExt = ".ptproject",
                    AddExtension = true,
                    Filter = "PlotterTool project (*.ptproject)|*.ptproject"
                };

                if (dlg.ShowDialog(this) != true) return false;
                path = dlg.FileName;
            }

            try
            {
                string json = JsonSerializer.Serialize(CreateSaveSnapshot(), SaveOptions);

                // Write next to the target first, then swap it in: a crash mid-write
                // can't leave a half-written project behind
                string temp = path + ".tmp";
                await File.WriteAllTextAsync(temp, json);
                File.Move(temp, path, overwrite: true);

                currentFile = path;
                savePath = path;
                SetDirty(false);
                ClearAutoSaveRecovery();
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
            if (!await ConfirmDiscardChangesAsync()) return;

            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                DefaultExt = ".ptproject",
                Filter = "PlotterTool project (*.ptproject)|*.ptproject|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;

            if (await LoadFromFileAsync(dlg.FileName, isRecovery: false))
            {
                ClearAutoSaveRecovery();
            }
        }

        async Task<bool> LoadFromFileAsync(string filePath, bool isRecovery)
        {
            SaveFile? saveFile;
            try
            {
                string json = await File.ReadAllTextAsync(filePath);
                saveFile = JsonSerializer.Deserialize<SaveFile>(json, SaveOptions);
                if (saveFile == null) throw new InvalidDataException("The file is empty.");
            }
            catch (Exception ex)
            {
                await _dialogs.ShowAsync(new MessageBoxOptions
                {
                    Title = "Load failed",
                    Message = $"Could not load project:\n{ex.Message}",
                    Icon = MessageBoxIcon.Error
                });
                return false;
            }

            var shapes = (saveFile.Shapes ?? new()).Where(s => s != null).ToList();
            MigrateShapes(shapes, saveFile.Version);

            Select(null);
            selectionHistory.Clear();
            ClearGcodePreview();

            var settings = AppSettings.Current;
            float bw = saveFile.BedWidth > 0 ? saveFile.BedWidth : (float)settings.DefaultBedWidth;
            float bh = saveFile.BedHeight > 0 ? saveFile.BedHeight : (float)settings.DefaultBedHeight;
            BedWidth.Text = Fmt(bw);
            BedHeight.Text = Fmt(bh);
            CommitBedSize();   // sizes and positions the plate and its border

            origin = string.IsNullOrEmpty(saveFile.Origin) ? "OriginTopLeft" : saveFile.Origin;
            if (FindName(origin) is RadioButton rb) rb.IsChecked = true;

            SetSpeeds(saveFile.DrawFeed, saveFile.TravelFeed);

            ShapeObjects.Clear();
            ShapeObjects.AddRange(shapes);

            EditorMode(true);
            UpdateExportButton();
            CommitState();
            RequestRedraw();

            if (isRecovery)
            {
                savePath = null;
                currentFile = null;
                SetDirty(true);
            }
            else
            {
                savePath = filePath;
                currentFile = filePath;
                SetDirty(false);
            }

            return true;
        }

        // ============================================================ AUTOSAVE RECOVERY

        public void ConfigureAutoSave()
        {
            var s = AppSettings.Current;
            if (!s.AutoSaveEnabled)
            {
                _autoSaveTimer?.Stop();
                return;
            }

            if (_autoSaveTimer == null)
            {
                _autoSaveTimer = new DispatcherTimer();
                _autoSaveTimer.Tick += async (_, _) => await AutoSaveRecoveryAsync();
            }

            _autoSaveTimer.Interval = TimeSpan.FromMinutes(Math.Max(1, s.AutoSaveIntervalMinutes));
            if (!_autoSaveTimer.IsEnabled)
                _autoSaveTimer.Start();
        }

        async Task AutoSaveRecoveryAsync()
        {
            if (_isAutoSaving || !isDirty || ShapeObjects.Count == 0) return;

            _isAutoSaving = true;
            try
            {
                string json = JsonSerializer.Serialize(CreateSaveSnapshot(), SaveOptions);
                Directory.CreateDirectory(Path.GetDirectoryName(RecoveryFilePath)!);

                string temp = RecoveryFilePath + ".tmp";
                await File.WriteAllTextAsync(temp, json);
                File.Move(temp, RecoveryFilePath, overwrite: true);
            }
            catch
            {
                // Ignore background autosave failures so user workflow is never interrupted
            }
            finally
            {
                _isAutoSaving = false;
            }
        }

        public async Task CheckAutoSaveRecoveryAsync()
        {
            if (!File.Exists(RecoveryFilePath)) return;

            var result = await _dialogs.ShowAsync(new MessageBoxOptions
            {
                Title = "Recover unsaved project",
                Message = "PlotterTool found an autosaved recovery copy from a previous session. Do you want to restore it?",
                Icon = MessageBoxIcon.Question,
                CustomButtons =
                [
                    new() { Text = "Restore", Result = MessageBoxResult.Yes, Style = ButtonStyle.Primary, IsDefault = true },
                    new() { Text = "Discard", Result = MessageBoxResult.No }
                ]
            });

            if (result == MessageBoxResult.Yes)
            {
                await LoadFromFileAsync(RecoveryFilePath, isRecovery: true);
            }

            ClearAutoSaveRecovery();
        }

        public void ClearAutoSaveRecovery()
        {
            try
            {
                if (File.Exists(RecoveryFilePath))
                    File.Delete(RecoveryFilePath);
            }
            catch { }
        }

        // Converts shapes saved by older versions of the app
        private static void MigrateShapes(List<ShapeObject> shapes, int version)
        {
            foreach (var s in shapes)
            {
                // Missing lists in hand-edited or very old files
                s.points ??= new();
                s.Holes ??= new();

                // Version 0/1 had FillMode { None, Scanline, Concentric } saved as numbers.
                // Crosshatch was then inserted at 2, so an old "2" means Concentric.
                if (version < 2 && (int)s.Fill == 2)
                    s.Fill = FillMode.Concentric;
            }
        }

        async Task<bool> ConfirmDiscardChangesAsync()
        {
            if (!isDirty) return true;

            var name = currentFile == null ? "Untitled" : Path.GetFileName(currentFile);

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

        void SetDirty(bool value)
        {
            isDirty = value;
            UpdateTitle();
        }

        void UpdateTitle()
        {
            var name = currentFile == null ? "Untitled" : Path.GetFileName(currentFile);
            Title = $"{(isDirty ? "● " : "")}{name} - PlotterTool";
        }
    }
}