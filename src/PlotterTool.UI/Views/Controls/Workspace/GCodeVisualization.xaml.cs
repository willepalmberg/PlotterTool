using System.Windows;
using System.Windows.Controls;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;
using PlotterTool.Core.Domain.GCode;
using PlotterTool.UI.Rendering;
using PlotterTool.UI.ViewModels;

namespace PlotterTool.UI.Views.Controls.Workspace;

public partial class GCodeVisualization : UserControl
{
    private readonly SKElement _skElement;
    private GCodeResult? _gcodeResult;
    private readonly GCodeRenderer _gcodeRenderer = new();
    private MainViewModel? _viewModel;

    public GCodeVisualization()
    {
        InitializeComponent();
        _skElement = new SKElement();
        _skElement.PaintSurface += OnPaintSurface;
        SkiaContainer.Child = _skElement;
    }

    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        if (_viewModel == null || _gcodeResult == null) return;

        var canvas = e.Surface.Canvas;
        canvas.Clear();

        // Apply view transform
        var matrix = _viewModel.GetViewMatrix();
        canvas.SetMatrix(matrix);

        _gcodeRenderer.Draw(canvas, _gcodeResult, _viewModel.ShowDrawPaths, _viewModel.ShowTravelPaths, _viewModel.ShowPen);
    }

    public void UpdateGCode(GCodeResult result)
    {
        _gcodeResult = result;
        _skElement.InvalidateVisual();
    }

    public void SetViewModel(MainViewModel viewModel)
    {
        _viewModel = viewModel;
    }

    public void Invalidate()
    {
        _skElement.InvalidateVisual();
    }
}