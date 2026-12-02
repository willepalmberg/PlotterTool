using Dark.Net;
using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;


namespace PlotterTool
{

    public partial class MainWindow : Window
    {
        private static string Fmt(float v) => v.ToString("0.##", CultureInfo.CurrentCulture);
        private bool dirty;
        private void RequestRedraw() => dirty = true;

        private TimeSpan lastRender;


        // TODO: Save/load Projekt med JSON så man kan spara och ladda projekt.
        // TODO: Spara maskin inställningar mellan sessioner.
        // TODO: SVG Import/export.
        // TODO: Lägg till shortcuts som CTRL+S för att spara projekt, CTRL+O för att öppna projekt, CTRL+Z för att ångra senaste ändringen, CTRL+Y för att göra om senaste ändringen, mm.
        // TODO: Statistik som visar hur många punkter, hur lång tid plottern kommer att ta, mm.
        // TODO: Text verktyg som kan skriva text på plottern.
        // TODO: Scanline fill för att fylla in former med linjer.
        // UNDONE: Lägg till en bar längst ner som visar vilka keybindings och knappar man kan använda just nu och vad de gör.
        // TODO: Gör Gihub sidan för applikationen.
        // TODO: Gör så att man kan ändra tema och stil i appen.
        // TODO: Gör koden bli mer läsbar genom att dela upp den i flera filer och klasser, samt lägga till kommentarer och byta namn på variabler.
        // TODO: Gör så att man kan skala GUI element
        // TODO: Gör så att kordenaternas origin även ändras om maskin origin ändras.
        // TODO: Implementera squiggle algorithm för att konvertera bilder till linjer och punnkter, liknande edge detetction
        // TODO: Fixa zoom text

        public MainWindow()
        {
            InitializeComponent();
            DarkNet.Instance.SetWindowThemeWpf(this, Theme.Dark);

            CompositionTarget.Rendering += OnRendering;

            InitPlayback();
            InitUndoRedo();
            InitHotKeys();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            CenterView();
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            if (!dirty) return;
            var t = ((RenderingEventArgs)e).RenderingTime;
            if ((t - lastRender).TotalMilliseconds < 16) return;
            lastRender = t;
            dirty = false;
            ShapeObjectLayer.InvalidateVisual();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (isDirty)
            {
                var result = MessageBox.Show("You have unsaved changes. Save before closing?",
                    "PlotterTool", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);

                if (result == MessageBoxResult.Cancel) { e.Cancel = true; return; }
                if (result == MessageBoxResult.Yes)
                {
                    SaveProject(this, new RoutedEventArgs());
                    if (isDirty) { e.Cancel = true; return; }
                }
            }
            base.OnClosing(e);
        }
    }
}