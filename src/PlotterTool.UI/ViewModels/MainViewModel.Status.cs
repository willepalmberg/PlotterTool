namespace PlotterTool.UI.ViewModels;

/// <summary>
/// Status-relaterade properties för MainViewModel.
/// </summary>
public partial class MainViewModel
{
    private string _statusText = "Ready";
    public string StatusText { get => _statusText; private set => SetField(ref _statusText, value); }

    private string _machineStatus = "Disconnected";
    public string MachineStatus { get => _machineStatus; private set => SetField(ref _machineStatus, value); }
}
