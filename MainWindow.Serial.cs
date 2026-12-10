using FluentDialogs.Enums;
using FluentDialogs.Models;
using System.Diagnostics;
using System.Globalization;
using System.IO.Ports;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace PlotterTool
{
    public partial class MainWindow
    {
        private SerialPort? serialPort;
        private bool machineConnected;
        private string baudrate = "115200";
        private string portName = "";
        private CancellationTokenSource? readCts;
        private DispatcherTimer? statusTimer;


        private readonly SemaphoreSlim commandLock = new(1, 1);
        private readonly object writeLock = new();
        private TaskCompletionSource<string>? pendingReply;


        private CancellationTokenSource? streamCts;
        private volatile bool isStreaming;
        private bool isPaused;


        private float jogStep = 10f;
        private float jogFeed = 2000f;
        private string penUpCommand = "M5";
        private string penDownCommand = "M3 S100";


        private readonly List<string> consoleHistory = new();
        private int historyIndex;
        private const int MaxLogChars = 60_000;

        private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan HomingTimeout = TimeSpan.FromMinutes(2);


        private void InitMachineControl()
        {
            UpdateSerialPorts();

            BaudBox.ItemsSource = new[] { "9600", "19200", "38400", "57600", "115200", "250000" };
            BaudBox.SelectedItem = baudrate;

            JogStepText.Text = Fmt(jogStep);
            JogFeedText.Text = Fmt(jogFeed);
            PenUpText.Text = penUpCommand;
            PenDownText.Text = penDownCommand;

            statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            statusTimer.Tick += (_, _) => SendRealtime((byte)'?', log: false);

            UpdateMachineUi();
        }

        private async Task ConnectMachine()
        {
            if (machineConnected)
            {
                DisconnectMachine();
                return;
            }

            baudrate = BaudBox.SelectedItem?.ToString() ?? "115200";
            portName = PortBox.SelectedItem?.ToString()?.Split(" - ")[0].Trim() ?? "";

            if (string.IsNullOrEmpty(portName) || !int.TryParse(baudrate, out int baud))
            {
                await ShowError("Not connected", "Select a port and baud rate first.");
                return;
            }

            ConnectButton.IsEnabled = false;
            try
            {
                LogMessage($"Opening {portName} at {baud} baud...");

                var port = new SerialPort(portName, baud)
                {
                    NewLine = "\n",
                    ReadTimeout = 500,
                    WriteTimeout = 3000
                };
                port.Open();

                serialPort = port;
                machineConnected = true;
                readCts = new CancellationTokenSource();
                var token = readCts.Token;
                _ = Task.Run(() => ReadLoop(port, token));

                UpdateMachineUi();
                LogMessage($"Connected to {portName}.");

                await Task.Delay(2000);
                if (!machineConnected) return;

                await SendCommandAsync("G21");
                await SendCommandAsync("G90");
                await SendCommandAsync(penUpCommand);

                statusTimer?.Start();
            }
            catch (Exception ex)
            {
                DisconnectMachine();
                await ShowError("Connection failed",
                    $"Failed to connect to {portName} at {baudrate} baud.\n\nError: {ex.Message}");
            }
            finally
            {
                ConnectButton.IsEnabled = true;
            }
        }

        private void DisconnectMachine()
        {
            statusTimer?.Stop();
            streamCts?.Cancel();
            readCts?.Cancel();
            readCts = null;
            Interlocked.Exchange(ref pendingReply, null)?.TrySetCanceled();

            var port = serialPort;
            serialPort = null;
            try { port?.Close(); } catch { }
            port?.Dispose();

            if (machineConnected)
                LogMessage($"Disconnected from {portName}.");

            machineConnected = false;
            isPaused = false;
            UpdateMachineUi();
        }

        private void UpdateMachineUi()
        {
            ConnectButton.Content = machineConnected ? "Disconnect" : "Connect";
            PortBox.IsEnabled = !machineConnected;
            BaudBox.IsEnabled = !machineConnected;
            MachinePanel.IsEnabled = machineConnected;
            RunButton.IsEnabled = machineConnected && !isStreaming;
            PauseResumeButton.Content = isPaused ? "Resume" : "Pause";

            if (!machineConnected)
            {
                MachineStatusText.Text = "Disconnected";
                StreamProgress.Value = 0;
            }
        }

        private void ReadLoop(SerialPort port, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                string line;
                try
                {
                    line = port.ReadLine().Trim();
                }
                catch (TimeoutException)
                {
                    continue;
                }
                catch (Exception ex)
                {
                    if (!ct.IsCancellationRequested)
                        Dispatcher.BeginInvoke(() =>
                        {
                            LogMessage("Connection lost: " + ex.Message);
                            DisconnectMachine();
                        });
                    return;
                }

                if (line.Length == 0) continue;

                if (line.StartsWith('<'))
                {
                    Dispatcher.BeginInvoke(() => ShowStatus(line));
                    continue;
                }

                bool isOk = line.StartsWith("ok", StringComparison.OrdinalIgnoreCase);
                bool isError = line.StartsWith("error", StringComparison.OrdinalIgnoreCase);

                if (!(isOk && isStreaming))
                    Dispatcher.BeginInvoke(() => LogMessage("< " + line));

                if (line.StartsWith("ALARM", StringComparison.OrdinalIgnoreCase))
                    Dispatcher.BeginInvoke(() => streamCts?.Cancel());

                if (isOk || isError)
                    Interlocked.Exchange(ref pendingReply, null)?.TrySetResult(line);
            }
        }

        private async Task<string> SendCommandAsync(string line, TimeSpan? timeout = null,
                                                    CancellationToken ct = default, bool log = true)
        {
            await commandLock.WaitAsync(ct);
            try
            {
                var port = serialPort;
                if (port is not { IsOpen: true })
                    throw new InvalidOperationException("Not connected.");

                var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                pendingReply = tcs;

                if (log) LogMessage("> " + line);
                lock (writeLock) port.WriteLine(line);

                return await tcs.Task.WaitAsync(timeout ?? DefaultTimeout, ct);
            }
            finally
            {
                pendingReply = null;
                commandLock.Release();
            }
        }

        private void SendRealtime(byte b, bool log = true)
        {
            var port = serialPort;
            if (port is not { IsOpen: true }) return;
            try
            {
                lock (writeLock) port.Write(new[] { b }, 0, 1);
                if (log) LogMessage(b switch
                {
                    (byte)'!' => "> [feed hold]",
                    (byte)'~' => "> [resume]",
                    0x18 => "> [soft reset]",
                    _ => $"> {(char)b}"
                });
            }
            catch (Exception ex)
            {
                if (log) LogMessage("Write failed: " + ex.Message);
            }
        }

        private async Task<bool> TrySendAsync(string line, TimeSpan? timeout = null)
        {
            if (isStreaming)
            {
                LogMessage("Busy: a job is running. Pause or stop it first.");
                return false;
            }
            try
            {
                string reply = await SendCommandAsync(line, timeout);
                return reply.StartsWith("ok", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                LogMessage($"! {line}: {(ex is TimeoutException ? "no reply (timed out)" : ex.Message)}");
                return false;
            }
        }

        private void ShowStatus(string report)
        {
            var parts = report.Trim('<', '>').Split('|');
            string text = parts[0];

            string? pos = parts.FirstOrDefault(p => p.StartsWith("WPos:") || p.StartsWith("MPos:"));
            if (pos != null)
            {
                var v = pos[5..].Split(',');
                string[] axes = { "X", "Y", "Z" };
                for (int i = 0; i < Math.Min(v.Length, 3); i++)
                    text += $"   {axes[i]} {v[i]}";
            }
            MachineStatusText.Text = text;
        }

        private async void Connect_Click(object sender, RoutedEventArgs e) => await ConnectMachine();

        private async void Jog_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: string tag }) return;
            var d = tag.Split(',');
            float dx = float.Parse(d[0], CultureInfo.InvariantCulture) * jogStep;
            float dy = float.Parse(d[1], CultureInfo.InvariantCulture) * jogStep;

            await TrySendAsync(Gc($"$J=G21 G91 X{dx:0.###} Y{dy:0.###} F{jogFeed:0}"));
        }

        private async void Home_Click(object sender, RoutedEventArgs e) =>
            await TrySendAsync("$H", HomingTimeout);

        private async void Unlock_Click(object sender, RoutedEventArgs e) =>
            await TrySendAsync("$X");

        private async void SetZero_Click(object sender, RoutedEventArgs e) =>
            await TrySendAsync("G10 L20 P1 X0 Y0");

        private async void GoToZero_Click(object sender, RoutedEventArgs e)
        {
            if (await TrySendAsync(penUpCommand))
                await TrySendAsync("G90 G0 X0 Y0");
        }

        private async void PenUp_Click(object sender, RoutedEventArgs e) => await TrySendAsync(penUpCommand);
        private async void PenDown_Click(object sender, RoutedEventArgs e) => await TrySendAsync(penDownCommand);

        private void MachineSetting_Changed(object sender, RoutedEventArgs e)
        {
            if (SerialTryParseFloat(JogStepText.Text, out float step) && step > 0) jogStep = step;
            if (SerialTryParseFloat(JogFeedText.Text, out float feed) && feed > 0) jogFeed = feed;
            if (!string.IsNullOrWhiteSpace(PenUpText.Text)) penUpCommand = PenUpText.Text.Trim();
            if (!string.IsNullOrWhiteSpace(PenDownText.Text)) penDownCommand = PenDownText.Text.Trim();

            JogStepText.Text = Fmt(jogStep);
            JogFeedText.Text = Fmt(jogFeed);
            PenUpText.Text = penUpCommand;
            PenDownText.Text = penDownCommand;
        }
        private IReadOnlyList<string> GetGcodeLines()
        {
            if (exportPoints.Count == 0) return Array.Empty<string>();

            if (ComputeShapeSignature() != generatedSignature)
                throw new InvalidOperationException(
                    "The drawing has changed since the G-code was generated. Click Generate G-code again first.");

            return BuildGcode().Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        }

        private async void RunGcode_Click(object sender, RoutedEventArgs e)
        {
            if (isStreaming || !machineConnected) return;

            IReadOnlyList<string> lines;
            try { lines = GetGcodeLines(); }
            catch (Exception ex) { await ShowError("Can't send G-code", ex.Message); return; }

            if (lines.Count == 0)
            {
                await ShowError("Nothing to send", "Generate G-code first.");
                return;
            }

            streamCts = new CancellationTokenSource();
            var ct = streamCts.Token;
            isStreaming = true;
            isPaused = false;
            StreamProgress.Value = 0;
            UpdateMachineUi();
            LogMessage($"Sending {lines.Count} lines...");

            var sw = Stopwatch.StartNew();
            string? failure = null;
            try
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    string line = StripComment(lines[i]);
                    if (line.Length > 0)
                    {
                        string reply = await SendCommandAsync(line, Timeout.InfiniteTimeSpan, ct, log: false);
                        if (reply.StartsWith("error", StringComparison.OrdinalIgnoreCase))
                        {
                            failure = $"line {i + 1} \"{line}\" → {reply}";
                            break;
                        }
                    }
                    StreamProgress.Value = (i + 1.0) / lines.Count;
                }
            }
            catch (OperationCanceledException) { failure = "stopped"; }
            catch (Exception ex) { failure = ex.Message; }
            finally
            {
                isStreaming = false;
                isPaused = false;
                streamCts?.Dispose();
                streamCts = null;
                UpdateMachineUi();
            }

            LogMessage(failure is null
                ? $"All lines sent in {sw.Elapsed:mm\\:ss}. The machine finishes the buffered moves."
                : $"Job aborted: {failure}");
        }

        private void PauseResume_Click(object sender, RoutedEventArgs e)
        {
            isPaused = !isPaused;
            SendRealtime((byte)(isPaused ? '!' : '~'));
            UpdateMachineUi();
        }

        private void Stop_Click(object sender, RoutedEventArgs e)
        {
            streamCts?.Cancel();
            SendRealtime(0x18);  
            Interlocked.Exchange(ref pendingReply, null)?.TrySetCanceled();
            isPaused = false;
            UpdateMachineUi();
            LogMessage("Stopped. If it was moving, GRBL may be in alarm: Unlock ($X) or Home, then raise the pen.");
        }

        private static string StripComment(string line)
        {
            line = Regex.Replace(line, @"\(.*?\)", "");
            int semi = line.IndexOf(';');
            if (semi >= 0) line = line[..semi];
            return line.Trim();
        }


        private async void ConsoleInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Up && consoleHistory.Count > 0)
            {
                historyIndex = Math.Max(0, historyIndex - 1);
                ConsoleInput.Text = consoleHistory[historyIndex];
                ConsoleInput.CaretIndex = ConsoleInput.Text.Length;
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Down && consoleHistory.Count > 0)
            {
                historyIndex = Math.Min(consoleHistory.Count, historyIndex + 1);
                ConsoleInput.Text = historyIndex < consoleHistory.Count ? consoleHistory[historyIndex] : "";
                ConsoleInput.CaretIndex = ConsoleInput.Text.Length;
                e.Handled = true;
                return;
            }
            if (e.Key != Key.Enter) return;
            e.Handled = true;

            string cmd = ConsoleInput.Text.Trim();
            if (cmd.Length == 0) return;
            ConsoleInput.Clear();
            consoleHistory.Add(cmd);
            historyIndex = consoleHistory.Count;

            if (cmd is "?" or "!" or "~")
            {
                SendRealtime((byte)cmd[0]);
                return;
            }
            await TrySendAsync(cmd);
        }

        private void LogMessage(string message)
        {
            ConsoleLog.AppendText(message + "\n");
            if (ConsoleLog.Text.Length > MaxLogChars)
                ConsoleLog.Text = ConsoleLog.Text[^(MaxLogChars / 2)..];
            ConsoleLog.ScrollToEnd();
        }

        private void UpdateSerialPorts()
        {
            string? previous = PortBox.SelectedItem?.ToString()?.Split(" - ")[0].Trim();
            var portNames = SerialPort.GetPortNames().Distinct().OrderBy(n => n).ToArray();

            var captions = new List<string>();
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Caption FROM Win32_PnPEntity WHERE Caption LIKE '%(COM%'");
                using var results = searcher.Get();
                captions = results.Cast<ManagementBaseObject>()
                    .Select(mo => mo["Caption"]?.ToString())
                    .OfType<string>()
                    .ToList();
            }
            catch {  }

            var portList = portNames
                .Select(n => captions.FirstOrDefault(s => s.Contains($"({n})")) is string cap
                    ? $"{n} - {cap}"
                    : n)
                .ToList();

            PortBox.ItemsSource = portList;
            int keep = previous == null ? -1 : portList.FindIndex(p => p.Split(" - ")[0] == previous);
            PortBox.SelectedIndex = keep >= 0 ? keep : (portList.Count > 0 ? 0 : -1);
        }

        private void RefreshPorts_Click(object sender, RoutedEventArgs e) => UpdateSerialPorts();

        private void PortBox_DropDownOpened(object? sender, EventArgs e)
        {
            if (!machineConnected) UpdateSerialPorts();
        }

        private static string Gc(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);

        private static bool SerialTryParseFloat(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        private Task ShowError(string title, string message) =>
            _dialogs.ShowAsync(new FluentDialogs.Models.MessageBoxOptions
            {
                Title = title,
                Message = message,
                Icon = MessageBoxIcon.Error,
                Buttons = MessageBoxButtons.OK
            });
    }
}