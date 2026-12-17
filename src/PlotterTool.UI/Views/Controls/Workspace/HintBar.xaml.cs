using System.Windows.Controls;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.UI.ViewModels;

namespace PlotterTool.UI.Views.Controls.Workspace;

public partial class HintBar : UserControl
{
    public HintBar()
    {
        InitializeComponent();
        UpdateForMode(EditorMode.Editor);
    }

    public void UpdateForMode(EditorMode mode)
    {
        HintText.Text = mode switch
        {
            EditorMode.Editor => "Click: select | Drag: move | Scroll: zoom | Ctrl+Drag: pan | Ctrl+Click: multi-select | Tab: switch mode",
            EditorMode.GCode => "Scroll: zoom | Ctrl+Drag: pan | Tab: switch mode | Space: preview G-code",
            _ => ""
        };
    }
}