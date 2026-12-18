using Dark.Net;
using FluentDialogs.Abstractions;
using FluentDialogs.Enums;
using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using PlotterTool.src.Modules.MainWindow;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DarkNetTheme = Dark.Net.Theme;   // MaterialDesignThemes.Wpf also has a Theme type

namespace PlotterTool.Modules.Themes
{
    public static class ThemeService
    {
        // The settings that were last applied (may be a preview copy from the settings window,
        // not necessarily AppSettings.Current). The canvas reads its colours from this.
        public static AppSettings Applied { get; private set; } = AppSettings.Current;

        static bool _watchingSystem;
        static bool? _lastSystemDark;

        public static bool IsDark(AppSettings s) => (s.Mode ?? "").ToLowerInvariant() switch
        {
            "light" => false,
            "dark" => true,
            _ => !WindowsUsesLightTheme()
        };

        static DarkNetTheme ToDarkNet(AppSettings s) => (s.Mode ?? "").ToLowerInvariant() switch
        {
            "light" => DarkNetTheme.Light,
            "dark" => DarkNetTheme.Dark,
            _ => DarkNetTheme.Auto
        };

        static bool WindowsUsesLightTheme()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");

                return key?.GetValue("AppsUseLightTheme") is not int v || v != 0;
            }
            catch { return true; }
        }

        // A bad hex string in settings.json must not crash theming
        static Color ParseColor(string? hex, string fallback)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(hex))
                    return (Color)ColorConverter.ConvertFromString(hex);
            }
            catch { }

            return (Color)ColorConverter.ConvertFromString(fallback);
        }

        public static Color Primary(AppSettings s) => ParseColor(s.PrimaryColor, "#FF5722");

        public static Color Secondary(AppSettings s) => ParseColor(s.SecondaryColor, "#03A9F4");

        public static Color Canvas(AppSettings s) =>
            ParseColor(s.CanvasColor, IsDark(s) ? "#191919" : "#E6E6E6");

        public static Color Shape(AppSettings s) =>
            ParseColor(s.ShapeColor, IsDark(s) ? "#00FFFF" : "#006E8C");

        public static Color Selection(AppSettings s) =>
            string.IsNullOrWhiteSpace(s.SelectionColor)
                ? Primary(s)
                : ParseColor(s.SelectionColor, s.PrimaryColor);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static void SetTitleBarDark(Window w, bool dark)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            var v = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref v, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE
        }

        // Call from every window's constructor. SourceInitialized fires once the HWND exists
        // but before the window is shown, so the title bar is correct from the first frame.
        public static void Attach(Window w)
        {
            w.SourceInitialized += (_, _) => SetTitleBarDark(w, IsDark(Applied));
        }

        public static void Apply(AppSettings s)
        {
            var app = Application.Current;
            if (app == null) return;

            if (!app.Dispatcher.CheckAccess())
            {
                app.Dispatcher.Invoke(() => Apply(s));
                return;
            }

            Applied = s;
            WatchSystemTheme();

            var dark = IsDark(s);
            var primary = Primary(s);
            var secondary = Secondary(s);

            // Material Design
            var palette = new PaletteHelper();
            var theme = palette.GetTheme();
            theme.SetBaseTheme(dark ? BaseTheme.Dark : BaseTheme.Light);
            theme.SetPrimaryColor(primary);
            theme.SetSecondaryColor(secondary);
            palette.SetTheme(theme);

            // Colours the XAML uses that Material Design doesn't provide
            var res = app.Resources;
            SolidColorBrush B(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

            res["WorkspaceBrush"] = new SolidColorBrush(Canvas(s));
            res["OverlayBrush"] = B(dark ? "#7F000000" : "#B3FFFFFF");
            res["ChipBrush"] = B(dark ? "#000000" : "#D0D0D0");
            res["ChipTextBrush"] = B(dark ? "#FFFFFF" : "#212121");

            // Process-wide theme (context menus, scrollbars, etc.)
            try { DarkNet.Instance.SetCurrentProcessTheme(ToDarkNet(s)); } catch { }

            // Title bars of windows that are already open
            foreach (Window w in app.Windows)
                SetTitleBarDark(w, dark);

            // FluentDialogs (message boxes)
            try
            {
                var fluent = App.Services!.GetRequiredService<IFluentDialogThemeService>();
                fluent.ApplyPreset(dark ? MessageBoxTheme.Dark : MessageBoxTheme.Light);
                fluent.SetAccentColor(primary);
            }
            catch { /* services not ready yet */ }

            AppSettings.RaiseChanged();
        }

        // Re-apply when Windows switches light/dark while Mode == "System"
        static void WatchSystemTheme()
        {
            if (_watchingSystem) return;
            _watchingSystem = true;
            _lastSystemDark = !WindowsUsesLightTheme();

            SystemEvents.UserPreferenceChanged += (_, e) =>
            {
                if (e.Category != UserPreferenceCategory.General) return;
                var nowDark = !WindowsUsesLightTheme();
                if (nowDark == _lastSystemDark) return;
                _lastSystemDark = nowDark;

                Application.Current?.Dispatcher.BeginInvoke(() =>
                {
                    if (IsSystem(Applied)) Apply(Applied);
                });
            };
        }

        static bool IsSystem(AppSettings s) =>
            !string.Equals(s.Mode, "Light", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(s.Mode, "Dark", StringComparison.OrdinalIgnoreCase);
    }
}