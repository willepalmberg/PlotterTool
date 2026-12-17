using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PlotterTool.Core.Application.Services;
using PlotterTool.Core.Domain.GCode;
using PlotterTool.Core.Domain.Serialization;
using PlotterTool.UI.ViewModels;

namespace PlotterTool.UI.Views.Controls.Sidebar;

public partial class MachineTab : UserControl
{
    private MachineControlService? _machineService;
    private AppSettings? _settings;

    public MachineTab()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        ConsoleInput.KeyDown += (s, e) =>
        {
            if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(ConsoleInput.Text))
            {
                SendConsoleCommand(ConsoleInput.Text.Trim());
                ConsoleInput.Clear();
            }
        };
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            _machineService = vm.MachineControlService;
            _settings = vm.Settings;

            // Load settings into UI
            BedWidth.Text = _settings.MachineBedWidth.ToString("0.##");
            BedHeight.Text = _settings.MachineBedHeight.ToString("0.##");
            DrawFeedText.Text = _settings.DrawFeedRate.ToString("0.##");
            TravelFeedText.Text = _settings.TravelFeedRate.ToString("0.##");
            PenUpText.Text = _settings.PenUpCommand;
            PenDownText.Text = _settings.PenDownCommand;
            JogStepText.Text = _settings.JogStep.ToString("0.##");
            JogFeedText.Text = _settings.JogFeedRate.ToString("0.##");

            // Origin
            OriginTopLeft.IsChecked = _settings.OriginCorner == OriginCorner.TopLeft;
            OriginTopRight.IsChecked = _settings.OriginCorner == OriginCorner.TopRight;
            OriginBottomLeft.IsChecked = _settings.OriginCorner == OriginCorner.BottomLeft;
            OriginBottomRight.IsChecked = _settings.OriginCorner == OriginCorner.BottomRight;

            // Wire up machine service events
            _machineService.StatusChanged += OnMachineStatusChanged;
            _machineService.ConsoleOutput += OnConsoleOutput;
            _machineService.ProgressChanged += OnStreamProgress;

            RefreshPorts();
            UpdateConnectionUI();
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_machineService != null)
        {
            _machineService.StatusChanged -= OnMachineStatusChanged;
            _machineService.ConsoleOutput -= OnConsoleOutput;
            _machineService.ProgressChanged -= OnStreamProgress;
        }
    }

    public void SetViewModel(MainViewModel viewModel)
    {
        DataContext = viewModel;
    }

    private void OnMachineStatusChanged(string status)
    {
        Dispatcher.Invoke(() =>
        {
            MachineStatusText.Text = status;
            bool isConnected = _machineService?.IsConnected == true;
            MachinePanel.IsEnabled = isConnected;
            ConnectButton.Content = isConnected ? "Disconnect" : "Connect";
            UpdateConnectionUI();
        });
    }

    private void OnConsoleOutput(string line)
    {
        Dispatcher.Invoke(() =>
        {
            ConsoleLog.AppendText(line + Environment.NewLine);
            ConsoleLog.ScrollToEnd();
        });
    }

    private void OnStreamProgress(int current, int total)
    {
        Dispatcher.Invoke(() =>
        {
            double progress = total > 0 ? (double)current / total : 0;
            StreamProgress.Value = progress * 100;
            if (progress >= 1.0)
            {
                PauseResumeButton.Content = "Pause";
            }
        });
    }

    private void UpdateConnectionUI()
    {
        var isConnected = _machineService?.IsConnected ?? false;
        MachinePanel.IsEnabled = isConnected;
        ConnectButton.Content = isConnected ? "Disconnect" : "Connect";
        RunButton.IsEnabled = isConnected;
        PauseResumeButton.IsEnabled = isConnected;
    }

    private void RefreshPorts()
    {
        var ports = System.IO.Ports.SerialPort.GetPortNames();
        PortBox.ItemsSource = ports;
        if (ports.Length > 0)
        {
            PortBox.SelectedItem = ports[0];
        }
    }

    private void SendConsoleCommand(string command)
    {
        _machineService?.SendCommand(command);
    }

    // Event handlers for UI elements
    private void ConnectButton_Click(object sender, RoutedEventArgs e)
    {
        if (_machineService?.IsConnected == true)
        {
            _machineService.Disconnect();
        }
        else
        {
            if (PortBox.SelectedItem is string port && int.TryParse(BaudBox.Text, out int baud))
            {
                _ = Task.Run(() => _machineService.Connect(port, baud));
            }
        }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        RefreshPorts();
    }

    private void JogButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
        {
            var parts = tag.Split(',');
            if (parts.Length == 2 && double.TryParse(parts[0], out double dx) && double.TryParse(parts[1], out double dy))
            {
                if (double.TryParse(JogStepText.Text, out double step) && double.TryParse(JogFeedText.Text, out double feed))
                {
                    _machineService?.Jog(dx * step, dy * step, feed);
                }
            }
        }
    }

    private void HomeButton_Click(object sender, RoutedEventArgs e)
    {
        _machineService?.Home();
    }

    private void UnlockButton_Click(object sender, RoutedEventArgs e)
    {
        _machineService?.Unlock();
    }

    private void ZeroButton_Click(object sender, RoutedEventArgs e)
    {
        _machineService?.SetZero();
    }

    private void PenUpButton_Click(object sender, RoutedEventArgs e)
    {
        _machineService?.PenUp();
    }

    private void PenDownButton_Click(object sender, RoutedEventArgs e)
    {
        _machineService?.PenDown();
    }

    private void RunButton_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.GCodeResult != null)
        {
            _machineService?.StreamGCodeAsync(vm.GCodeResult);
        }
    }

    private void PauseResumeButton_Click(object sender, RoutedEventArgs e)
    {
        _machineService?.TogglePause();
        PauseResumeButton.Content = _machineService?.IsPaused == true ? "Resume" : "Pause";
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        _machineService?.StopStream();
    }

    // Settings persistence - call from parent when saving
    public void SaveSettings()
    {
        if (_settings == null) return;

        if (double.TryParse(BedWidth.Text, out double bw)) _settings.MachineBedWidth = (float)bw;
        if (double.TryParse(BedHeight.Text, out double bh)) _settings.MachineBedHeight = (float)bh;
        if (double.TryParse(DrawFeedText.Text, out double df)) _settings.DrawFeedRate = (float)df;
        if (double.TryParse(TravelFeedText.Text, out double tf)) _settings.TravelFeedRate = (float)tf;
        _settings.PenUpCommand = PenUpText.Text;
        _settings.PenDownCommand = PenDownText.Text;
        if (double.TryParse(JogStepText.Text, out double js)) _settings.JogStep = (float)js;
        if (double.TryParse(JogFeedText.Text, out double jf)) _settings.JogFeedRate = (float)jf;

        if (OriginTopLeft.IsChecked == true) _settings.OriginCorner = OriginCorner.TopLeft;
        else if (OriginTopRight.IsChecked == true) _settings.OriginCorner = OriginCorner.TopRight;
        else if (OriginBottomLeft.IsChecked == true) _settings.OriginCorner = OriginCorner.BottomLeft;
        else if (OriginBottomRight.IsChecked == true) _settings.OriginCorner = OriginCorner.BottomRight;
    }
}