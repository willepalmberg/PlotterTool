using System.Windows;
using System.Windows.Threading;

namespace PlotterTool
{
    public partial class SplashScreen : Window
    {
        // Visa splash screen medans mainwindow laddas
        public SplashScreen()
        {
            InitializeComponent();

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0) };

            timer.Tick += (s, e) =>
            {
                timer.Stop();

                var mainWindow = new MainWindow();
                Application.Current.MainWindow = mainWindow;
                mainWindow.Show();

                Close();
            };

            timer.Start();
        }
    }
}