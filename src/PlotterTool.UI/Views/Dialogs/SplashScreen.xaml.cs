using System.Windows;

namespace PlotterTool.UI.Views.Dialogs;

public partial class SplashScreen : Window
{
    public SplashScreen()
    {
        InitializeComponent();
    }

    public void UpdateStatus(string message)
    {
        Dispatcher.Invoke(() => LoadText.Text = message);
    }

    public void SetProgress(double progress)
    {
        Dispatcher.Invoke(() =>
        {
            LoadProgress.IsIndeterminate = false;
            LoadProgress.Value = progress;
        });
    }
}