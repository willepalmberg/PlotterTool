using System.Windows;
using System.Windows.Controls;
using PlotterTool.Core.Domain.GCode;
using PlotterTool.UI.ViewModels;

namespace PlotterTool.UI.Views.Controls.Sidebar;

public partial class GCodeTab : UserControl
{
    private MainViewModel? _viewModel;

    public GCodeTab()
    {
        InitializeComponent();
    }

    public void SetViewModel(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            UpdateButtons();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.GCodeResult) ||
            e.PropertyName == nameof(MainViewModel.IsGeneratingGCode))
        {
            Dispatcher.Invoke(UpdateButtons);
        }
    }

    private void GenerateGcodeButton_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        _viewModel?.GenerateGCodeCommand.Execute(null);
    }

    private void ExportGcodeButton_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        _viewModel?.ExportGCodeCommand.Execute(null);
    }

    private void UpdateButtons()
    {
        if (_viewModel == null) return;

        GenerateGcodeButton.IsEnabled = !_viewModel.IsGeneratingGCode;
        GenerateGcodeButton.Content = _viewModel.IsGeneratingGCode ? "Generating..." : "Generate G-code";

        var hasGCode = _viewModel.GCodeResult != null;
        ExportGcodeButton.IsEnabled = hasGCode && !_viewModel.IsGeneratingGCode;
        GcodeStatsPanel.Visibility = hasGCode ? Visibility.Visible : Visibility.Collapsed;

        if (hasGCode && _viewModel.GCodeResult != null)
        {
            var r = _viewModel.GCodeResult;
            GcodeStatusText.Text = $"Generated: {r.TotalLines} lines, {r.TotalDrawLength:F1}mm draw, {r.TotalTravelLength:F1}mm travel";

            // Update stats
            var stats = GCodeExport.CreateStats(r);
            GcodeStatsList.ItemsSource = stats;

            // Update draw/travel share bar
            if (r.TotalDrawLength + r.TotalTravelLength > 0)
            {
                double drawShare = r.TotalDrawLength / (r.TotalDrawLength + r.TotalTravelLength);
                DrawShareColumn.Width = new GridLength(drawShare, GridUnitType.Star);
                TravelShareColumn.Width = new GridLength(1 - drawShare, GridUnitType.Star);
                DrawShareText.Text = $"Draw: {drawShare * 100:F1}%  |  Travel: {(1 - drawShare) * 100:F1}%";
            }
        }
        else
        {
            GcodeStatusText.Text = "Not generated yet";
        }
    }
}