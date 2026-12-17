using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using PlotterTool.Core.Domain.GCode;

namespace PlotterTool.Core.Domain.Serialization
{
    /// <summary>
    /// Applikationsinställningar - sparas till JSON.
    /// </summary>
    public class AppSettings : INotifyPropertyChanged
    {
        private static AppSettings? _current;
        public static AppSettings Current => _current ??= Load();

        public static event Action? Changed;

        // Canvas
        private string _canvasColor = "#1e1e1e";
        public string CanvasColor { get => _canvasColor; set { if (SetField(ref _canvasColor, value)) OnChanged(); } }

        private bool _showGridOnStart = true;
        public bool ShowGridOnStart { get => _showGridOnStart; set { if (SetField(ref _showGridOnStart, value)) OnChanged(); } }

        private float _gridSize = 10f;
        public float GridSize { get => _gridSize; set { if (SetField(ref _gridSize, value)) OnChanged(); } }

        private int _gridDivisions = 10;
        public int GridDivisions { get => _gridDivisions; set { if (SetField(ref _gridDivisions, value)) OnChanged(); } }

        // Machine
        private float _bedWidth = 200f;
        public float BedWidth { get => _bedWidth; set { if (SetField(ref _bedWidth, value)) OnChanged(); } }
        public float MachineBedWidth { get => _bedWidth; set { if (SetField(ref _bedWidth, value)) OnChanged(); } }

        private float _bedHeight = 200f;
        public float BedHeight { get => _bedHeight; set { if (SetField(ref _bedHeight, value)) OnChanged(); } }
        public float MachineBedHeight { get => _bedHeight; set { if (SetField(ref _bedHeight, value)) OnChanged(); } }

        private float _drawFeed = 1000f;
        public float DrawFeed { get => _drawFeed; set { if (SetField(ref _drawFeed, value)) OnChanged(); } }
        public float DrawFeedRate { get => _drawFeed; set { if (SetField(ref _drawFeed, value)) OnChanged(); } }

        private float _travelFeed = 3000f;
        public float TravelFeed { get => _travelFeed; set { if (SetField(ref _travelFeed, value)) OnChanged(); } }
        public float TravelFeedRate { get => _travelFeed; set { if (SetField(ref _travelFeed, value)) OnChanged(); } }

        private string _penUpCmd = "M3 S0";
        public string PenUpCmd { get => _penUpCmd; set { if (SetField(ref _penUpCmd, value)) OnChanged(); } }
        public string PenUpCommand { get => _penUpCmd; set { if (SetField(ref _penUpCmd, value)) OnChanged(); } }

        private string _penDownCmd = "M3 S255";
        public string PenDownCmd { get => _penDownCmd; set { if (SetField(ref _penDownCmd, value)) OnChanged(); } }
        public string PenDownCommand { get => _penDownCmd; set { if (SetField(ref _penDownCmd, value)) OnChanged(); } }

        private OriginCorner _origin = OriginCorner.BottomLeft;
        public OriginCorner Origin { get => _origin; set { if (SetField(ref _origin, value)) OnChanged(); } }
        public OriginCorner OriginCorner { get => _origin; set { if (SetField(ref _origin, value)) OnChanged(); } }

        // Jog
        private float _jogStep = 10f;
        public float JogStep { get => _jogStep; set { if (SetField(ref _jogStep, value)) OnChanged(); } }

        private float _jogFeedRate = 1000f;
        public float JogFeedRate { get => _jogFeedRate; set { if (SetField(ref _jogFeedRate, value)) OnChanged(); } }

        // Serial
        private string _portName = "";
        public string PortName { get => _portName; set { if (SetField(ref _portName, value)) OnChanged(); } }

        private int _baudRate = 115200;
        public int BaudRate { get => _baudRate; set { if (SetField(ref _baudRate, value)) OnChanged(); } }

        // Advanced
        private int _undoSteps = 50;
        public int UndoSteps { get => _undoSteps; set { if (SetField(ref _undoSteps, value)) OnChanged(); } }

        private bool _autoSaveEnabled = true;
        public bool AutoSaveEnabled { get => _autoSaveEnabled; set { if (SetField(ref _autoSaveEnabled, value)) OnChanged(); } }

        private int _autoSaveIntervalMinutes = 5;
        public int AutoSaveIntervalMinutes { get => _autoSaveIntervalMinutes; set { if (SetField(ref _autoSaveIntervalMinutes, value)) OnChanged(); } }

        private string _theme = "Dark";
        public string Theme { get => _theme; set { if (SetField(ref _theme, value)) OnChanged(); } }

        private void OnChanged() => Changed?.Invoke();

        protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        // Persistence
        private static readonly string SettingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PlotterTool", "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    var loaded = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json);
                    if (loaded != null) return loaded;
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                var dir = Path.GetDirectoryName(SettingsPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var json = System.Text.Json.JsonSerializer.Serialize(this, new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = true
                });
                File.WriteAllText(SettingsPath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex}");
            }
        }
    }
}