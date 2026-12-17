using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.Core.Domain.GCode;
using PlotterTool.UI.Input;
using PlotterTool.UI.Rendering;
using PlotterTool.UI.ViewModels;
using SkiaSharp;

namespace PlotterTool.UI.Views.Controls.Workspace;

public partial class WorkspaceCanvas : UserControl
{
    private InputHandler? _inputHandler;
    private MainViewModel? _viewModel;

    public WorkspaceCanvas()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _viewModel = DataContext as MainViewModel;
        if (_viewModel == null) return;

        // Initialize input handler
        var viewMatrix = _viewModel.GetViewMatrix();
        viewMatrix.TryInvert(out var invMatrix);
        _inputHandler = new InputHandler(
            _viewModel.Shapes.ToList(),
            p => invMatrix.MapPoint(new SKPoint((float)p.X, (float)p.Y)),
            InvalidateVisual);
        _inputHandler.SelectionChanged += s => OnSelectionChanged(s, EventArgs.Empty);
        _inputHandler.ViewChanged += (panX, panY) => OnViewChanged(panX, panY);

        // Wire up view models to child controls
        ShapeLayer.SetViewModel(_viewModel);
        GCodeLayer.SetViewModel(_viewModel);
        GridLayer.SetViewModel(_viewModel);

        // Wire up view model events
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.Shapes.CollectionChanged += (s, e) => InvalidateVisual();

        // Initial render
        UpdateBuildPlate();
        InvalidateVisual();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_inputHandler != null)
        {
            _inputHandler.SelectionChanged -= s => OnSelectionChanged(s, EventArgs.Empty);
            _inputHandler.ViewChanged -= (panX, panY) => OnViewChanged(panX, panY);
            _inputHandler = null;
        }

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.MachineBedWidth):
            case nameof(MainViewModel.MachineBedHeight):
            case nameof(MainViewModel.ShowGrid):
                UpdateBuildPlate();
                InvalidateVisual();
                break;
            case nameof(MainViewModel.CurrentMode):
                UpdateModeVisuals();
                break;
            case nameof(MainViewModel.GCodeResult):
                UpdateGCodeLayer();
                break;
        }
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        StatusBar.UpdateSelection(_viewModel?.SelectedShapes.Count ?? 0);
        InvalidateVisual();
    }

    private void OnViewChanged(double panX, double panY)
    {
        StatusBar.UpdateView(_viewModel?.Zoom ?? 1.0, panX, panY);
        UpdateBuildPlate();
        InvalidateVisual();
    }

    private void OnModeToggleRequested(object? sender, EventArgs e)
    {
        if (_viewModel != null)
        {
            _viewModel.ToggleModeCommand.Execute(null);
        }
    }

    private void OnFitSelectionRequested(object? sender, EventArgs e)
    {
        if (_viewModel != null)
        {
            _viewModel.FitSelectionCommand.Execute(null);
        }
    }

    private void UpdateBuildPlate()
    {
        if (_viewModel == null) return;

        var width = _viewModel.MachineBedWidth;
        var height = _viewModel.MachineBedHeight;
        var zoom = _viewModel.Zoom;
        var panX = _viewModel.PanX;
        var panY = _viewModel.PanY;

        BuildPlate.Width = width * zoom;
        BuildPlate.Height = height * zoom;

        // Center the build plate
        var canvasCenterX = CanvasGrid.ActualWidth / 2;
        var canvasCenterY = CanvasGrid.ActualHeight / 2;
        var plateCenterX = canvasCenterX + panX;
        var plateCenterY = canvasCenterY + panY;

        Canvas.SetLeft(BuildPlate, plateCenterX - BuildPlate.Width / 2);
        Canvas.SetTop(BuildPlate, plateCenterY - BuildPlate.Height / 2);
    }

    private void UpdateModeVisuals()
    {
        if (_viewModel == null) return;

        var isGCodeMode = _viewModel.CurrentMode == EditorMode.GCode;
        GCodeLayer.Visibility = isGCodeMode ? Visibility.Visible : Visibility.Collapsed;
        ShapeLayer.Visibility = isGCodeMode ? Visibility.Collapsed : Visibility.Visible;
        GridLayer.Visibility = _viewModel.ShowGrid ? Visibility.Visible : Visibility.Collapsed;

        HintBar.UpdateForMode(_viewModel.CurrentMode);
        Sidebar.UpdateForMode(_viewModel.CurrentMode);
    }

    private void UpdateGCodeLayer()
    {
        if (_viewModel?.GCodeResult != null && _viewModel.CurrentMode == EditorMode.GCode)
        {
            GCodeLayer.UpdateGCode(_viewModel.GCodeResult);
        }
    }

    public void InvalidateVisual()
    {
        ShapeLayer.Invalidate();
        GCodeLayer.Invalidate();
        GridLayer.Invalidate();
    }
}