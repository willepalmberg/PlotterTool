using OpenCvSharp;
using PlotterTool.Core.Domain.Shapes;
using SkiaSharp;
using System.Collections.Generic;

namespace PlotterTool.Core.Domain.Image
{
    /// <summary>
    /// Konverterar bilder till vektorgrafik (former).
    /// </summary>
    public static class ImageVectorizer
    {
        public enum VectorizeMode
        {
            EdgeDetection,
            Threshold,
            ColorQuantization
        }

        public class VectorizeSettings
        {
            public VectorizeMode Mode { get; set; } = VectorizeMode.EdgeDetection;
            public double Threshold1 { get; set; } = 50;
            public double Threshold2 { get; set; } = 150;
            public int MinArea { get; set; } = 10;
            public double Epsilon { get; set; } = 1.0;
            public bool Invert { get; set; } = false;
        }

        /// <summary>
        /// Vektorisera en bild till former.
        /// </summary>
        public static List<ShapeObject> Vectorize(byte[] imageData, VectorizeSettings? settings = null)
        {
            settings ??= new VectorizeSettings();
            var shapes = new List<ShapeObject>();

            using var mat = Mat.FromImageData(imageData, settings.Invert ? ImreadModes.Grayscale : ImreadModes.Color);
            if (mat.Empty()) return shapes;

            Mat gray;
            if (mat.Channels() > 1)
            {
                gray = new Mat();
                Cv2.CvtColor(mat, gray, ColorConversionCodes.BGR2GRAY);
            }
            else
            {
                gray = mat.Clone();
            }

            Mat edges;
            if (settings.Mode == VectorizeMode.EdgeDetection)
            {
                edges = new Mat();
                Cv2.Canny(gray, edges, settings.Threshold1, settings.Threshold2);
            }
            else
            {
                edges = new Mat();
                Cv2.Threshold(gray, edges, settings.Threshold1, 255, ThresholdTypes.Binary);
            }

            var contours = new OpenCvSharp.Point[][] { };
            var hierarchy = new HierarchyIndex[0];
            Cv2.FindContours(edges, out contours, out hierarchy, RetrievalModes.Tree, ContourApproximationModes.ApproxSimple);

            int id = 0;
            for (int i = 0; i < contours.Length; i++)
            {
                var contour = contours[i];
                if (contour.Length < 3) continue;

                double area = Cv2.ContourArea(contour);
                if (area < settings.MinArea) continue;

                // Approximate polygon
                var approx = Cv2.ApproxPolyDP(contour, settings.Epsilon, true);
                if (approx.Length < 3) continue;

                // Convert to ShapeObject
                var shape = new ShapeObject
                {
                    Id = ++id,
                    ShapeType = ShapeType.Path,
                    IsPath = true,
                    PenWidth = 0.3f,
                    Fill = FillMode.None,
                    DrawOutline = true
                };

                using var builder = new SKPathBuilder();
                builder.MoveTo((float)approx[0].X, (float)approx[0].Y);
                for (int j = 1; j < approx.Length; j++)
                    builder.LineTo((float)approx[j].X, (float)approx[j].Y);
                builder.Close();

                var bounds = new SKRect();
                builder.Detach().GetBounds(out bounds);
                shape.X = bounds.Left;
                shape.Y = bounds.Top;
                shape.Width = bounds.Width;
                shape.Height = bounds.Height;
                shape.SetPathData(builder.Detach());

                shapes.Add(shape);
            }

            return shapes;
        }

        /// <summary>
        /// Vektorisera från fil.
        /// </summary>
        public static List<ShapeObject> VectorizeFromFile(string filePath, VectorizeSettings? settings = null)
        {
            var data = File.ReadAllBytes(filePath);
            return Vectorize(data, settings);
        }
    }
}