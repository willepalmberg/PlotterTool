using System.Windows.Controls;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.UI.ViewModels;

namespace PlotterTool.UI.Views.Controls.Workspace;

public partial class StatusBar : UserControl
{
    public StatusBar()
    {
        InitializeComponent();
    }

    public void UpdateSelection(int count)
    {
        if (count > 0)
        {
            SelectionText.Text = $"{count} selected";
        }
        else
        {
            SelectionText.Text = "No selection";
        }
    }

    public void UpdateView(double zoom, double panX, double panY)
    {
        ZoomText.Text = $"{zoom * 100:F0}%";
        CoordinateText.Text = $"X: {panX:F1} Y: {panY:F1}";
    }

    public void UpdateMode(EditorMode mode)
    {
        ModeText.Text = mode == EditorMode.Editor ? "EDITOR" : "G-CODE";
    }
}