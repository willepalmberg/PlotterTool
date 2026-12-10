using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace PlotterTool
{
    public record ColorOption(string Name, string Hex)
    {
        public Brush Brush => new SolidColorBrush((Color)ColorConverter.ConvertFromString(Hex));
    }

    public partial class SettingsWindow : Window
    {
        private static readonly ColorOption[] Palette =
        {
            new("Red", "#F44336"),         new("Pink", "#E91E63"),
            new("Purple", "#9C27B0"),      new("Deep purple", "#673AB7"),
            new("Indigo", "#3F51B5"),      new("Blue", "#2196F3"),
            new("Light blue", "#03A9F4"),  new("Cyan", "#00BCD4"),
            new("Teal", "#009688"),        new("Green", "#4CAF50"),
            new("Lime", "#CDDC39"),        new("Amber", "#FFC107"),
            new("Orange", "#FF9800"),      new("Deep orange", "#FF5722"),
        };

        private bool loading = true;

        public SettingsWindow()
        {
            InitializeComponent();
            PrimaryBox.ItemsSource = Palette;
            SecondaryBox.ItemsSource = Palette;
            LoadFromSettings();
            ThemeService.Attach(this);
        }

        private void LoadFromSettings()
        {
            loading = true;
            var s = AppSettings.Current;

            var modes = ModeBox.Items.OfType<ComboBoxItem>().ToList();
            ModeBox.SelectedItem = modes.FirstOrDefault(i => (string)i.Tag == s.Mode) ?? modes[1];
            PrimaryBox.SelectedItem = Palette.FirstOrDefault(c => c.Hex == s.PrimaryColor) ?? Palette[13];
            SecondaryBox.SelectedItem = Palette.FirstOrDefault(c => c.Hex == s.SecondaryColor) ?? Palette[6];
            AntiAliasCheck.IsChecked = s.AntiAlias;

            loading = false;
        }

        private void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (loading) return;

            var s = AppSettings.Current;
            s.Mode = (ModeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? s.Mode;
            s.PrimaryColor = (PrimaryBox.SelectedItem as ColorOption)?.Hex ?? s.PrimaryColor;
            s.SecondaryColor = (SecondaryBox.SelectedItem as ColorOption)?.Hex ?? s.SecondaryColor;
            s.AntiAlias = AntiAliasCheck.IsChecked == true;

            ThemeService.Apply(s);
            s.Save();
        }

        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            AppSettings.ResetToDefaults();
            LoadFromSettings();
            ThemeService.Apply(AppSettings.Current);
            AppSettings.Current.Save();
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}