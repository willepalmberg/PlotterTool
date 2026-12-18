using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using MaterialDesignThemes.Wpf;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.UI.ViewModels;
using PlotterTool.UI.Views.Controls.Workspace;
using PlotterTool.UI.Views.Dialogs;
using PlotterTool.App;

namespace PlotterTool.App.Views
{
    public partial class MainWindow : Window
    {
        private MainViewModel? _viewModel;

        public MainWindow()
        {
            InitializeComponent();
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
                // Wire up workspace canvas
                WorkspaceCanvas.DataContext = _viewModel;

                // Give WorkspaceCanvas the canvas size so SkiaSharp layers get a render target
                WorkspaceCanvas.Width = Workspace.ActualWidth;
                WorkspaceCanvas.Height = Workspace.ActualHeight;

                // Wire up sidebar
                Sidebar.SetViewModel(_viewModel);

                // Wire up property changes
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;

                // Update UI from view model
                UpdateUIFromViewModel();
            }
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
                        break;
                    case nameof(MainViewModel.CanUndo):
                        UndoButton.IsEnabled = _viewModel!.CanUndo;
                        break;
                    case nameof(MainViewModel.CanRedo):
                        RedoButton.IsEnabled = _viewModel!.CanRedo;
                        break;
                    case nameof(MainViewModel.StatusText):
                        // StatusText is shown in sidebar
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
        }

        private void UpdateModeUI()
        {
            if (_viewModel == null) return;

            var isEditor = _viewModel.CurrentMode == EditorMode.Editor;
            ModeToggleButton.IsChecked = !isEditor; // Checked = GCode mode
            ModeIcon.Kind = isEditor ? PackIconKind.VectorPolygon : PackIconKind.FileDocument;

            // Show/hide operations panel based on mode
            Operations.Visibility = isEditor ? Visibility.Visible : Visibility.Collapsed;

            // Update sidebar tab
            Sidebar?.UpdateForMode(_viewModel.CurrentMode);

        }

        // Toolbar event handlers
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
            // TODO: Implement
        }

        private void FlipVertical(object sender, RoutedEventArgs e)
        {
            // TODO: Implement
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
            _viewModel?.CenterViewCommand.Execute(null);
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
            // Global shortcuts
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
                        _viewModel?.CenterViewCommand.Execute(null);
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

            // Tab for mode toggle
            if (e.Key == Key.Tab && e.KeyboardDevice.Modifiers == ModifierKeys.None)
            {
                _viewModel?.ToggleModeCommand.Execute(null);
                e.Handled = true;
            }
        }

        private void Sidebar_Loaded(object sender, RoutedEventArgs e)
        {

        }

        private void Workspace_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            WorkspaceCanvas.Width = e.NewSize.Width;
            WorkspaceCanvas.Height = e.NewSize.Height;
            WorkspaceCanvas.Redraw();
        }
    }
}