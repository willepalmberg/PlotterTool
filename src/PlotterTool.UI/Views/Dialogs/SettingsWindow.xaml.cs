using System.Windows;
using PlotterTool.Core.Domain.Serialization;

namespace PlotterTool.UI.Views.Dialogs;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        DataContext = _settings;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        _settings.Save();
        DialogResult = true;
        Close();
    }
}