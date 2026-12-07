using System.IO;
using System.Text.Json;

namespace PlotterTool
{
    public class AppSettings
    {
        public string Mode { get; set; } = "Dark";            // Light, Dark or System
        public string PrimaryColor { get; set; } = "#FF5722";
        public string SecondaryColor { get; set; } = "#03A9F4";
        public bool AntiAlias { get; set; } = true;

        public static AppSettings Current { get; private set; } = Load();

        // Raised after any setting changes, so the canvas can redraw
        public static event Action? Changed;
        public static void RaiseChanged() => Changed?.Invoke();

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PlotterTool", "settings.json");

        private static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
            catch { /* corrupt file: fall back to defaults */ }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
            }
            catch { /* not worth interrupting the user over */ }
        }

        public static void ResetToDefaults() => Current = new AppSettings();
    }
}