using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.UI.Rendering;
using PlotterTool.UI.ViewModels;

namespace PlotterTool.UI.Views.Controls.Workspace;

public partial class ShapeObjectLayer : UserControl
{
    private readonly SKElement _skElement;
    private readonly ShapeRenderer _shapeRenderer = new();
    private readonly SelectionRenderer _selectionRenderer = new();
    private MainViewModel? _viewModel;

    public ShapeObjectLayer()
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

        // Apply view transform
        var matrix = _viewModel.GetViewMatrix();
        canvas.SetMatrix(matrix);

        // Draw fills first (behind outlines)
        if (_viewModel.ShowFills)
        {
            _shapeRenderer.DrawFills(canvas, _viewModel.Shapes.ToList());
        }

        // Draw shapes
        _shapeRenderer.DrawShapes(canvas, _viewModel.Shapes.ToList());

        // Draw selection handles
        _selectionRenderer.DrawHandles(canvas, _viewModel.Shapes.ToList());

        // Draw selection rectangle
        if (_viewModel.SelectionRect.HasValue)
            _selectionRenderer.DrawSelectionRect(canvas, _viewModel.SelectionRect.Value);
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