using Dark.Net;
using FluentDialogs.Abstractions;
using FluentDialogs.Enums;
using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DarkNetTheme = Dark.Net.Theme;   // MaterialDesignThemes.Wpf also has a Theme type

namespace PlotterTool
{
    public static class ThemeService
    {
        public static bool IsDark(AppSettings s) => s.Mode switch
        {
            "Light" => false,
            "Dark" => true,
            _ => !WindowsUsesLightTheme()
        };

        private static bool WindowsUsesLightTheme()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return key?.GetValue("AppsUseLightTheme") is not int v || v != 0;
            }
            catch { return true; }
        }

        private static Color ParseColor(string hex) => (Color)ColorConverter.ConvertFromString(hex);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        // Safe on windows that are already open (unlike Dark.Net's SetWindowThemeWpf)
        public static void SetTitleBarDark(Window w, bool dark)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;               // window not created yet
            int v = dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20, ref v, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE
        }

        public static void Apply(AppSettings s)
        {
            bool dark = IsDark(s);
            var primary = ParseColor(s.PrimaryColor);
            var secondary = ParseColor(s.SecondaryColor);

            // Material Design
            var palette = new PaletteHelper();
            var theme = palette.GetTheme();
            theme.SetBaseTheme(dark ? BaseTheme.Dark : BaseTheme.Light);
            theme.SetPrimaryColor(primary);
            theme.SetSecondaryColor(secondary);
            palette.SetTheme(theme);

            // Colours the XAML uses that Material Design doesn't provide
            var res = Application.Current.Resources;
            SolidColorBrush B(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

            res["WorkspaceBrush"] = B(dark ? "#191919" : "#E6E6E6");   // canvas behind the plate
            res["OverlayBrush"] = B(dark ? "#7F000000" : "#B3FFFFFF"); // playback slider backdrop
            res["ChipBrush"] = B(dark ? "#000000" : "#D0D0D0");     // key hint chips
            res["ChipTextBrush"] = B(dark ? "#FFFFFF" : "#212121");     // text on those chips

            // Process-wide theme (context menus, scrollbars, etc.)
            DarkNet.Instance.SetCurrentProcessTheme(
                s.Mode == "Light" ? DarkNetTheme.Light
                : s.Mode == "System" ? DarkNetTheme.Auto
                : DarkNetTheme.Dark);

            // Title bars of windows that are already open
            if (Application.Current != null)
                foreach (Window w in Application.Current.Windows)
                    SetTitleBarDark(w, dark);

            // FluentDialogs (message boxes)
            try
            {
                var fluent = App.Services.GetRequiredService<IFluentDialogThemeService>();
                fluent.ApplyPreset(dark ? MessageBoxTheme.Dark : MessageBoxTheme.Light);
                fluent.SetAccentColor(primary);
            }
            catch { /* services not ready yet */ }

            AppSettings.RaiseChanged();
        }
    }
}