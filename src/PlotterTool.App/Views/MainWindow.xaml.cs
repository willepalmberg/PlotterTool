using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;
using Microsoft.Extensions.DependencyInjection;
using MaterialDesignThemes.Wpf;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.UI.Rendering;
using PlotterTool.UI.ViewModels;
using PlotterTool.UI.Views.Dialogs;
using PlotterTool.App;

namespace PlotterTool.App.Views
{
    public partial class MainWindow : Window
    {
        private MainViewModel? _viewModel;
        private readonly ShapeRenderer _shapeRenderer = new();
        private readonly GridRenderer _gridRenderer = new();
        private readonly GCodeRenderer _gcodeRenderer = new();
        private readonly SelectionRenderer _selectionRenderer = new();

        private bool _redrawRequested;
        private bool _needsInitialCenter;

        public MainWindow()
        {
            InitializeComponent();
            CompositionTarget.Rendering += OnRendering;
        }

        private void RequestRedraw()
        {
            _redrawRequested = true;
        }

        private void DoRedraw()
        {
            ShapeObjectLayer.InvalidateVisual();
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            if (!_redrawRequested) return;
            _redrawRequested = false;
            if (_needsInitialCenter)
            {
                TryCenterView();
                _needsInitialCenter = false;
            }
            DoRedraw();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _viewModel = DataContext as MainViewModel;
            if (_viewModel == null)
            {
                _viewModel = App.Services?.GetRequiredService<MainViewModel>();
                DataContext = _viewModel;
            }

            if (_viewModel != null)
            {
                Sidebar.SetViewModel(_viewModel);
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;
                _viewModel.Shapes.CollectionChanged += (s, e) => RequestRedraw();
                UpdateUIFromViewModel();
                RequestRedraw();
                _needsInitialCenter = true;
            }
        }

        private void TryCenterView()
        {
            if (_viewModel == null) return;
            var vw = ShapeObjectLayer.ActualWidth;
            var vh = ShapeObjectLayer.ActualHeight;
            var bw = (double)_viewModel.MachineBedWidth;
            var bh = (double)_viewModel.MachineBedHeight;
            if (vw <= 0 || vh <= 0 || bw <= 0 || bh <= 0) return;
            var z = Math.Min(vw / bw, vh / bh) * 0.9;
            _viewModel.Zoom = z;
            _viewModel.PanX = (vw - bw * z) / 2;
            _viewModel.PanY = (vh - bh * z) / 2;
            RequestRedraw();
        }

        private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                switch (e.PropertyName)
                {
                    case nameof(MainViewModel.CurrentMode):
                        UpdateModeUI();
                        Sidebar?.UpdateForMode(_viewModel!.CurrentMode);
                        break;
                    case nameof(MainViewModel.ShowGrid):
                        ShowGridCheckbox.IsChecked = _viewModel!.ShowGrid;
                        UpdateGridVisibility();
                        RequestRedraw();
                        break;
                    case nameof(MainViewModel.PanX):
                    case nameof(MainViewModel.PanY):
                    case nameof(MainViewModel.Zoom):
                        RequestRedraw();
                        break;
                    case nameof(MainViewModel.ShowFills):
                        RequestRedraw();
                        break;
                    case nameof(MainViewModel.CanUndo):
                        UndoButton.IsEnabled = _viewModel!.CanUndo;
                        break;
                    case nameof(MainViewModel.CanRedo):
                        RedoButton.IsEnabled = _viewModel!.CanRedo;
                        break;
                    case nameof(MainViewModel.StatusText):
                        break;
                }
            });
        }

        private void UpdateUIFromViewModel()
        {
            if (_viewModel == null) return;
            ShowGridCheckbox.IsChecked = _viewModel.ShowGrid;
            UndoButton.IsEnabled = _viewModel.CanUndo;
            RedoButton.IsEnabled = _viewModel.CanRedo;
            UpdateModeUI();
            UpdateGridVisibility();
        }

        private void UpdateModeUI()
        {
            if (_viewModel == null) return;
            var isEditor = _viewModel.CurrentMode == EditorMode.Editor;
            ModeToggleButton.IsChecked = !isEditor;
            ModeIcon.Kind = isEditor ? PackIconKind.VectorPolygon : PackIconKind.FileDocument;
            Operations.Visibility = isEditor ? Visibility.Visible : Visibility.Collapsed;
            ShapeObjectLayer.Visibility = Visibility.Visible;
            Sidebar?.UpdateForMode(_viewModel.CurrentMode);
            RequestRedraw();
        }

        private void UpdateGridVisibility()
        {
            if (_viewModel == null) return;
            ShowGridCheckbox.IsChecked = _viewModel.ShowGrid;
            RequestRedraw();
        }

        private void ShapeObjectLayer_PaintSurface(object? sender, SKPaintSurfaceEventArgs e)
        {
            if (_viewModel == null) return;
            var canvas = e.Surface.Canvas;
            var pw = e.Info.Width;
            var ph = e.Info.Height;

            // Solid bakgrund så SkiaSharp alltid målar något synligt (matchar .old clearColor)
            canvas.Clear(new SKColor(0xF5, 0xF5, 0xF5));

            if (pw <= 0 || ph <= 0) return;

            var dpiX = pw / (float)ShapeObjectLayer.ActualWidth;
            var dpiY = ph / (float)ShapeObjectLayer.ActualHeight;

            canvas.Save();
            canvas.Scale(dpiX, dpiY);
            canvas.Translate((float)_viewModel.PanX, (float)_viewModel.PanY);
            canvas.Scale((float)_viewModel.Zoom);

            // Rutnät + bädd (matchar .old DrawGrid)
            if (_viewModel.ShowGrid)
            {
                _gridRenderer.Draw(canvas, (float)_viewModel.MachineBedWidth, (float)_viewModel.MachineBedHeight,
                    _viewModel.GridSize, _viewModel.GridDivisions, _viewModel.GridMinorColor, _viewModel.GridMajorColor);
                DrawBedBorder(canvas, (float)_viewModel.MachineBedWidth, (float)_viewModel.MachineBedHeight);
            }

            // Ursprungskors vid bäddens (0,0)
            DrawOrigin(canvas, (float)_viewModel.MachineBedWidth, (float)_viewModel.MachineBedHeight);

            if (_viewModel.ShowFills)
            {
                _shapeRenderer.DrawFills(canvas, _viewModel.Shapes.ToList());
            }
            _shapeRenderer.DrawShapes(canvas, _viewModel.Shapes.ToList());
            _selectionRenderer.DrawHandles(canvas, _viewModel.Shapes.ToList());
            if (_viewModel.SelectionRect.HasValue)
                _selectionRenderer.DrawSelectionRect(canvas, _viewModel.SelectionRect.Value);

            canvas.Restore();
        }

        private void DrawBedBorder(SKCanvas canvas, float w, float h)
        {
            using var paint = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                Color = new SKColor(0x50, 0x50, 0x50),
                StrokeWidth = 1.5f,
                IsAntialias = true
            };
            canvas.DrawRect(-0.5f, -0.5f, w + 1f, h + 1f, paint);
        }

        private void DrawOrigin(SKCanvas canvas, float w, float h)
        {
            using var paintX = new SKPaint { Style = SKPaintStyle.Stroke, Color = SKColors.Red, StrokeWidth = 1.5f, IsAntialias = true };
            using var paintY = new SKPaint { Style = SKPaintStyle.Stroke, Color = SKColors.Green, StrokeWidth = 1.5f, IsAntialias = true };
            using var paintC = new SKPaint { Style = SKPaintStyle.Fill, Color = SKColors.White, IsAntialias = true };

            canvas.DrawLine(0, 0, w * 0.5f, 0, paintX);
            canvas.DrawLine(0, 0, 0, h * 0.5f, paintY);
            canvas.DrawCircle(0, 0, 4f, paintC);
        }

        private void OpenSettingsClick(object sender, RoutedEventArgs e)
        {
            var window = App.Services?.GetRequiredService<SettingsWindow>();
            if (window != null)
            {
                window.Owner = this;
                window.ShowDialog();
            }
        }

        private void ModeToggleButton_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.ToggleModeCommand.Execute(null);
        }

        private void NewProject(object sender, RoutedEventArgs e)
        {
            _viewModel?.NewProjectCommand.Execute(null);
        }

        private void SaveProject(object sender, RoutedEventArgs e)
        {
            _viewModel?.SaveProjectCommand.Execute(null);
        }

        private void LoadProject(object sender, RoutedEventArgs e)
        {
            _viewModel?.LoadProjectCommand.Execute(null);
        }

        private void UndoClick(object sender, RoutedEventArgs e)
        {
            _viewModel?.UndoCommand.Execute(null);
        }

        private void RedoClick(object sender, RoutedEventArgs e)
        {
            _viewModel?.RedoCommand.Execute(null);
        }

        private void AddRectangle_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.AddRectangleCommand.Execute(null);
        }

        private void AddRoundedRectangle_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.AddRoundRectCommand.Execute(null);
        }

        private void AddCircle_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.AddCircleCommand.Execute(null);
        }

        private void AddTriangle_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.AddTriangleCommand.Execute(null);
        }

        private void AddText_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.AddTextCommand.Execute(null);
        }

        private void ImportImage_Click(object sender, RoutedEventArgs e)
        {
            _viewModel?.OpenEdgeDetectionCommand.Execute(null);
        }

        private void Union(object sender, RoutedEventArgs e)
        {
            _viewModel?.BooleanUnionCommand.Execute(null);
        }

        private void Difference(object sender, RoutedEventArgs e)
        {
            _viewModel?.BooleanDifferenceCommand.Execute(null);
        }

        private void Intersection(object sender, RoutedEventArgs e)
        {
            _viewModel?.BooleanIntersectCommand.Execute(null);
        }

        private void FlipHorizontal(object sender, RoutedEventArgs e)
        {
        }

        private void FlipVertical(object sender, RoutedEventArgs e)
        {
        }

        private void AlignLeft(object sender, RoutedEventArgs e)
        {
            _viewModel?.AlignCommand.Execute(AlignType.Left);
        }

        private void AlignCenter(object sender, RoutedEventArgs e)
        {
            _viewModel?.AlignCommand.Execute(AlignType.CenterHorizontal);
        }

        private void AlignRight(object sender, RoutedEventArgs e)
        {
            _viewModel?.AlignCommand.Execute(AlignType.Right);
        }

        private void AlignTop(object sender, RoutedEventArgs e)
        {
            _viewModel?.AlignCommand.Execute(AlignType.Top);
        }

        private void AlignMiddle(object sender, RoutedEventArgs e)
        {
            _viewModel?.AlignCommand.Execute(AlignType.CenterVertical);
        }

        private void AlignBottom(object sender, RoutedEventArgs e)
        {
            _viewModel?.AlignCommand.Execute(AlignType.Bottom);
        }

        private void DistributeHorizontal(object sender, RoutedEventArgs e)
        {
            _viewModel?.DistributeCommand.Execute(DistributeType.Horizontal);
        }

        private void DistributeVertical(object sender, RoutedEventArgs e)
        {
            _viewModel?.DistributeCommand.Execute(DistributeType.Vertical);
        }

        private void BringToFront(object sender, RoutedEventArgs e)
        {
            _viewModel?.OrderCommand.Execute(OrderType.BringToFront);
        }

        private void BringForward(object sender, RoutedEventArgs e)
        {
            _viewModel?.OrderCommand.Execute(OrderType.BringForward);
        }

        private void SendBackward(object sender, RoutedEventArgs e)
        {
            _viewModel?.OrderCommand.Execute(OrderType.SendBackward);
        }

        private void SendToBack(object sender, RoutedEventArgs e)
        {
            _viewModel?.OrderCommand.Execute(OrderType.SendToBack);
        }

        private void FitSelection(object sender, RoutedEventArgs e)
        {
            _viewModel?.FitSelectionCommand.Execute(null);
        }

        private void CenterViewPressed(object sender, RoutedEventArgs e)
        {
            TryCenterView();
        }

        private void MatchWidth(object sender, RoutedEventArgs e)
        {
            _viewModel?.MatchSizeCommand.Execute(MatchSizeType.Width);
        }

        private void MatchHeight(object sender, RoutedEventArgs e)
        {
            _viewModel?.MatchSizeCommand.Execute(MatchSizeType.Height);
        }

        private void MatchBoth(object sender, RoutedEventArgs e)
        {
            _viewModel?.MatchSizeCommand.Execute(MatchSizeType.Both);
        }

        private void ShowGridCheckbox_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
            {
                _viewModel.ShowGrid = ShowGridCheckbox.IsChecked == true;
            }
        }

        private void ClearWorkspace(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("Clear all shapes?", "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                _viewModel?.NewProjectCommand.Execute(null);
            }
        }

        private void SnappingToggle(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
            {
                var toggle = sender as ToggleButton;
                _viewModel.SnappingEnabled = toggle?.IsChecked == true;
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyboardDevice.Modifiers == ModifierKeys.Control)
            {
                switch (e.Key)
                {
                    case Key.N:
                        _viewModel?.NewProjectCommand.Execute(null);
                        e.Handled = true;
                        break;
                    case Key.S:
                        _viewModel?.SaveProjectCommand.Execute(null);
                        e.Handled = true;
                        break;
                    case Key.O:
                        _viewModel?.LoadProjectCommand.Execute(null);
                        e.Handled = true;
                        break;
                    case Key.Z:
                        if (e.KeyboardDevice.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
                            _viewModel?.RedoCommand.Execute(null);
                        else
                            _viewModel?.UndoCommand.Execute(null);
                        e.Handled = true;
                        break;
                    case Key.Y:
                        _viewModel?.RedoCommand.Execute(null);
                        e.Handled = true;
                        break;
                    case Key.F:
                        _viewModel?.FitSelectionCommand.Execute(null);
                        e.Handled = true;
                        break;
                    case Key.D0:
                    case Key.NumPad0:
                        TryCenterView();
                        e.Handled = true;
                        break;
                    case Key.G:
                        _viewModel.ShowGrid = !_viewModel.ShowGrid;
                        ShowGridCheckbox.IsChecked = _viewModel.ShowGrid;
                        e.Handled = true;
                        break;
                    case Key.OemComma:
                        OpenSettingsClick(sender, e);
                        e.Handled = true;
                        break;
                }
            }

            if (e.Key == Key.Tab && e.KeyboardDevice.Modifiers == ModifierKeys.None)
            {
                _viewModel?.ToggleModeCommand.Execute(null);
                e.Handled = true;
            }
        }

        private void Sidebar_Loaded(object sender, RoutedEventArgs e)
        {
        }
    }
}
