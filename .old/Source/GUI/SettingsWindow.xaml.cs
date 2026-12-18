using PlotterTool.Modules.Themes;
using PlotterTool.src.Modules.MainWindow;
using System.Globalization;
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
        static readonly ColorOption[] AccentPalette =
        {
            new("Red", "#F44336"),         new("Pink", "#E91E63"),
            new("Purple", "#9C27B0"),      new("Deep purple", "#673AB7"),
            new("Indigo", "#3F51B5"),      new("Blue", "#2196F3"),
            new("Light blue", "#03A9F4"),  new("Cyan", "#00BCD4"),
            new("Teal", "#009688"),        new("Green", "#4CAF50"),
            new("Lime", "#CDDC39"),        new("Amber", "#FFC107"),
            new("Orange", "#FF9800"),      new("Deep orange", "#FF5722"),
        };

        static readonly ColorOption[] CanvasPalette =
        [
            new("Theme default", ""),
            new("Pitch black", "#121212"),
            new("Charcoal", "#1E1E1E"),
            new("Dark slate", "#252526"),
            new("Midnight", "#1A202C"),
            new("Soft gray", "#E5E7EB"),
            new("Off-white", "#F5F5F5"),
            new("Pure white", "#FFFFFF"),
        ];

        static readonly ColorOption[] StrokePalette =
        [
            new("Theme default", ""),
            new("White", "#FFFFFF"),
            new("Black", "#111111"),
            .. AccentPalette
        ];

        static readonly double[] SnapDistances = { 0.5, 1, 2, 5, 10, 20 };
        static readonly int[] AutoSaveIntervals = { 1, 2, 5, 10, 15, 30 };
        static readonly int[] BaudRates = { 9600, 19200, 38400, 57600, 115200, 250000 };
        static readonly int[] DecimalOptions = { 1, 2, 3, 4 };

        bool loading = true;

        public record ColorOption(string Name, string Hex)
        {
            public Brush Brush => string.IsNullOrWhiteSpace(Hex)
                ? Brushes.Transparent
                : new SolidColorBrush((Color)ColorConverter.ConvertFromString(Hex));
        }

        public SettingsWindow()
        {
            InitializeComponent();

            PrimaryBox.ItemsSource = AccentPalette;
            SecondaryBox.ItemsSource = AccentPalette;
            CanvasBox.ItemsSource = CanvasPalette;
            ShapeColorBox.ItemsSource = StrokePalette;
            SelectionColorBox.ItemsSource = StrokePalette;

            SnapBox.ItemsSource = SnapDistances;
            AutoSaveBox.ItemsSource = AutoSaveIntervals;
            BaudDefaultBox.ItemsSource = BaudRates;
            DecimalsBox.ItemsSource = DecimalOptions;

            LoadFromSettings();
            ThemeService.Attach(this);
        }

        void LoadFromSettings()
        {
            loading = true;
            var s = AppSettings.Current;

            // Appearance
            var modes = ModeBox.Items.OfType<ComboBoxItem>().ToList();
            ModeBox.SelectedItem = modes.FirstOrDefault(i => (string)i.Tag == s.Mode) ?? modes[1];
            PrimaryBox.SelectedItem = AccentPalette.FirstOrDefault(c => c.Hex.Equals(s.PrimaryColor, StringComparison.OrdinalIgnoreCase))
                ?? AccentPalette.FirstOrDefault(c => c.Hex == "#FF5722")
                ?? AccentPalette.FirstOrDefault();

            SecondaryBox.SelectedItem = AccentPalette.FirstOrDefault(c => c.Hex.Equals(s.SecondaryColor, StringComparison.OrdinalIgnoreCase))
                ?? AccentPalette.FirstOrDefault(c => c.Hex == "#03A9F4")
                ?? AccentPalette.FirstOrDefault();

            CanvasBox.SelectedItem = CanvasPalette.FirstOrDefault(c => c.Hex.Equals(s.CanvasColor, StringComparison.OrdinalIgnoreCase))
                ?? CanvasPalette.FirstOrDefault();

            ShapeColorBox.SelectedItem = StrokePalette.FirstOrDefault(c => c.Hex.Equals(s.ShapeColor, StringComparison.OrdinalIgnoreCase))
                ?? StrokePalette.FirstOrDefault();

            SelectionColorBox.SelectedItem = StrokePalette.FirstOrDefault(c => c.Hex.Equals(s.SelectionColor, StringComparison.OrdinalIgnoreCase))
                ?? StrokePalette.FirstOrDefault(c => c.Hex == "#03A9F4")
                ?? StrokePalette.LastOrDefault();

            AntiAliasCheck.IsChecked = s.AntiAlias;
            ShowGridCheck.IsChecked = s.ShowGridOnStart;
            HandleSlider.Value = Math.Clamp(s.HandleSize, 6, 16);

            // Editor
            SnapCheck.IsChecked = s.SnapByDefault;
            SnapBox.SelectedItem = SnapDistances.Contains(s.SnapDistance) ? s.SnapDistance : 5.0;
            ZoomSlider.Value = Math.Clamp(s.ZoomSpeed, 0.5, 3.0);
            UndoSlider.Value = Math.Clamp(s.UndoSteps, 10, 200);
            ConfirmClearCheck.IsChecked = s.ConfirmBeforeClear;
            AutoSaveCheck.IsChecked = s.AutoSaveEnabled;
            AutoSaveBox.SelectedItem = AutoSaveIntervals.Contains(s.AutoSaveIntervalMinutes) ? s.AutoSaveIntervalMinutes : 5;

            // Machine
            BedWidthText.Text = s.DefaultBedWidth.ToString(CultureInfo.InvariantCulture);
            BedHeightText.Text = s.DefaultBedHeight.ToString(CultureInfo.InvariantCulture);
            DrawFeedBox.Text = s.DefaultDrawSpeed.ToString(CultureInfo.InvariantCulture);
            TravelFeedBox.Text = s.DefaultTravelSpeed.ToString(CultureInfo.InvariantCulture);
            BaudDefaultBox.SelectedItem = BaudRates.Contains(s.DefaultBaudRate) ? s.DefaultBaudRate : 115200;
            AutoConnectCheck.IsChecked = s.AutoConnectLastPort;

            // G-code
            DecimalsBox.SelectedItem = DecimalOptions.Contains(s.GcodeDecimals) ? s.GcodeDecimals : 3;
            CommentsCheck.IsChecked = s.IncludeGcodeComments;
            OptimizeCheck.IsChecked = s.OptimizePathOrder;
            HeaderText.Text = s.CustomHeader;
            FooterText.Text = s.CustomFooter;
            ImportMarginText.Text = s.ImageImportMargin.ToString(CultureInfo.InvariantCulture);

            loading = false;
        }

        void Setting_Changed(object sender, RoutedEventArgs e)
        {
            if (loading) return;

            var s = AppSettings.Current;

            // Appearance
            s.Mode = (ModeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? s.Mode;
            s.PrimaryColor = (PrimaryBox.SelectedItem as ColorOption)?.Hex ?? s.PrimaryColor;
            s.SecondaryColor = (SecondaryBox.SelectedItem as ColorOption)?.Hex ?? s.SecondaryColor;
            s.CanvasColor = (CanvasBox.SelectedItem as ColorOption)?.Hex ?? s.CanvasColor;
            s.ShapeColor = (ShapeColorBox.SelectedItem as ColorOption)?.Hex ?? s.ShapeColor;
            s.SelectionColor = (SelectionColorBox.SelectedItem as ColorOption)?.Hex ?? s.SelectionColor;
            s.AntiAlias = AntiAliasCheck.IsChecked == true;
            s.ShowGridOnStart = ShowGridCheck.IsChecked == true;
            s.HandleSize = (int)Math.Round(HandleSlider.Value);

            // Editor
            s.SnapByDefault = SnapCheck.IsChecked == true;
            if (SnapBox.SelectedItem is double snap) s.SnapDistance = snap;
            s.ZoomSpeed = Math.Round(ZoomSlider.Value, 1);
            s.UndoSteps = (int)Math.Round(UndoSlider.Value);
            s.ConfirmBeforeClear = ConfirmClearCheck.IsChecked == true;
            s.AutoSaveEnabled = AutoSaveCheck.IsChecked == true;
            if (AutoSaveBox.SelectedItem is int interval) s.AutoSaveIntervalMinutes = interval;

            // Machine
            s.DefaultBedWidth = ParsePositiveDouble(BedWidthText, s.DefaultBedWidth, 10, 5000);
            s.DefaultBedHeight = ParsePositiveDouble(BedHeightText, s.DefaultBedHeight, 10, 5000);
            s.DefaultDrawSpeed = ParsePositiveDouble(DrawFeedBox, s.DefaultDrawSpeed, 1, 60000);
            s.DefaultTravelSpeed = ParsePositiveDouble(TravelFeedBox, s.DefaultTravelSpeed, 1, 60000);
            if (BaudDefaultBox.SelectedItem is int baud) s.DefaultBaudRate = baud;
            s.AutoConnectLastPort = AutoConnectCheck.IsChecked == true;

            // G-code
            if (DecimalsBox.SelectedItem is int decimals) s.GcodeDecimals = decimals;
            s.IncludeGcodeComments = CommentsCheck.IsChecked == true;
            s.OptimizePathOrder = OptimizeCheck.IsChecked == true;
            s.CustomHeader = HeaderText.Text;
            s.CustomFooter = FooterText.Text;
            s.ImageImportMargin = ParsePositiveDouble(ImportMarginText, s.ImageImportMargin, 0, 500);

            ThemeService.Apply(s);
            s.Save();
        }

        static double ParsePositiveDouble(TextBox box, double fallback, double min, double max)
        {
            string raw = box.Text.Trim();
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.CurrentCulture, out double val) ||
                double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out val))
            {
                val = Math.Clamp(val, min, max);
                box.Text = val.ToString(CultureInfo.InvariantCulture);
                return val;
            }

            box.Text = fallback.ToString(CultureInfo.InvariantCulture);
            return fallback;
        }

        void Reset_Click(object sender, RoutedEventArgs e)
        {
            AppSettings.ResetToDefaults();
            LoadFromSettings();
            ThemeService.Apply(AppSettings.Current);
        }

        void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}