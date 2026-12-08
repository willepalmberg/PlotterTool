using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Linq;
using System.Management;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static System.Windows.Forms.VisualStyles.VisualStyleElement.StartPanel;



namespace PlotterTool
{
    public partial class MainWindow
    {
        private void InitMachineControl()
        {
            UpdateSerialPorts();

            string baudRate = "115200";
            string baudRates = "9600, 19200, 38400, 57600, 115200";
            BaudBox.ItemsSource = baudRates.Split(',').Select(b => b.Trim());
            BaudBox.SetValue(ComboBox.SelectedValueProperty, baudRate);
        }

        private void Connect_Click(object sender, RoutedEventArgs e) { } //TODO
        private void ConsoleInput_KeyDown(object sender, KeyEventArgs e) { } //TODO
        private void GoToZero_Click(object sender, RoutedEventArgs e) { }//TODO
        private void SetZero_Click(object sender, RoutedEventArgs e) { }
        private void Home_Click(object sender, RoutedEventArgs e) { } //TODO
        private void Jog_Click(object sender, RoutedEventArgs e) { } //TODO
        private void MachineSetting_Changed(object sender, RoutedEventArgs e) { } //TODO
        private void PenDown_Click(object sender, RoutedEventArgs e) { } //TODO
        private void PenUp_Click(object sender, RoutedEventArgs e) { } //TODO
        private void PortBox_DropDownOpened(object? sender, EventArgs e) { } //TODO
        private void RefreshPorts_Click(object sender, RoutedEventArgs e) => UpdateSerialPorts();

        private void UpdateSerialPorts()
        {
            var portNames = SerialPort.GetPortNames();
            List<string> portList;
            using (var searcher = new ManagementObjectSearcher(
                "SELECT * FROM Win32_PnPEntity WHERE Caption LIKE '%(COM%'"))

            {
                var ports = searcher.Get().Cast<ManagementBaseObject>()
                    .Select(mo => mo["Caption"]?.ToString());

                portList = portNames.Select(n =>
                n + " - " + ports.FirstOrDefault(s => s.Contains("(" + n + ")"))).ToList();
            }

            PortBox.ItemsSource = portList;
        }

        private void RunGcode_Click(object sender, RoutedEventArgs e) { } //TODO
        private void Stop_Click(object sender, RoutedEventArgs e) { } //TODO
        private void PauseResume_Click(object sender, RoutedEventArgs e) { } //TODO
        private void Unlock_Click(object sender, RoutedEventArgs e) { } //TODO
    }
}
