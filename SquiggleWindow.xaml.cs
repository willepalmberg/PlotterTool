using Dark.Net;
using System.Windows;

namespace PlotterTool
{

    public partial class SquiggleWindow : Window
    {
        public SquiggleWindow()
        {
            InitializeComponent();
            const Theme windowTheme = Theme.Dark;
            DarkNet.Instance.SetWindowThemeWpf(this, windowTheme);
        }
    }
}
