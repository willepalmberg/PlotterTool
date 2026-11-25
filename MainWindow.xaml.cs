using Dark.Net;
using System.Globalization;
using System.Windows;
namespace PlotterTool
{

    public partial class MainWindow : Window
    {
        private static string Fmt(float v) => v.ToString("0.##", CultureInfo.CurrentCulture);

        public MainWindow()
        {
            InitializeComponent();
            const Theme windowTheme = Theme.Dark;
            DarkNet.Instance.SetWindowThemeWpf(this, windowTheme);

            InitPlayback();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            CenterView();
        }
    }
}