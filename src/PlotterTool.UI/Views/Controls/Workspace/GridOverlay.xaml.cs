using System.Windows;
using System.Windows.Controls;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;
using PlotterTool.UI.Rendering;
using PlotterTool.UI.ViewModels;

namespace PlotterTool.UI.Views.Controls.Workspace;

public partial class GridOverlay : UserControl
{
    private readonly SKElement _skElement;
    private readonly GridRenderer _gridRenderer = new();
    private MainViewModel? _viewModel;

    public GridOverlay()
    {
        InitializeComponent();
        _skElement = new SKElement();
        _skElement.PaintSurface += OnPaintSurface;
        SkiaContainer.Child = _skElement;
    }

    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        if (_viewModel == null) return;

        var canvas = e.Surface.Canvas;
        canvas.Clear();

        var matrix = _viewModel.GetViewMatrix();
        canvas.SetMatrix(matrix);

        _gridRenderer.Draw(canvas, (float)_viewModel.MachineBedWidth, (float)_viewModel.MachineBedHeight,
            _viewModel.GridSize, _viewModel.GridDivisions, _viewModel.GridMinorColor, _viewModel.GridMajorColor);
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