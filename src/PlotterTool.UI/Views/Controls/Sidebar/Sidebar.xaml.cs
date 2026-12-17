using System.Windows.Controls;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.UI.ViewModels;

namespace PlotterTool.UI.Views.Controls.Sidebar;

public partial class Sidebar : UserControl
{
    public Sidebar()
    {
        InitializeComponent();
    }

    public void SetViewModel(MainViewModel viewModel)
    {
        DesignTab.DataContext = viewModel;
        GCodeTab.DataContext = viewModel;
        MachineTab.DataContext = viewModel;

        DesignTab.SetViewModel(viewModel);
        GCodeTab.SetViewModel(viewModel);
        MachineTab.SetViewModel(viewModel);
    }

    public void UpdateForMode(EditorMode mode)
    {
        // Auto-switch tabs based on mode
        if (mode == EditorMode.GCode)
        {
            SidebarTabs.SelectedIndex = 1; // G-Code tab
        }
        else
        {
            SidebarTabs.SelectedIndex = 0; // Design tab
        }
    }
}