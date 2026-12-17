using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PlotterTool.Core.Domain.Image;
using PlotterTool.Core.Domain.Shapes;
using SkiaSharp;

namespace PlotterTool.UI.Views.Dialogs;

public partial class EdgeDetectionWindow : Window
{
    private byte[]? _imageData;
    private int _imageWidth;
    private int _imageHeight;
    private List<ShapeObject>? _resultShapes;

    public EdgeDetectionWindow()
    {
        InitializeComponent();
    }

    private void LoadImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Image files (*.png;*.jpg;*.jpeg;*.bmp;*.tiff)|*.png;*.jpg;*.jpeg;*.bmp;*.tiff|All files (*.*)|*.*"
        };

        if (dialog.ShowDialog() == true)
        {
            _imageData = File.ReadAllBytes(dialog.FileName);
            var bitmap = new BitmapImage(new Uri(dialog.FileName));
            OriginalImage.Source = bitmap;
            OriginalPlaceholder.Visibility = Visibility.Collapsed;
            _imageWidth = bitmap.PixelWidth;
            _imageHeight = bitmap.PixelHeight;
        }
    }

    private void AutoDetect_Click(object sender, RoutedEventArgs e)
    {
        if (_imageData == null) return;

        var methodStr = (MethodBox.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Tag?.ToString() ?? "EdgeDetection";
        var method = Enum.TryParse<ImageVectorizer.VectorizeMode>(methodStr, true, out var m) ? m : ImageVectorizer.VectorizeMode.EdgeDetection;
        double thresh1 = double.TryParse(CannyThresh1.Text, out var t1) ? t1 : 50;
        double thresh2 = double.TryParse(CannyThresh2.Text, out var t2) ? t2 : 150;
        double simplifyEps = double.TryParse(SimplifyEps.Text, out var se) ? se : 1.0;
        double minArea = double.TryParse(MinArea.Text, out var ma) ? ma : 100;
        bool invert = InvertCheck.IsChecked == true;

        try
        {
            var settings = new ImageVectorizer.VectorizeSettings
            {
                Mode = method,
                Threshold1 = thresh1,
                Threshold2 = thresh2,
                MinArea = (int)minArea,
                Epsilon = simplifyEps,
                Invert = invert
            };

            _resultShapes = ImageVectorizer.Vectorize(_imageData, settings);

            // Create preview bitmap
            var previewBmp = CreatePreviewBitmap(_imageData, _imageWidth, _imageHeight, _resultShapes);
            PreviewImage.Source = previewBmp;
            PreviewPlaceholder.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Vectorization failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        _imageData = null;
        _resultShapes = null;
        OriginalImage.Source = null;
        PreviewImage.Source = null;
        OriginalPlaceholder.Visibility = Visibility.Visible;
        PreviewPlaceholder.Visibility = Visibility.Visible;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    public List<ShapeObject>? GetResultShapes()
    {
        return _resultShapes;
    }

    private static WriteableBitmap CreatePreviewBitmap(byte[] imageData, int width, int height, List<ShapeObject>? shapes)
    {
        var bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);

        using (var stream = new System.IO.MemoryStream(imageData))
        {
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];
            bitmap.Lock();
            try
            {
                var stride = width * 4;
                var pixels = new byte[stride * height];
                frame.CopyPixels(pixels, stride, 0);
                bitmap.WritePixels(new System.Windows.Int32Rect(0, 0, width, height), pixels, stride, 0);
            }
            finally
            {
                bitmap.Unlock();
            }
        }

        if (shapes != null && shapes.Count > 0)
        {
            bitmap.Lock();
            try
            {
                var stride = width * 4;
                var pixels = new byte[stride * height];
                bitmap.CopyPixels(pixels, stride, 0);

                // Draw simplified - just draw shape bounds as rectangles
                var color = Colors.LimeGreen;
                foreach (var shape in shapes)
                {
                    int x = (int)shape.X;
                    int y = (int)shape.Y;
                    int w = (int)shape.Width;
                    int h = (int)shape.Height;

                    // Draw rectangle outline
                    for (int i = x; i < x + w && i < width; i++)
                    {
                        if (y >= 0 && y < height) SetPixel(pixels, stride, i, y, color);
                        if (y + h >= 0 && y + h < height) SetPixel(pixels, stride, i, y + h, color);
                    }
                    for (int j = y; j < y + h && j < height; j++)
                    {
                        if (x >= 0 && x < width) SetPixel(pixels, stride, x, j, color);
                        if (x + w >= 0 && x + w < width) SetPixel(pixels, stride, x + w, j, color);
                    }
                }

                bitmap.WritePixels(new System.Windows.Int32Rect(0, 0, width, height), pixels, stride, 0);
            }
            finally
            {
                bitmap.Unlock();
            }
        }

        return bitmap;
    }

    private static void SetPixel(byte[] pixels, int stride, int x, int y, Color color)
    {
        int index = y * stride + x * 4;
        if (index + 3 < pixels.Length)
        {
            pixels[index] = color.B;
            pixels[index + 1] = color.G;
            pixels[index + 2] = color.R;
            pixels[index + 3] = color.A;
        }
    }
}