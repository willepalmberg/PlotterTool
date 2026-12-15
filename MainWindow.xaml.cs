using FluentDialogs.Abstractions;
using FluentDialogs.Enums;
using MaterialDesignThemes.Wpf;
using Microsoft.Extensions.DependencyInjection;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MessageBoxOptions = FluentDialogs.Models.MessageBoxOptions;

namespace PlotterTool
{
    public partial class MainWindow : Window
    {
        // TODO: SVG Import/export.
        // TODO: Gör koden bli mer läsbar genom att dela upp den i flera filer och klasser, samt lägga till kommentarer och byta namn på variabler.
        // TODO: Gör så att man kan skala GUI element.
        // TODO: Gör så att kordenaternas origin även ändras om maskin origin ändras.
        // TODO: Implementera squiggle algorithm för att konvertera bilder till linjer och punkter, liknande edge detetction.
        // TODO: Stöd för enlinjers-typsnitt (Hershey/stick fonts) så att text kan ritas i ett drag utan dubbla konturer.
        // TODO: Lager och pennbyten (M0-paus i G-code) för utskrifter med flera färger/pennor.
        // TODO: Dry-run / "Frame"-funktion som kör runt yttermåtten med pennan uppe för att kontrollera pappersplacering.
        // TODO: Verktyg för att justera och centrera objekt (Align Left/Center/Right, centrera på bädden).
        // TODO: Lagerlista / objektpanel för att se, låsa, dölja och ändra ordning på former.
        // TODO: Filtrera bort överlappande/dubbla linjer så att plottern inte ritar samma sträcka två gånger.
        // TODO: Cirklar innanför former med Difference fungerar inte.
        // TODO: Concentric fill på en form med roundrect som hål genererar inte gcode korrekt

        public readonly IMessageBoxService _dialogs = App.Services!.GetRequiredService<IMessageBoxService>(); bool _closeConfirmed;
        bool _confirming;

        public MainWindow()
        {
            InitializeComponent();

            CompositionTarget.Rendering += OnRendering;
            AppSettings.Changed += ApplySettings;
            InitTheme();

            InitPlayback();
            InitUndoRedo();
            InitHotKeys();
            InitMachineControl();
            ApplySettings();
            ShowSpeeds();
        }

        static string Fmt(float v) => v.ToString("0.##", CultureInfo.CurrentCulture);

        void ApplySettings()
        {
            var s = AppSettings.Current;
            Workspace.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s.CanvasColor));
            // Update SkiaSharp paints (AntiAlias, ShapeColor, SelectionColor, HandleSize) and redraw:
            ShapeObjectLayer.InvalidateVisual();
            ConfigureAutoSaveTimer(s.AutoSaveEnabled, s.AutoSaveIntervalMinutes);
        }

        bool redrawRequested;

        void RequestRedraw() => redrawRequested = true;

        private void OnRendering(object? sender, EventArgs e)
        {
            if (fillDeferred && !FillInteractionActive)
            {
                fillDeferred = false;
                redrawRequested = true;
            }

            if (!redrawRequested) return;
            redrawRequested = false;
            ShapeObjectLayer.InvalidateVisual();
        }

        async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            FontFamilyBox.ItemsSource = Fonts.SystemFontFamilies
                .Select(f => f.Source)
                .Where(n => !n.Contains("Wingdings") && !n.Contains("Webdings") && !n.Contains("Symbol"))
                .OrderBy(n => n)
                .ToList();

            ShowGridCheckbox.IsChecked = AppSettings.Current.ShowGridOnStart;

            snappingEnabled = true;
            ToggledIcon.Kind = PackIconKind.MagnetOn;

            ConfigureAutoSave();
            AppSettings.Changed += ConfigureAutoSave;
            await CheckAutoSaveRecoveryAsync();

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

        async Task ConfirmCloseAsync()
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
                        new() { Text = "Save", Result = MessageBoxResult.Yes, Style = ButtonStyle.Primary, IsDefault = true },
                        new() { Text = "Don't save", Result = MessageBoxResult.No },
                        new() { Text = "Cancel", Result = MessageBoxResult.Cancel, IsCancel = true },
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
            fillPreviewPaint.Dispose();
            panSurface?.Dispose();
            panSurface = null;
            AppSettings.Changed -= OnSettingsChanged;
            CompositionTarget.Rendering -= OnRendering;
            AppSettings.Changed -= ConfigureAutoSave;
            _autoSaveTimer?.Stop();
            ClearAutoSaveRecovery();
        }
    }
}