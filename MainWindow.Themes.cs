using SkiaSharp;
using SkiaSharp.Views.WPF;   // Color.ToSKColor()

namespace PlotterTool
{
    public partial class MainWindow
    {
        private SKColor shapeColor = SKColors.Cyan;
        private SKColor selectedColor = SKColors.Red;

        // Call once from the constructor, right after InitializeComponent()
        private void InitTheme()
        {
            ThemeService.Attach(this);
            AppSettings.Changed += OnSettingsChanged;
            ThemeService.Apply(AppSettings.Current);   // raises Changed -> ApplyCanvasTheme
        }

        private void OnSettingsChanged()
        {
            Dispatcher.Invoke(() =>
            {
                ApplyCanvasTheme();
                RequestRedraw();
            });
        }

        // Skia does not use WPF resources, so its colours have to be pushed in manually
        private void ApplyCanvasTheme()
        {
            var s = ThemeService.Applied;
            bool dark = ThemeService.IsDark(s);
            var primary = ThemeService.Primary(s).ToSKColor();
            var secondary = ThemeService.Secondary(s).ToSKColor();

            // Background, bed and grid
            clearColor = dark ? new SKColor(0x19, 0x19, 0x19) : new SKColor(0xE6, 0xE6, 0xE6);
            bedBorderPaint.Color = dark ? new SKColor(0x50, 0x50, 0x50) : new SKColor(0x9E, 0x9E, 0x9E);
            gridMinorPaint.Color = dark ? new SKColor(0x5A, 0x5A, 0x5A) : new SKColor(0xCC, 0xCC, 0xCC);
            gridMajorPaint.Color = dark ? new SKColor(0xBF, 0xBF, 0xBF) : new SKColor(0x8A, 0x8A, 0x8A);

            // Shapes: selection uses the primary (accent) colour
            shapeColor = dark ? SKColors.Cyan : new SKColor(0x00, 0x6E, 0x8C);
            selectedColor = primary;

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
            foreach (var p in new[] { paint, drawPaint, travelPaint, penPaint, border, dash,
                                      bedBorderPaint, handleFillPaint, handleOutlinePaint,
                                      handleStemPaint, originPaintX, originPaintY, originPaintCenter })
                p.IsAntialias = s.AntiAlias;
        }
    }
}