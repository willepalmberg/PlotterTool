using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Management;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;



namespace PlotterTool
{
    public partial class MainWindow
    {
        private bool machineConnected = false;
        private string baudrate;
        private string portName;
        private SerialPort serialPort;


        private void InitMachineControl()
        {
            UpdateSerialPorts();

            string baudRate = "115200";
            string baudRates = "9600, 19200, 38400, 57600, 115200";
            BaudBox.ItemsSource = baudRates.Split(',').Select(b => b.Trim());
            BaudBox.SetValue(ComboBox.SelectedValueProperty, baudRate);
        }

        private async Task ConnectMachine()
        {
            if (machineConnected)
            {
                DisconnectMachine();
                return;                      // don't fall through and reconnect
            }

            baudrate = BaudBox.SelectedValue?.ToString();
            portName = PortBox.SelectedValue?.ToString()?.Split('-')[0].Trim();

            if (string.IsNullOrEmpty(portName) || !int.TryParse(baudrate, out int baud))
            {
                MessageBox.Show("Select a port and baud rate first.");
                return;
            }

            try
            {
                ConsoleLog.Text += $"Opening connection to {portName} at {baudrate} baud.\n";

                serialPort = new SerialPort(portName, baud)
                {
                    NewLine = "\n",
                    ReadTimeout = 3000,
                    WriteTimeout = 3000
                };
                serialPort.Open();
                machineConnected = true;
                ConnectButton.Content = "Disconnect";
                LogMessage($"Connected to {portName} at {baudrate} baud.");
                MachinePanel.IsEnabled = true;

                await Task.Delay(2000);
                serialPort.DiscardInBuffer();


                foreach (var line in new[] { "G21", "G90", "G1 Z5 F500" })
                {
                    LogMessage($"> {line}");
                    string reply = await Task.Run(() => SendLine(line));
                    LogMessage($"< {reply}");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to connect: {ex.Message}");
                DisconnectMachine();
            }
        }

        private void LogMessage(string message)
        {
            ConsoleLog.Text += message + "\n";
            ConsoleLog.ScrollToEnd();
        }

        private string SendLine(string line)
        {
            try
            {
                serialPort.WriteLine(line);
                var sb = new StringBuilder();
                while (true)
                {
                    string resp = serialPort.ReadLine().Trim();
                    if (resp.Length == 0) continue;
                    sb.AppendLine(resp);
                    if (resp.StartsWith("ok") || resp.StartsWith("error")) break;
                }
                return sb.ToString().TrimEnd();
            }
            catch (TimeoutException)
            {
                return "error: timed out";
            }
        }

        private void DisconnectMachine()
        {
            try
            {
                if (serialPort != null)
                {
                    if (serialPort.IsOpen) serialPort.Close();
                    serialPort.Dispose();
                    serialPort = null;
                }
            }
            catch { /* port may already be gone */ }

            if (machineConnected)
                LogMessage($"Disconnected from {portName}.");

            machineConnected = false;
            ConnectButton.Content = "Connect";
            MachinePanel.IsEnabled = false;
        }

        private void UpdateSerialPorts()
        {
            var portNames = SerialPort.GetPortNames();
            List<string> captions;
            using (var searcher = new ManagementObjectSearcher(
                "SELECT Caption FROM Win32_PnPEntity WHERE Caption LIKE '%(COM%'"))
            {
                captions = searcher.Get().Cast<ManagementBaseObject>()
                    .Select(mo => mo["Caption"]?.ToString())
                    .Where(s => s != null)
                    .ToList();
            }

            var portList = portNames
                .Select(n => n + " - " + captions.FirstOrDefault(s => s.Contains($"({n})")))
                .ToList();

            PortBox.ItemsSource = portList;
            PortBox.SelectedIndex = portList.Count > 0 ? 0 : -1;
        }

        private async void Connect_Click(object sender, RoutedEventArgs e) => await ConnectMachine();
        
        private void ConsoleInput_KeyDown(object sender, KeyEventArgs e) { } //TODO
        private void GoToZero_Click(object sender, RoutedEventArgs e) { } //TODO
        private void SetZero_Click(object sender, RoutedEventArgs e) { } //TODO
        private void Home_Click(object sender, RoutedEventArgs e) { } //TODO
        private void Jog_Click(object sender, RoutedEventArgs e) { } //TODO
        private void MachineSetting_Changed(object sender, RoutedEventArgs e) { } //TODO
        private void PenDown_Click(object sender, RoutedEventArgs e) { } //TODO
        private void PenUp_Click(object sender, RoutedEventArgs e) { } //TODO
        private void PortBox_DropDownOpened(object? sender, EventArgs e) { } //TODO
        private void RefreshPorts_Click(object sender, RoutedEventArgs e) => UpdateSerialPorts();
        private void RunGcode_Click(object sender, RoutedEventArgs e) { } //TODO
        private void Stop_Click(object sender, RoutedEventArgs e) { } //TODO
        private void PauseResume_Click(object sender, RoutedEventArgs e) { } //TODO
        private void Unlock_Click(object sender, RoutedEventArgs e) { } //TODO
    }
}
