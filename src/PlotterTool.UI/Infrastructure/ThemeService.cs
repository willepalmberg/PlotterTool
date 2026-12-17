using System;
using System.Windows;
using System.Windows.Media;
using PlotterTool.Core.Domain.Serialization;

namespace PlotterTool.UI.Infrastructure;

/// <summary>
/// Tema-hantering för applikationen.
/// </summary>
public class ThemeService
{
    private string? _currentTheme;

    public void Attach(Application app)
    {
        // Initialize with saved theme or default
        Apply(AppSettings.Current);
    }

    public void Apply(AppSettings settings)
    {
        if (settings == null) return;

        var themeName = settings.Theme ?? "Dark";
        if (themeName == _currentTheme) return;

        // Apply theme colors directly to application resources
        var resources = Application.Current.Resources;
        resources.MergedDictionaries.Clear();

        if (themeName == "Light")
        {
            resources["WindowBackground"] = "#ffffff";
            resources["ControlBackground"] = "#f0f0f0";
            resources["ControlBorder"] = "#cccccc";
            resources["TextPrimary"] = "#000000";
            resources["TextSecondary"] = "#666666";
            resources["AccentColor"] = "#0078d4";
        }
        else
        {
            resources["WindowBackground"] = "#1e1e1e";
            resources["ControlBackground"] = "#2d2d2d";
            resources["ControlBorder"] = "#444444";
            resources["TextPrimary"] = "#ffffff";
            resources["TextSecondary"] = "#b0b0b0";
            resources["AccentColor"] = "#0078d4";
        }

        _currentTheme = themeName;
    }

    public void ToggleTheme(AppSettings settings)
    {
        settings.Theme = settings.Theme == "Dark" ? "Light" : "Dark";
        Apply(settings);
        settings.Save();
    }
}
