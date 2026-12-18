using System.IO;
using System.Text.Json;

namespace PlotterTool.src.Modules.MainWindow
{
    public class AppSettings
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        // Appearance
        public string Mode { get; set; } = "Dark";
        public string PrimaryColor { get; set; } = "#FF5722";
        public string SecondaryColor { get; set; } = "#03A9F4";
        public string CanvasColor { get; set; } = "";
        public string ShapeColor { get; set; } = "";
        public string SelectionColor { get; set; } = "";
        public bool AntiAlias { get; set; } = true;
        public bool ShowGridOnStart { get; set; } = true;
        public int HandleSize { get; set; } = 8;

        // Editor
        public bool SnapByDefault { get; set; } = true;
        public double SnapDistance { get; set; } = 1.0;
        public double ZoomSpeed { get; set; } = 1.0;
        public int UndoSteps { get; set; } = 50;
        public bool ConfirmBeforeClear { get; set; } = true;
        public bool AutoSaveEnabled { get; set; } = true;
        public int AutoSaveIntervalMinutes { get; set; } = 5;

        // Machine
        public double DefaultBedWidth { get; set; } = 200.0;
        public double DefaultBedHeight { get; set; } = 200.0;
        public double DefaultDrawSpeed { get; set; } = 1500.0;
        public double DefaultTravelSpeed { get; set; } = 3000.0;
        public int DefaultBaudRate { get; set; } = 115200;
        public bool AutoConnectLastPort { get; set; } = false;
        public string DefaultPenUpCommand { get; set; } = "G01 Z0";
        public string DefaultPenDownCommand { get; set; } = "G01 Z-5";

        // G-code
        public int GcodeDecimals { get; set; } = 3;
        public bool IncludeGcodeComments { get; set; } = true;
        public bool OptimizePathOrder { get; set; } = true;
        public string CustomHeader { get; set; } = "";
        public string CustomFooter { get; set; } = "";
        public double ImageImportMargin { get; set; } = 5.0;

        public static AppSettings Current { get; private set; } = Load();
        public static event Action? Changed;
        public static void RaiseChanged() => Changed?.Invoke();

        static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PlotterTool", "settings.json");

        static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings();
            }
            catch { }

            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
            }
            catch { }

            RaiseChanged();
        }

        public static void ResetToDefaults()
        {
            Current = new AppSettings();
            Current.Save();
        }
    }
}