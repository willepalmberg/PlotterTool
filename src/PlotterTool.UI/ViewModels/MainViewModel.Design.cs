using SkiaSharp;

namespace PlotterTool.UI.ViewModels;

/// <summary>
/// Design-relaterade properties för MainViewModel (grid, fyllning, vy).
/// </summary>
public partial class MainViewModel
{
    private bool _showGrid = true;
    public bool ShowGrid { get => _showGrid; set => SetField(ref _showGrid, value); }

    private float _gridSize = 10f;
    public float GridSize { get => _gridSize; set => SetField(ref _gridSize, value); }

    private int _gridDivisions = 10;
    public int GridDivisions { get => _gridDivisions; set => SetField(ref _gridDivisions, value); }

    private SKColor _gridMinorColor = new SKColor(0x33, 0x33, 0x33);
    public SKColor GridMinorColor { get => _gridMinorColor; set => SetField(ref _gridMinorColor, value); }

    private SKColor _gridMajorColor = new SKColor(0x44, 0x44, 0x44);
    public SKColor GridMajorColor { get => _gridMajorColor; set => SetField(ref _gridMajorColor, value); }

    private bool _showFills = true;
    public bool ShowFills { get => _showFills; set => SetField(ref _showFills, value); }
}
