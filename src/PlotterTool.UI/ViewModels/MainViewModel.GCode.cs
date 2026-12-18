using PlotterTool.Core.Application.Services;
using PlotterTool.Core.Domain.GCode;
using PlotterTool.Core.Domain.Serialization;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.Core.Infrastructure.Serial;
using System.IO;
using System.Threading.Tasks;
using System.Windows;

namespace PlotterTool.UI.ViewModels;

/// <summary>
/// G-code-relaterade properties och metoder för MainViewModel.
/// </summary>
public partial class MainViewModel
{
    public GCodeResult? GCodeResult { get; private set; }
    public bool IsGeneratingGCode { get; private set; }

    private bool _showDrawPaths = true;
    public bool ShowDrawPaths { get => _showDrawPaths; set => SetField(ref _showDrawPaths, value); }

    private bool _showTravelPaths = true;
    public bool ShowTravelPaths { get => _showTravelPaths; set => SetField(ref _showTravelPaths, value); }

    private bool _showPen = true;
    public bool ShowPen { get => _showPen; set => SetField(ref _showPen, value); }

    private async Task GenerateGCodeAsync()
    {
        IsGeneratingGCode = true;
        StatusText = "Generating G-code...";
        OnPropertyChanged(nameof(IsGeneratingGCode));
        OnPropertyChanged(nameof(StatusText));

        var settings = new GCodeSettings
        {
            BedWidth = (float)MachineBedWidth,
            BedHeight = (float)MachineBedHeight,
            DrawFeed = (float)DrawFeedRate,
            TravelFeed = (float)TravelFeedRate,
            PenUpCmd = PenUpCommand,
            PenDownCmd = PenDownCommand,
            Origin = OriginCorner
        };

        GCodeResult = await GCodeAsync.GenerateAsync(Shapes, settings);
        IsGeneratingGCode = false;
        StatusText = $"G-code generated: {GCodeResult.TotalLines} lines";
        OnPropertyChanged(nameof(GCodeResult));
        OnPropertyChanged(nameof(IsGeneratingGCode));
        OnPropertyChanged(nameof(StatusText));

        // Auto-switch to G-code mode
        CurrentMode = EditorMode.GCode;
    }

    private void ExportGCode()
    {
        if (GCodeResult == null) return;

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "G-code (*.gcode;*.nc;*.tap)|*.gcode;*.nc;*.tap",
            DefaultExt = ".gcode"
        };
        if (dialog.ShowDialog() == true)
        {
            try
            {
                GCodeExport.SaveToFile(GCodeResult, dialog.FileName);
                StatusText = "G-code exported";
            }
            catch (Exception ex)
            {
                StatusText = $"Export failed: {ex.Message}";
            }
        }
    }
}
