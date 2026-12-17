using PlotterTool.Core.Domain.GCode;
using PlotterTool.Core.Infrastructure.Serial;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PlotterTool.Core.Application.Services
{
    /// <summary>
    /// Maskinstyrning: strömmar G-kod till seriell port.
    /// </summary>
    public class MachineControlService
    {
        private readonly SerialPortWrapper _serial;
        private CancellationTokenSource? _streamCts;
        private int _currentLineIndex;
        private int _totalLines;
        private bool _isPaused;

        public event Action<string>? StatusChanged;
        public event Action<int, int>? ProgressChanged; // current, total
        public event Action<string>? ConsoleOutput;
        public event Action? StreamCompleted;
        public event Action<string>? StreamError;

        public bool IsConnected => _serial.IsOpen;
        public bool IsStreaming => _streamCts != null && !_streamCts.Token.IsCancellationRequested;
        public bool IsPaused => _isPaused;

        public MachineControlService(SerialPortWrapper serial)
        {
            _serial = serial;
            _serial.DataReceived += OnDataReceived;
            _serial.ErrorOccurred += OnError;
            _serial.ConnectionChanged += OnConnectionChanged;
        }

        public bool Connect(string portName, int baudRate)
        {
            if (_serial.IsOpen) return true;
            return _serial.Open();
        }

        public void Disconnect()
        {
            StopStream();
            _serial.Close();
        }

        public void SendCommand(string cmd)
        {
            if (!_serial.IsOpen) return;
            _serial.WriteLine(cmd);
            ConsoleOutput?.Invoke($"> {cmd}");
        }

        public async Task StreamGCodeAsync(GCodeResult gcode)
        {
            if (_streamCts != null) return;
            if (!_serial.IsOpen)
            {
                StreamError?.Invoke("Not connected");
                return;
            }

            _streamCts = new CancellationTokenSource();
            _currentLineIndex = 0;
            _totalLines = gcode.Lines.Count;
            _isPaused = false;
            StatusChanged?.Invoke("Streaming...");
            ProgressChanged?.Invoke(0, _totalLines);

            try
            {
                foreach (var line in gcode.Lines)
                {
                    _streamCts.Token.ThrowIfCancellationRequested();

                    // Handle pause
                    while (_isPaused && !_streamCts.Token.IsCancellationRequested)
                    {
                        await Task.Delay(100, _streamCts.Token);
                    }

                    var cmd = BuildCommand(line);
                    _serial.WriteLine(cmd);
                    ConsoleOutput?.Invoke($"> {cmd}");

                    // Wait for ok or timeout
                    var response = await _serial.ReadLineAsync(5000);
                    if (response != null)
                        ConsoleOutput?.Invoke($"< {response}");

                    _currentLineIndex++;
                    ProgressChanged?.Invoke(_currentLineIndex, _totalLines);

                    // Small delay to not flood buffer
                    await Task.Delay(1, _streamCts.Token);
                }

                StatusChanged?.Invoke("Stream completed");
                StreamCompleted?.Invoke();
            }
            catch (OperationCanceledException)
            {
                StatusChanged?.Invoke("Stream cancelled");
                StreamError?.Invoke("Cancelled by user");
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke("Stream error");
                StreamError?.Invoke(ex.Message);
            }
            finally
            {
                _streamCts = null;
            }
        }

        public void StopStream()
        {
            _streamCts?.Cancel();
        }

        public void TogglePause()
        {
            _isPaused = !_isPaused;
            if (_isPaused)
            {
                SendCommand("~"); // Feed hold
                StatusChanged?.Invoke("Paused");
            }
            else
            {
                SendCommand("~"); // Cycle start
                StatusChanged?.Invoke("Resumed");
            }
        }

        public void Jog(double dx, double dy, double feed)
        {
            if (!_serial.IsOpen) return;
            var cmd = $"G91 G01 X{dx:F3} Y{dy:F3} F{feed:F0} G90";
            SendCommand(cmd);
        }

        public void Home()
        {
            if (!_serial.IsOpen) return;
            SendCommand("$H");
        }

        public void Unlock()
        {
            if (!_serial.IsOpen) return;
            SendCommand("$X");
        }

        public void SetZero()
        {
            if (!_serial.IsOpen) return;
            SendCommand("G10 P0 L20 X0 Y0 Z0");
        }

        public void PenUp()
        {
            if (!_serial.IsOpen) return;
            SendCommand("M3 S0");
        }

        public void PenDown()
        {
            if (!_serial.IsOpen) return;
            SendCommand("M3 S1000");
        }

        private string BuildCommand(GCodeLine line)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(line.Cmd);
            if (!string.IsNullOrEmpty(line.XPre))
                sb.Append(' ').Append(line.XPre).Append(line.XNum);
            if (!string.IsNullOrEmpty(line.YPre))
                sb.Append(' ').Append(line.YPre).Append(line.YNum);
            if (!string.IsNullOrEmpty(line.Rest))
                sb.Append(' ').Append(line.Rest);
            return sb.ToString();
        }

        private void OnDataReceived(string line)
        {
            ConsoleOutput?.Invoke($"< {line}");
        }

        private void OnError(string error)
        {
            StreamError?.Invoke(error);
        }

        private void OnConnectionChanged()
        {
            StatusChanged?.Invoke(_serial.IsOpen ? "Connected" : "Disconnected");
        }
    }
}