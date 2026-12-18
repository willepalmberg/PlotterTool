using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SkiaSharp;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.Core.Domain.GCode;
using PlotterTool.UI.Input;
using PlotterTool.UI.ViewModels;

namespace PlotterTool.UI.Views.Controls.Workspace;

public partial class WorkspaceCanvas : UserControl
{
    private InputHandler? _inputHandler;
    private MainViewModel? _viewModel;

    public WorkspaceCanvas()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        DataContextChanged += OnDataContextChanged;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        InitializeViewModel(DataContext as MainViewModel);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        InitializeViewModel(DataContext as MainViewModel);
    }

    private void InitializeViewModel(MainViewModel? viewModel)
    {
        if (_viewModel != null || viewModel == null) return;
        _viewModel = viewModel;

        // Input handler använder ViewModel-formlistan direkt så att
        // tillägg/borttag speglas i UI-collectionen.
        _inputHandler = new InputHandler(
            _viewModel.Shapes,
            p => new SKPoint(
                (float)((p.X - _viewModel.PanX) / _viewModel.Zoom),
                (float)((p.Y - _viewModel.PanY) / _viewModel.Zoom)),
            RequestRedraw);

        _inputHandler.SelectionChanged += InputHandler_SelectionChanged;
        _inputHandler.MultiSelectionChanged += InputHandler_MultiSelectionChanged;
        _inputHandler.ViewChanged += InputHandler_ViewChanged;
        _inputHandler.ZoomChanged += InputHandler_ZoomChanged;
        _inputHandler.HoverChanged += InputHandler_HoverChanged;
        _inputHandler.CursorChanged += c => ShapeLayer.Cursor = c;

        // Vanliga WPF-mus-event på ShapeLayer (SKElement bubblar upp dem)
        ShapeLayer.MouseDown += ShapeLayer_MouseDown;
        ShapeLayer.MouseMove += ShapeLayer_MouseMove;
        ShapeLayer.MouseUp += ShapeLayer_MouseUp;
        ShapeLayer.MouseWheel += ShapeLayer_MouseWheel;

        // Koppla ViewModel till alla undernivå-kontroller
        ShapeLayer.SetViewModel(_viewModel);
        GCodeLayer.SetViewModel(_viewModel);
        GridLayer.SetViewModel(_viewModel);
        Sidebar.SetViewModel(_viewModel);

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.Shapes.CollectionChanged += (s, e) => RequestRedraw();

        UpdateBuildPlate();
        UpdateModeVisuals();
        RequestRedraw();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_inputHandler != null)
        {
            _inputHandler.SelectionChanged -= InputHandler_SelectionChanged;
            _inputHandler.MultiSelectionChanged -= InputHandler_MultiSelectionChanged;
            _inputHandler.ViewChanged -= InputHandler_ViewChanged;
            _inputHandler.ZoomChanged -= InputHandler_ZoomChanged;
            _inputHandler.HoverChanged -= InputHandler_HoverChanged;
            _inputHandler.CursorChanged -= c => ShapeLayer.Cursor = c;
            _inputHandler = null;
        }

        ShapeLayer.MouseDown -= ShapeLayer_MouseDown;
        ShapeLayer.MouseMove -= ShapeLayer_MouseMove;
        ShapeLayer.MouseUp -= ShapeLayer_MouseUp;
        ShapeLayer.MouseWheel -= ShapeLayer_MouseWheel;

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.Shapes.CollectionChanged -= (s, e) => RequestRedraw();
            _viewModel = null;
        }
    }

    // ========================================================================
    // Mus-event vidarebefordras till InputHandler
    // ========================================================================

    private void ShapeLayer_MouseDown(object sender, MouseButtonEventArgs e)
        => _inputHandler?.OnMouseDown(sender, e);

    private void ShapeLayer_MouseMove(object sender, MouseEventArgs e)
        => _inputHandler?.OnMouseMove(sender, e);

    private void ShapeLayer_MouseUp(object sender, MouseButtonEventArgs e)
        => _inputHandler?.OnMouseUp(sender, e);

    private void ShapeLayer_MouseWheel(object sender, MouseWheelEventArgs e)
        => _inputHandler?.OnMouseWheel(sender, e);

    // ========================================================================
    // InputHandler-events
    // ========================================================================

    private void InputHandler_SelectionChanged(ShapeObject? shape)
        => SyncSelection(shape is null ? null : new List<ShapeObject> { shape });

    private void InputHandler_MultiSelectionChanged(List<ShapeObject> shapes)
        => SyncSelection(shapes);

    private void SyncSelection(List<ShapeObject>? selection)
    {
        if (_viewModel == null) return;

        _viewModel.SelectedShapes.Clear();
        if (selection != null)
        {
            foreach (var s in selection)
                _viewModel.SelectedShapes.Add(s);
        }

        StatusBar.UpdateSelection(_viewModel.SelectedShapes.Count);
        RequestRedraw();
    }

    private void InputHandler_ViewChanged(double panX, double panY)
    {
        if (_viewModel == null) return;

        _viewModel.PanX += panX;
        _viewModel.PanY += panY;

        StatusBar.UpdateView(_viewModel.Zoom, _viewModel.PanX, _viewModel.PanY);
        UpdateBuildPlate();
        RequestRedraw();
    }

    private void InputHandler_ZoomChanged(double factor, Point mouseScreenPos)
    {
        if (_viewModel == null) return;

        var zoom = _viewModel.Zoom;

        // Zooma så att världspunkten under musen stannar kvar under musen
        _viewModel.PanX = _viewModel.PanX - (mouseScreenPos.X / zoom) * (1.0 - 1.0 / factor);
        _viewModel.PanY = _viewModel.PanY - (mouseScreenPos.Y / zoom) * (1.0 - 1.0 / factor);
        _viewModel.Zoom = zoom * factor;

        StatusBar.UpdateView(_viewModel.Zoom, _viewModel.PanX, _viewModel.PanY);
        UpdateBuildPlate();
        RequestRedraw();
    }

    private void InputHandler_HoverChanged(ShapeObject? shape)
    {
        if (_viewModel == null) return;

        foreach (var s in _viewModel.Shapes)
            if (s != shape && s.IsHovered)
                s.IsHovered = false;

        if (shape != null)
            shape.IsHovered = true;

        RequestRedraw();
    }

    // ========================================================================
    // ViewModel property changes
    // ========================================================================

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.MachineBedWidth):
            case nameof(MainViewModel.MachineBedHeight):
            case nameof(MainViewModel.ShowGrid):
                UpdateBuildPlate();
                RequestRedraw();
                break;

            case nameof(MainViewModel.CurrentMode):
                UpdateModeVisuals();
                break;

            case nameof(MainViewModel.GCodeResult):
                UpdateGCodeLayer();
                break;
        }
    }

    // ========================================================================
    // Visuella uppdateringar
    // ========================================================================

    private void UpdateBuildPlate()
    {
        if (_viewModel == null) return;

        var width = _viewModel.MachineBedWidth;
        var height = _viewModel.MachineBedHeight;
        var zoom = _viewModel.Zoom;

        BuildPlate.Width = width * zoom;
        BuildPlate.Height = height * zoom;

        // Centrera byggplattan i mitten av arbetsytan, förskjuten av panorering
        var canvasCenterX = CanvasGrid.ActualWidth / 2.0;
        var canvasCenterY = CanvasGrid.ActualHeight / 2.0;
        var plateCenterX = canvasCenterX + _viewModel.PanX;
        var plateCenterY = canvasCenterY + _viewModel.PanY;

        Canvas.SetLeft(BuildPlate, plateCenterX - BuildPlate.Width / 2.0);
        Canvas.SetTop(BuildPlate, plateCenterY - BuildPlate.Height / 2.0);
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
        StatusBar.UpdateMode(_viewModel.CurrentMode);
    }

    private void UpdateGCodeLayer()
    {
        if (_viewModel == null) return;

        if (_viewModel.CurrentMode == EditorMode.GCode && _viewModel.GCodeResult is { } result)
            GCodeLayer.UpdateGCode(result);
    }

    private void RequestRedraw()
    {
        ShapeLayer.Invalidate();
        GCodeLayer.Invalidate();
        GridLayer.Invalidate();
    }

    public void Redraw()
    {
        RequestRedraw();
    }
}
