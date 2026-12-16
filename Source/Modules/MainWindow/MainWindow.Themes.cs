using PlotterTool.Modules.Themes;
using PlotterTool.src.Modules.MainWindow;
using SkiaSharp;
using SkiaSharp.Views.WPF;   // Color.ToSKColor()

namespace PlotterTool
{
    public partial class MainWindow
    {
        SKColor shapeColor = SKColors.Cyan;
        SKColor selectedColor = SKColors.Red;
        float handleSize = 8f;

        // Call once from the constructor, right after InitializeComponent()
        // Call once from the constructor, right after InitializeComponent()
        void InitTheme()
        {
            ThemeService.Attach(this);
            ShowGridCheckbox.IsChecked = AppSettings.Current.ShowGridOnStart;
            AppSettings.Changed += OnSettingsChanged;
            ThemeService.Apply(AppSettings.Current);
        }

        void OnSettingsChanged()
        {
            Dispatcher.Invoke(() =>
            {
                ApplyCanvasTheme();
                ConfigureAutoSave();
                UpdateMaxUndo(AppSettings.Current.UndoSteps);
                RequestRedraw();
            });
        }

        // Skia does not use WPF resources, so its colours have to be pushed in manually
        void ApplyCanvasTheme()
        {
            var s = ThemeService.Applied;
            var dark = ThemeService.IsDark(s);
            var secondary = ThemeService.Secondary(s).ToSKColor();

            // Background, bed and grid
            clearColor = ThemeService.Canvas(s).ToSKColor();
            bedBorderPaint.Color = dark ? new SKColor(0x50, 0x50, 0x50) : new SKColor(0x9E, 0x9E, 0x9E);
            gridMinorPaint.Color = dark ? SKColor.Parse("#1A1A1A") : new SKColor(0xCC, 0xCC, 0xCC);
            gridMajorPaint.Color = dark ? SKColor.Parse("#2A2A2A") : new SKColor(0x8A, 0x8A, 0x8A);

            // Shapes, selection & handle size
            shapeColor = ThemeService.Shape(s).ToSKColor();
            selectedColor = ThemeService.Selection(s).ToSKColor();
            HandleScreenSize = Math.Clamp(s.HandleSize, 6, 16);
            antialiasing = s.AntiAlias;

            // Selection UI (handles, marquee, multi-select frame) uses the secondary colour
            border.Color = secondary;
            dash.Color = secondary;
            fill.Color = secondary.WithAlpha(40);
            handleOutlinePaint.Color = secondary;
            handleStemPaint.Color = secondary;
            handleFillPaint.Color = SKColors.White;

            // Origin marker
            originPaintCenter.Color = dark ? SKColors.White : new SKColor(0x21, 0x21, 0x21);

            // G-code preview
            drawPaint.Color = dark ? SKColors.Red : new SKColor(0xD3, 0x2F, 0x2F);
            travelPaint.Color = dark ? SKColors.Blue : new SKColor(0x15, 0x65, 0xC0);
            penPaint.Color = dark ? SKColors.LightCyan : new SKColor(0x00, 0x83, 0x8F);

            // Anti-aliasing setting (grid paints stay aliased on purpose)
            // Anti-aliasing setting (grid paints stay aliased on purpose)
            foreach (var p in new[] { paint, fillPreviewPaint, drawPaint, travelPaint, penPaint, border, dash,
                                  bedBorderPaint, handleFillPaint, handleOutlinePaint,
                                  handleStemPaint, originPaintX, originPaintY, originPaintCenter })
                p.IsAntialias = s.AntiAlias;
        }
    }
}