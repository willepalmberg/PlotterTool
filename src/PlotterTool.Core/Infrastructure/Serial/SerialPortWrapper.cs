using System;
using System.IO.Ports;
using System.Text;
using System.Threading.Tasks;

namespace PlotterTool.Core.Infrastructure.Serial
{
    /// <summary>
    /// Wrapper runt System.IO.Ports.SerialPort för testbarhet.
    /// </summary>
    public class SerialPortWrapper : IDisposable
    {
        private readonly SerialPort _port;
        private readonly StringBuilder _receiveBuffer = new();
        private bool _disposed;

        public event Action<string>? DataReceived;
        public event Action<string>? ErrorOccurred;
        public event Action? ConnectionChanged;

        public bool IsOpen => _port?.IsOpen ?? false;
        public string PortName => _port?.PortName ?? "";
        public int BaudRate => _port?.BaudRate ?? 0;

        public SerialPortWrapper(string portName, int baudRate = 115200)
        {
            // Tom portnamn innebär att ingen serieport är konfigurerad ännu
            if (string.IsNullOrEmpty(portName))
            {
                _port = new SerialPort(baudRate: baudRate, parity: Parity.None, dataBits: 8, stopBits: StopBits.One)
                {
                    ReadTimeout = 500,
                    WriteTimeout = 500,
                    NewLine = "\n",
                    Encoding = Encoding.ASCII
                };
            }
            else
            {
                _port = new SerialPort(portName, baudRate, Parity.None, 8, StopBits.One)
                {
                    ReadTimeout = 500,
                    WriteTimeout = 500,
                    NewLine = "\n",
                    Encoding = Encoding.ASCII
                };
            }
            {
                ReadTimeout = 500,
                WriteTimeout = 500,
                NewLine = "\n",
                Encoding = Encoding.ASCII
            };
            _port.DataReceived += OnDataReceived;
            _port.ErrorReceived += OnErrorReceived;
        }

        public bool Open()
        {
            try
            {
                if (_port.IsOpen) return true;
                _port.Open();
                ConnectionChanged?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"Failed to open port: {ex.Message}");
                return false;
            }
        }

        public void Close()
        {
            try
            {
                if (_port.IsOpen)
                {
                    _port.Close();
                    ConnectionChanged?.Invoke();
                }
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"Error closing port: {ex.Message}");
            }
        }

        public void Write(string data)
        {
            if (!_port.IsOpen) return;
            try
            {
                _port.Write(data);
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"Write error: {ex.Message}");
            }
        }

        public void WriteLine(string data)
        {
            if (!_port.IsOpen) return;
            try
            {
                _port.WriteLine(data);
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"WriteLine error: {ex.Message}");
            }
        }

        public async Task<string?> ReadLineAsync(int timeoutMs = 1000)
        {
            var tcs = new TaskCompletionSource<string?>();
            var token = new CancellationTokenSource(timeoutMs);

            void Handler(string line)
            {
                tcs.TrySetResult(line);
            }

            DataReceived += Handler;
            try
            {
                return await tcs.Task;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
            finally
            {
                DataReceived -= Handler;
            }
        }

        private void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                var data = _port.ReadExisting();
                _receiveBuffer.Append(data);

                while (true)
                {
                    string buffer = _receiveBuffer.ToString();
                    int idx = buffer.IndexOf('\n');
                    if (idx < 0) break;

                    var line = buffer.Substring(0, idx).TrimEnd('\r');
                    _receiveBuffer.Remove(0, idx + 1);

                    DataReceived?.Invoke(line);
                }
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"Read error: {ex.Message}");
            }
        }

        private void OnErrorReceived(object sender, SerialErrorReceivedEventArgs e)
        {
            ErrorOccurred?.Invoke($"Serial error: {e.EventType}");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _port.DataReceived -= OnDataReceived;
            _port.ErrorReceived -= OnErrorReceived;

            try { _port?.Close(); } catch { }
            try { _port?.Dispose(); } catch { }
        }
    }
}