using Dark.Net;

using Microsoft.Extensions.DependencyInjection;

using System.Globalization;
using System.Windows;
using System.Windows.Media;

using FluentDialogs;
using FluentDialogs.Services;
using FluentDialogs.Models;
using FluentDialogs.Abstractions;
using FluentDialogs.Enums;

using MessageBoxOptions = FluentDialogs.Models.MessageBoxOptions;

namespace PlotterTool
{
    public partial class MainWindow : Window
    {

        // TODO: Spara maskin inställningar mellan sessioner. (Sparas i .PTPROJECT filen)
        // TODO: SVG Import/export.
        // TODO: Statistik som visar hur många punkter, hur lång tid plottern kommer att ta, mm.
        // TODO: Gör koden bli mer läsbar genom att dela upp den i flera filer och klasser, samt lägga till kommentarer och byta namn på variabler.
        // TODO: Gör så att man kan skala GUI element
        // TODO: Gör så att kordenaternas origin även ändras om maskin origin ändras.
        // TODO: Implementera squiggle algorithm för att konvertera bilder till linjer och punkter, liknande edge detetction
        // TODO: Stöd för enlinjers-typsnitt (Hershey/stick fonts) så att text kan ritas i ett drag utan dubbla konturer.
        // TODO: Lager och pennbyten (M0-paus i G-code) för utskrifter med flera färger/pennor.
        // TODO: Konfigurerbara hastigheter (FeedDraw/FeedTravel) samt fördröjning (dwell/G4) vid penna ner/upp för att undvika bläckfläckar.
        // TODO: Dry-run / "Frame"-funktion som kör runt yttermåtten med pennan uppe för att kontrollera pappersplacering.
        // TODO: Utöka fyllning med cross-hatch, marginal till konturen (inset) och sammanhängande sicksack utan pennlyft.
        // TODO: Verktyg för att justera och centrera objekt (Align Left/Center/Right, centrera på bädden).
        // TODO: Lagerlista / objektpanel för att se, låsa, dölja och ändra ordning på former.
        // TODO: Filtrera bort överlappande/dubbla linjer så att plottern inte ritar samma sträcka två gånger.

        public readonly IMessageBoxService _dialogs = App.Services!.GetRequiredService<IMessageBoxService>(); private bool _closeConfirmed;
        private bool _confirming;

        private static string Fmt(float v) => v.ToString("0.##", CultureInfo.CurrentCulture);
        private bool redrawRequested;

        private void RequestRedraw() => redrawRequested = true;

        private void OnRendering(object? sender, EventArgs e)
        {
            if (!redrawRequested) return;
            redrawRequested = false;
            ShapeObjectLayer.InvalidateVisual();
        }

        public MainWindow()
        {
            InitializeComponent();

            CompositionTarget.Rendering += OnRendering;
            InitTheme();

            InitPlayback();
            InitUndoRedo();
            InitHotKeys();
            InitMachineControl();
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            FontFamilyBox.ItemsSource = Fonts.SystemFontFamilies
                .Select(f => f.Source)
                .Where(n => !n.Contains("Wingdings") && !n.Contains("Webdings") && !n.Contains("Symbol"))
                .OrderBy(n => n)
                .ToList();
            
            CenterView();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (_closeConfirmed || !isDirty)
            {
                base.OnClosing(e);
                return;
            }

            e.Cancel = true;
            if (_confirming) return;
            _ = ConfirmCloseAsync();
        }

        private async Task ConfirmCloseAsync()
        {
            _confirming = true;
            try
            {
                var result = await _dialogs.ShowAsync(new MessageBoxOptions
                {
                    Title = "PlotterTool",
                    Message = "You have unsaved changes. Save before closing?",
                    Icon = MessageBoxIcon.Warning,
                    CustomButtons =
                    [
                        new() { Text = "Save",       Result = MessageBoxResult.Yes, Style = ButtonStyle.Primary, IsDefault = true },
                        new() { Text = "Don't save", Result = MessageBoxResult.No },
                        new() { Text = "Cancel",     Result = MessageBoxResult.Cancel, IsCancel = true },
                    ]
                });

                if (result == MessageBoxResult.Cancel) return;

                if (result == MessageBoxResult.Yes)
                {
                    SaveProject(this, new RoutedEventArgs());
                    if (isDirty) return; 
                }

                _closeConfirmed = true;
                Close();
            }
            finally
            {
                _confirming = false;
            }
        }
        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            drawPaint.Dispose();
            travelPaint.Dispose();
            penPaint.Dispose();
            doneDrawBuilder.Dispose();
            doneTravelBuilder.Dispose();
            doneDraw?.Dispose();
            doneTravel?.Dispose();
            gridMinorPaint.Dispose();
            gridMajorPaint.Dispose();
            bedBorderPaint.Dispose();
            gridMinorPath?.Dispose();
            gridMajorPath?.Dispose();
            AppSettings.Changed -= OnSettingsChanged;
            CompositionTarget.Rendering -= OnRendering;
            panSurface?.Dispose();
            panSurface = null;
        }
    }
}