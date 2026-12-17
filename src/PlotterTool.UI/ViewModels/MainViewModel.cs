using PlotterTool.Core.Application.Services;
using PlotterTool.Core.Domain.Serialization;
using PlotterTool.Core.Domain.Shapes;
using PlotterTool.Core.Domain.GCode;
using PlotterTool.Core.Infrastructure.Serial;
using SkiaSharp;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;

namespace PlotterTool.UI.ViewModels;

/// <summary>
/// Huvud-ViewModel för applikationen.
/// </summary>
public class MainViewModel : INotifyPropertyChanged
{
    private readonly UndoRedoService _undoRedo;
    private readonly FillCacheService _fillCache;
    private readonly MachineControlService _machineControl;
    private readonly SerialPortWrapper _serial;
    private readonly AppSettings _settings;

    public ObservableCollection<ShapeObject> Shapes { get; } = new();
    public ObservableCollection<ShapeObject> SelectedShapes { get; } = new();

    // UI State
    private EditorMode _currentMode = EditorMode.Editor;
    public EditorMode CurrentMode
    {
        get => _currentMode;
        set
        {
            if (SetField(ref _currentMode, value))
            {
                OnPropertyChanged(nameof(IsEditorMode));
                OnPropertyChanged(nameof(IsGCodeMode));
            }
        }
    }
    public bool IsEditorMode => _currentMode == EditorMode.Editor;
    public bool IsGCodeMode => _currentMode == EditorMode.GCode;

    private bool _showGrid = true;
    public bool ShowGrid { get => _showGrid; set => SetField(ref _showGrid, value); }

    private float _gridSize = 10f;
    public float GridSize { get => _gridSize; set => SetField(ref _gridSize, value); }

    private int _gridDivisions = 10;
    public int GridDivisions { get => _gridDivisions; set => SetField(ref _gridDivisions, value); }

    private SKColor _gridMinorColor = new SKColor(0x33, 0x33, 0x33);
    public SKColor GridMinorColor { get => _gridMinorColor; set => SetField(ref _gridMinorColor, value); }

    private SKColor _gridMajorColor = new SKColor(0x44, 0x44, 0x44);
    public SKColor GridMajorColor { get => _gridMajorColor; set => SetField(ref _gridMajorColor, value); }

    private bool _showFills = true;
    public bool ShowFills { get => _showFills; set => SetField(ref _showFills, value); }

    private double _zoom = 1.0;
    public double Zoom { get => _zoom; set => SetField(ref _zoom, value); }

    private double _panX, _panY;
    public double PanX { get => _panX; set => SetField(ref _panX, value); }
    public double PanY { get => _panY; set => SetField(ref _panY, value); }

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
    public string[] AvailablePorts { get; private set; } = System.IO.Ports.SerialPort.GetPortNames();

    // G-code
    public GCodeResult? GCodeResult { get; private set; }
    public bool IsGeneratingGCode { get; private set; }

    private bool _showDrawPaths = true;
    public bool ShowDrawPaths { get => _showDrawPaths; set => SetField(ref _showDrawPaths, value); }

    private bool _showTravelPaths = true;
    public bool ShowTravelPaths { get => _showTravelPaths; set => SetField(ref _showTravelPaths, value); }

    private bool _showPen = true;
    public bool ShowPen { get => _showPen; set => SetField(ref _showPen, value); }

    // Status
    private string _statusText = "Ready";
    public string StatusText { get => _statusText; private set => SetField(ref _statusText, value); }

    private string _machineStatus = "Disconnected";
    public string MachineStatus { get => _machineStatus; private set => SetField(ref _machineStatus, value); }

    private SKRect? _selectionRect;
    public SKRect? SelectionRect { get => _selectionRect; set => SetField(ref _selectionRect, value); }

    // Services (exposed for controls)
    public UndoRedoService UndoRedoService => _undoRedo;
    public FillCacheService FillCacheService => _fillCache;
    public MachineControlService MachineControlService => _machineControl;
    public AppSettings Settings => _settings;

    // Commands
    public ICommand NewProjectCommand { get; }
    public ICommand SaveProjectCommand { get; }
    public ICommand LoadProjectCommand { get; }
    public ICommand UndoCommand { get; }
    public ICommand RedoCommand { get; }
    public ICommand ToggleModeCommand { get; }
    public ICommand GenerateGCodeCommand { get; }
    public ICommand ExportGCodeCommand { get; }
    public ICommand ConnectCommand { get; }
    public ICommand DisconnectCommand { get; }
    public ICommand StreamGCodeCommand { get; }
    public ICommand PauseResumeCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand FitSelectionCommand { get; }
    public ICommand CenterViewCommand { get; }
    public ICommand AddRectangleCommand { get; }
    public ICommand AddRoundRectCommand { get; }
    public ICommand AddCircleCommand { get; }
    public ICommand AddTriangleCommand { get; }
    public ICommand AddTextCommand { get; }
    public ICommand DeleteSelectedCommand { get; }
    public ICommand DuplicateSelectedCommand { get; }
    public ICommand AlignCommand { get; }
    public ICommand DistributeCommand { get; }
    public ICommand OrderCommand { get; }
    public ICommand MatchSizeCommand { get; }
    public ICommand BooleanUnionCommand { get; }
    public ICommand BooleanDifferenceCommand { get; }
    public ICommand BooleanIntersectCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand OpenEdgeDetectionCommand { get; }
    public ICommand RefreshPortsCommand { get; }

    public MainViewModel()
    {
        _settings = AppSettings.Current;
        _serial = new SerialPortWrapper("");
        _machineControl = new MachineControlService(_serial);
        _undoRedo = new UndoRedoService(_settings.UndoSteps);
        _fillCache = new FillCacheService();

        // Wire up events
        _undoRedo.StateChanged += () => { OnPropertyChanged(nameof(CanUndo)); OnPropertyChanged(nameof(CanRedo)); };
        _machineControl.StatusChanged += s => { MachineStatus = s; };
        _machineControl.ConsoleOutput += s => { /* handled by MachineTab */ };
        _machineControl.ProgressChanged += (c, t) => { /* handled by MachineTab */ };
        _machineControl.StreamCompleted += () => StatusText = "Stream completed";
        _machineControl.StreamError += e => StatusText = $"Error: {e}";

        // Shapes collection changed
        Shapes.CollectionChanged += (s, e) =>
        {
            _fillCache.Clear();
            OnPropertyChanged(nameof(Shapes));
        };

        SelectedShapes.CollectionChanged += (s, e) =>
        {
            OnPropertyChanged(nameof(SelectedShapes));
            UpdateSelectionCommands();
        };

        // Commands
        NewProjectCommand = new RelayCommand(_ => NewProject());
        SaveProjectCommand = new RelayCommand(_ => SaveProject());
        LoadProjectCommand = new RelayCommand(_ => LoadProject());
        UndoCommand = new RelayCommand(_ => _undoRedo.Undo(), _ => _undoRedo.CanUndo);
        RedoCommand = new RelayCommand(_ => _undoRedo.Redo(), _ => _undoRedo.CanRedo);
        ToggleModeCommand = new RelayCommand(_ => CurrentMode = CurrentMode == EditorMode.Editor ? EditorMode.GCode : EditorMode.Editor);
        GenerateGCodeCommand = new RelayCommand(async _ => await GenerateGCodeAsync());
        ExportGCodeCommand = new RelayCommand(_ => ExportGCode());
        ConnectCommand = new RelayCommand(_ => Connect());
        DisconnectCommand = new RelayCommand(_ => Disconnect());
        StreamGCodeCommand = new RelayCommand(_ => StreamGCode());
        PauseResumeCommand = new RelayCommand(_ => _machineControl.TogglePause());
        StopCommand = new RelayCommand(_ => _machineControl.StopStream());
        FitSelectionCommand = new RelayCommand(_ => FitSelection());
        CenterViewCommand = new RelayCommand(_ => CenterView());
        AddRectangleCommand = new RelayCommand(_ => AddShape(ShapeFactory.CreateRect(0, 0, 50, 30)));
        AddRoundRectCommand = new RelayCommand(_ => AddShape(ShapeFactory.CreateRoundRect(0, 0, 50, 30, 5)));
        AddCircleCommand = new RelayCommand(_ => AddShape(ShapeFactory.CreateCircle(0, 0, 25)));
        AddTriangleCommand = new RelayCommand(_ => AddShape(ShapeFactory.CreateTriangle(0, 0, 50, 50)));
        AddTextCommand = new RelayCommand(_ => AddShape(ShapeFactory.CreateText(0, 0, "Text", "Arial", 20)));
        DeleteSelectedCommand = new RelayCommand(_ => DeleteSelected(), _ => SelectedShapes.Count > 0);
        DuplicateSelectedCommand = new RelayCommand(_ => DuplicateSelected(), _ => SelectedShapes.Count > 0);
        AlignCommand = new RelayCommand<AlignType>(t => AlignSelected(t), _ => SelectedShapes.Count >= 2);
        DistributeCommand = new RelayCommand<DistributeType>(t => DistributeSelected(t), _ => SelectedShapes.Count >= 3);
        OrderCommand = new RelayCommand<OrderType>(t => OrderSelected(t), _ => SelectedShapes.Count > 0);
        MatchSizeCommand = new RelayCommand<MatchSizeType>(t => MatchSizeSelected(t), _ => SelectedShapes.Count >= 2);
        BooleanUnionCommand = new RelayCommand(_ => BooleanOperation(ShapeBooleanOp.Union), _ => SelectedShapes.Count >= 2);
        BooleanDifferenceCommand = new RelayCommand(_ => BooleanOperation(ShapeBooleanOp.Difference), _ => SelectedShapes.Count >= 2);
        BooleanIntersectCommand = new RelayCommand(_ => BooleanOperation(ShapeBooleanOp.Intersect), _ => SelectedShapes.Count >= 2);
        OpenSettingsCommand = new RelayCommand(_ => OpenSettings());
        OpenEdgeDetectionCommand = new RelayCommand(_ => OpenEdgeDetection());
        RefreshPortsCommand = new RelayCommand(_ => RefreshPorts());

        // Load settings
        AppSettings.Changed += () =>
        {
            OnPropertyChanged(nameof(MachineBedWidth));
            OnPropertyChanged(nameof(MachineBedHeight));
            OnPropertyChanged(nameof(DrawFeedRate));
            OnPropertyChanged(nameof(TravelFeedRate));
            OnPropertyChanged(nameof(PenUpCommand));
            OnPropertyChanged(nameof(PenDownCommand));
            OnPropertyChanged(nameof(JogStep));
            OnPropertyChanged(nameof(JogFeedRate));
            OnPropertyChanged(nameof(OriginCorner));
            OnPropertyChanged(nameof(SelectedPort));
            OnPropertyChanged(nameof(BaudRate));
        };
    }

    private void NewProject()
    {
        _undoRedo.Clear();
        _fillCache.Clear();
        Shapes.Clear();
        SelectedShapes.Clear();
        GCodeResult = null;
        OnPropertyChanged(nameof(GCodeResult));
        StatusText = "New project";
    }

    private void SaveProject()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "PlotterEditor Project (*.plotter)|*.plotter",
            DefaultExt = ".plotter"
        };
        if (dialog.ShowDialog() == true)
        {
            try
            {
                var gcodeSettings = new GCodeSettings
                {
                    BedWidth = MachineBedWidth,
                    BedHeight = MachineBedHeight,
                    DrawFeed = DrawFeedRate,
                    TravelFeed = TravelFeedRate,
                    PenUpCmd = PenUpCommand,
                    PenDownCmd = PenDownCommand,
                    Origin = OriginCorner
                };
                ProjectSerializer.Save(dialog.FileName, Shapes.ToList(), gcodeSettings, (float)PanX, (float)PanY, (float)Zoom);
                StatusText = "Project saved";
            }
            catch (Exception ex)
            {
                StatusText = $"Save failed: {ex.Message}";
            }
        }
    }

    private void LoadProject()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "PlotterEditor Project (*.plotter)|*.plotter"
        };
        if (dialog.ShowDialog() == true)
        {
            try
            {
                var (shapes, gcodeSettings, panX, panY, zoom) = ProjectSerializer.Load(dialog.FileName);

                _undoRedo.Clear();
                _fillCache.Clear();
                Shapes.Clear();
                foreach (var shape in shapes) Shapes.Add(shape);
                SelectedShapes.Clear();

                Zoom = zoom;
                PanX = panX;
                PanY = panY;

                // Update settings from loaded project
                MachineBedWidth = gcodeSettings.BedWidth;
                MachineBedHeight = gcodeSettings.BedHeight;
                DrawFeedRate = gcodeSettings.DrawFeed;
                TravelFeedRate = gcodeSettings.TravelFeed;
                PenUpCommand = gcodeSettings.PenUpCmd;
                PenDownCommand = gcodeSettings.PenDownCmd;
                OriginCorner = gcodeSettings.Origin;

                StatusText = "Project loaded";
            }
            catch (Exception ex)
            {
                StatusText = $"Load failed: {ex.Message}";
            }
        }
    }

    private async Task GenerateGCodeAsync()
    {
        IsGeneratingGCode = true;
        StatusText = "Generating G-code...";
        OnPropertyChanged(nameof(IsGeneratingGCode));
        OnPropertyChanged(nameof(StatusText));

        var settings = new GCodeSettings
        {
            BedWidth = (float)MachineBedWidth,
            BedHeight = (float)MachineBedHeight,
            DrawFeed = (float)DrawFeedRate,
            TravelFeed = (float)TravelFeedRate,
            PenUpCmd = PenUpCommand,
            PenDownCmd = PenDownCommand,
            Origin = OriginCorner
        };

        GCodeResult = await GCodeAsync.GenerateAsync(Shapes, settings);
        IsGeneratingGCode = false;
        StatusText = $"G-code generated: {GCodeResult.TotalLines} lines";
        OnPropertyChanged(nameof(GCodeResult));
        OnPropertyChanged(nameof(IsGeneratingGCode));
        OnPropertyChanged(nameof(StatusText));

        // Auto-switch to G-code mode
        CurrentMode = EditorMode.GCode;
    }

    private void ExportGCode()
    {
        if (GCodeResult == null) return;

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "G-code (*.gcode;*.nc;*.tap)|*.gcode;*.nc;*.tap",
            DefaultExt = ".gcode"
        };
        if (dialog.ShowDialog() == true)
        {
            try
            {
                GCodeExport.SaveToFile(GCodeResult, dialog.FileName);
                StatusText = "G-code exported";
            }
            catch (Exception ex)
            {
                StatusText = $"Export failed: {ex.Message}";
            }
        }
    }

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

    private void FitSelection()
    {
        // Handled by InputHandler/ViewManager
        StatusText = "Fit selection requested";
    }

    private void CenterView()
    {
        PanX = 0;
        PanY = 0;
        Zoom = 1.0;
        StatusText = "View centered";
    }

    private void AddShape(ShapeObject shape)
    {
        // Center on view
        shape.X = (float)(-PanX / Zoom + MachineBedWidth / 2 - shape.Width / 2);
        shape.Y = (float)(-PanY / Zoom + MachineBedHeight / 2 - shape.Height / 2);

        var cmd = new AddRemoveShapeCommand(Shapes.ToList(), shape, true);
        _undoRedo.Execute(cmd);
        Shapes.Add(shape);
        SelectedShapes.Clear();
        SelectedShapes.Add(shape);
    }

    private void DeleteSelected()
    {
        var shapesToRemove = SelectedShapes.ToList();
        if (shapesToRemove.Count == 0) return;

        var cmd = new AddRemoveShapeCommand(Shapes.ToList(), shapesToRemove[0], false);
        _undoRedo.Execute(cmd);

        foreach (var s in shapesToRemove) Shapes.Remove(s);
        SelectedShapes.Clear();
    }

    private void DuplicateSelected()
    {
        foreach (var shape in SelectedShapes.ToList())
        {
            var copy = ShapeFactory.Duplicate(shape);
            copy.X += 5;
            copy.Y += 5;
            Shapes.Add(copy);
        }
    }

    private void AlignSelected(AlignType type)
    {
        var shapes = SelectedShapes.ToList();
        if (shapes.Count < 2) return;

        var cmd = new AlignCommand(shapes, type);
        _undoRedo.Execute(cmd);
        ShapeAlignment.Align(shapes, type);
    }

    private void DistributeSelected(DistributeType type)
    {
        var shapes = SelectedShapes.ToList();
        if (shapes.Count < 3) return;

        var cmd = new DistributeCommand(shapes, type);
        _undoRedo.Execute(cmd);
        ShapeAlignment.Distribute(shapes, type);
    }

    private void OrderSelected(OrderType type)
    {
        var shapes = SelectedShapes.ToList();
        if (shapes.Count == 0) return;

        var cmd = new OrderCommand(Shapes.ToList(), shapes, type);
        _undoRedo.Execute(cmd);
        // The command's Execute will call ShapeAlignment.Order internally
    }

    private void MatchSizeSelected(MatchSizeType type)
    {
        var shapes = SelectedShapes.ToList();
        if (shapes.Count < 2) return;

        var cmd = new MatchSizeCommand(shapes, type);
        _undoRedo.Execute(cmd);
        ShapeAlignment.MatchSize(shapes, type);
    }

    private void BooleanOperation(ShapeBooleanOp op)
    {
        var shapes = SelectedShapes.ToList();
        if (shapes.Count < 2) return;

        var result = ShapeBooleanOps.Execute(shapes, op);
        if (result != null)
        {
            int insertIndex = Shapes.IndexOf(shapes[0]);
            var cmd = new BooleanOperationCommand(Shapes.ToList(), shapes, result, insertIndex);
            _undoRedo.Execute(cmd);

            foreach (var s in shapes) Shapes.Remove(s);
            Shapes.Add(result);
            SelectedShapes.Clear();
            SelectedShapes.Add(result);
        }
    }

    private void OpenSettings()
    {
        var window = new Views.Dialogs.SettingsWindow(_settings);
        window.Owner = System.Windows.Application.Current.MainWindow;
        window.ShowDialog();
    }

    private void OpenEdgeDetection()
    {
        var window = new Views.Dialogs.EdgeDetectionWindow();
        window.Owner = System.Windows.Application.Current.MainWindow;
        if (window.ShowDialog() == true)
        {
            var shapes = window.GetResultShapes();
            if (shapes != null && shapes.Count > 0)
            {
                foreach (var shape in shapes)
                {
                    Shapes.Add(shape);
                }
                StatusText = $"Imported {shapes.Count} contours";
            }
        }
    }

    private void RefreshPorts()
    {
        AvailablePorts = System.IO.Ports.SerialPort.GetPortNames();
        OnPropertyChanged(nameof(AvailablePorts));
    }

    public void UpdateSelectionCommands()
    {
        // Force command CanExecute refresh
        (DeleteSelectedCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (DuplicateSelectedCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (AlignCommand as RelayCommand<AlignType>)?.RaiseCanExecuteChanged();
        (DistributeCommand as RelayCommand<DistributeType>)?.RaiseCanExecuteChanged();
        (OrderCommand as RelayCommand<OrderType>)?.RaiseCanExecuteChanged();
        (MatchSizeCommand as RelayCommand<MatchSizeType>)?.RaiseCanExecuteChanged();
        (BooleanUnionCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (BooleanDifferenceCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (BooleanIntersectCommand as RelayCommand)?.RaiseCanExecuteChanged();
    }

    public SKMatrix GetViewMatrix()
    {
        var matrix = SKMatrix.CreateIdentity();
        matrix = matrix.PostConcat(SKMatrix.CreateTranslation((float)PanX, (float)PanY));
        matrix = matrix.PostConcat(SKMatrix.CreateScale((float)Zoom, (float)Zoom));
        return matrix;
    }

    public bool CanUndo => _undoRedo.CanUndo;
    public bool CanRedo => _undoRedo.CanRedo;

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged(string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    protected bool SetField<T>(ref T field, T value, string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}

/// <summary>
/// Enkel RelayCommand-implementation.
/// </summary>
public class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => _execute(parameter);
    public event EventHandler? CanExecuteChanged;
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public class RelayCommand<T> : ICommand
{
    private readonly Action<T> _execute;
    private readonly Func<T, bool>? _canExecute;

    public RelayCommand(Action<T> execute, Func<T, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke((T)parameter!) ?? true;
    public void Execute(object? parameter) => _execute((T)parameter!);
    public event EventHandler? CanExecuteChanged;
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}