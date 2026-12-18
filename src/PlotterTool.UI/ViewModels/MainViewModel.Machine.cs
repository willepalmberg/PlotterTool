using PlotterTool.Core.Application.Services;
using PlotterTool.Core.Domain.GCode;
using PlotterTool.Core.Domain.Serialization;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.Core.Infrastructure.Serial;
using System.IO.Ports;

namespace PlotterTool.UI.ViewModels;

/// <summary>
/// Maskin- och serialport-relaterade properties och metoder för MainViewModel.
/// </summary>
public partial class MainViewModel
{
    // Machine settings (proxy to AppSettings)
    public float MachineBedWidth { get => _settings.MachineBedWidth; set { _settings.MachineBedWidth = value; OnPropertyChanged(); } }
    public float MachineBedHeight { get => _settings.MachineBedHeight; set { _settings.MachineBedHeight = value; OnPropertyChanged(); } }
    public float DrawFeedRate { get => _settings.DrawFeedRate; set { _settings.DrawFeedRate = value; OnPropertyChanged(); } }
    public float TravelFeedRate { get => _settings.TravelFeedRate; set { _settings.TravelFeedRate = value; OnPropertyChanged(); } }
    public string PenUpCommand { get => _settings.PenUpCommand; set { _settings.PenUpCommand = value; OnPropertyChanged(); } }
    public string PenDownCommand { get => _settings.PenDownCommand; set { _settings.PenDownCommand = value; OnPropertyChanged(); } }
    public float JogStep { get => _settings.JogStep; set { _settings.JogStep = value; OnPropertyChanged(); } }
    public float JogFeedRate { get => _settings.JogFeedRate; set { _settings.JogFeedRate = value; OnPropertyChanged(); } }
    public OriginCorner OriginCorner { get => _settings.OriginCorner; set { _settings.OriginCorner = value; OnPropertyChanged(); } }

    // Serial
    public string SelectedPort { get => _settings.PortName; set { _settings.PortName = value; OnPropertyChanged(); } }
    public int BaudRate { get => _settings.BaudRate; set { _settings.BaudRate = value; OnPropertyChanged(); } }
    public string[] AvailablePorts { get; private set; } = SerialPort.GetPortNames();

    private void Connect()
    {
        if (_machineControl.Connect(SelectedPort, BaudRate))
        {
            StatusText = "Connected";
        }
        else
        {
            StatusText = "Connection failed";
        }
    }

    private void Disconnect()
    {
        _machineControl.Disconnect();
        StatusText = "Disconnected";
    }

    private void StreamGCode()
    {
        if (GCodeResult == null) return;
        _machineControl.StreamGCodeAsync(GCodeResult);
        StatusText = "Streaming...";
    }
}
