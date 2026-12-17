using System.Windows;
using System.Windows.Controls;
using System.Collections.Specialized;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.UI.ViewModels;

namespace PlotterTool.UI.Views.Controls.Sidebar;

public partial class DesignTab : UserControl
{
    private MainViewModel? _viewModel;
    private ShapeObject? _currentShape;

    public DesignTab()
    {
        InitializeComponent();

        // Wire up events
        Loaded += (s, e) => UpdatePanels();
        Unloaded += (s, e) => { if (_viewModel != null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged; };

        XText.LostFocus += (s, e) => UpdateShapeProperty("X");
        YText.LostFocus += (s, e) => UpdateShapeProperty("Y");
        WidthText.LostFocus += (s, e) => UpdateShapeProperty("Width");
        HeightText.LostFocus += (s, e) => UpdateShapeProperty("Height");
        RotationText.LostFocus += (s, e) => UpdateShapeProperty("Rotation");
        RadiusText.LostFocus += (s, e) => UpdateShapeProperty("CornerRadius");

        TextContent.TextChanged += (s, e) => UpdateShapeProperty("Text");
        FontFamilyBox.SelectionChanged += (s, e) => UpdateShapeProperty("FontFamily");
        FontSizeText.LostFocus += (s, e) => UpdateShapeProperty("FontSize");

        FillModeBox.SelectionChanged += (s, e) => UpdateShapeProperty("Fill");
        FillSpacingText.LostFocus += (s, e) => UpdateShapeProperty("FillSpacing");
        PenWidthText.LostFocus += (s, e) => UpdateShapeProperty("PenWidth");
        FillAngleText.LostFocus += (s, e) => UpdateShapeProperty("FillAngle");
        InsetCountText.LostFocus += (s, e) => UpdateShapeProperty("InsetCount");
        DrawOutlineCheck.Checked += (s, e) => UpdateShapeProperty("DrawOutline");
        DrawOutlineCheck.Unchecked += (s, e) => UpdateShapeProperty("DrawOutline");

        DuplicateButton.Click += (s, e) => _viewModel?.DuplicateSelectedCommand.Execute(null);
        DeleteButton.Click += (s, e) => _viewModel?.DeleteSelectedCommand.Execute(null);
    }

    public void SetViewModel(MainViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;

        if (_viewModel != null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.SelectedShapes.CollectionChanged += (s, e) => UpdatePanels();
            UpdatePanels();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedShapes))
        {
            Dispatcher.Invoke(UpdatePanels);
        }
    }

    private void UpdatePanels()
    {
        if (_viewModel == null) return;

        var shapes = _viewModel.SelectedShapes;
        bool hasSelection = shapes.Count > 0;
        bool singleSelection = shapes.Count == 1;

        NoSelectionText.Visibility = hasSelection ? Visibility.Collapsed : Visibility.Visible;
        RectPanel.Visibility = Visibility.Collapsed;
        TextPanel.Visibility = Visibility.Collapsed;
        FillPanel.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;

        if (singleSelection)
        {
            _currentShape = shapes[0];
            DataContext = _currentShape;

            if (_currentShape.ShapeType == ShapeType.Text)
            {
                TextPanel.Visibility = Visibility.Visible;
            }
            else
            {
                RectPanel.Visibility = Visibility.Visible;
            }
        }
        else if (hasSelection)
        {
            _currentShape = null;
            DataContext = null;
            RectPanel.Visibility = Visibility.Visible;
        }

        // Populate font families
        if (FontFamilyBox.Items.Count == 0)
        {
            foreach (var family in System.Windows.Media.Fonts.SystemFontFamilies.OrderBy(f => f.Source))
            {
                FontFamilyBox.Items.Add(family.Source);
            }
        }
    }

    private void UpdateShapeProperty(string propertyName)
    {
        if (_currentShape == null) return;

        try
        {
            switch (propertyName)
            {
                case "X":
                    if (double.TryParse(XText.Text, out var x)) _currentShape.X = (float)x; break;
                case "Y":
                    if (double.TryParse(YText.Text, out var y)) _currentShape.Y = (float)y; break;
                case "Width":
                    if (double.TryParse(WidthText.Text, out var w)) _currentShape.Width = (float)w; break;
                case "Height":
                    if (double.TryParse(HeightText.Text, out var h)) _currentShape.Height = (float)h; break;
                case "Rotation":
                    if (double.TryParse(RotationText.Text, out var r)) _currentShape.Rotation = (float)r; break;
                case "Radius":
                    if (double.TryParse(RadiusText.Text, out var cr)) _currentShape.Radius = (float)cr; break;
                case "Text":
                    _currentShape.Text = TextContent.Text; break;
                case "FontFamily":
                    _currentShape.FontFamily = FontFamilyBox.SelectedItem?.ToString() ?? "Arial"; break;
                case "FontSize":
                    if (double.TryParse(FontSizeText.Text, out var fs)) _currentShape.FontSize = (float)fs; break;
                case "Fill":
                    _currentShape.Fill = (FillMode)FillModeBox.SelectedIndex; break;
                case "FillSpacing":
                    if (double.TryParse(FillSpacingText.Text, out var fs2)) _currentShape.FillSpacing = (float)fs2; break;
                case "PenWidth":
                    if (double.TryParse(PenWidthText.Text, out var pw)) _currentShape.PenWidth = (float)pw; break;
                case "FillAngle":
                    if (double.TryParse(FillAngleText.Text, out var fa)) _currentShape.FillAngle = (float)fa; break;
                case "InsetCount":
                    if (int.TryParse(InsetCountText.Text, out var ic)) _currentShape.InsetCount = ic; break;
                case "DrawOutline":
                    _currentShape.DrawOutline = DrawOutlineCheck.IsChecked == true; break;
            }
        }
        catch { }
    }
}