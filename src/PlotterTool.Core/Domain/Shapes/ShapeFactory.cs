using PlotterTool.Core.Domain.Shapes;
using SkiaSharp;

namespace PlotterTool.Core.Domain.Shapes
{
    /// <summary>
    /// Fabrik för att skapa standardformer.
    /// </summary>
    public static class ShapeFactory
    {
        private static int _idCounter = 0;

        public static int NextId() => ++_idCounter;

        public static void ResetIdCounter(int start = 0) => _idCounter = start;

        /// <summary>
        /// Skapar en rektangel.
        /// </summary>
        public static ShapeObject CreateRect(float x, float y, float width, float height, float penWidth = 0.3f)
        {
            return new ShapeObject
            {
                Id = NextId(),
                ShapeType = ShapeType.Rect,
                X = x,
                Y = y,
                Width = width,
                Height = height,
                PenWidth = penWidth,
                Fill = FillMode.None,
                DrawOutline = true
            };
        }

        /// <summary>
        /// Skapar en avrundad rektangel.
        /// </summary>
        public static ShapeObject CreateRoundRect(float x, float y, float width, float height, float radius, float penWidth = 0.3f)
        {
            return new ShapeObject
            {
                Id = NextId(),
                ShapeType = ShapeType.RoundRect,
                X = x,
                Y = y,
                Width = width,
                Height = height,
                Radius = radius,
                PenWidth = penWidth,
                Fill = FillMode.None,
                DrawOutline = true
            };
        }

        /// <summary>
        /// Skapar en cirkel.
        /// </summary>
        public static ShapeObject CreateCircle(float x, float y, float diameter, float penWidth = 0.3f)
        {
            return new ShapeObject
            {
                Id = NextId(),
                ShapeType = ShapeType.Circle,
                X = x,
                Y = y,
                Width = diameter,
                Height = diameter,
                PenWidth = penWidth,
                Fill = FillMode.None,
                DrawOutline = true
            };
        }

        /// <summary>
        /// Skapar en triangel.
        /// </summary>
        public static ShapeObject CreateTriangle(float x, float y, float width, float height, float penWidth = 0.3f)
        {
            return new ShapeObject
            {
                Id = NextId(),
                ShapeType = ShapeType.Triangle,
                X = x,
                Y = y,
                Width = width,
                Height = height,
                PenWidth = penWidth,
                Fill = FillMode.None,
                DrawOutline = true
            };
        }

        /// <summary>
        /// Skapar en textform.
        /// </summary>
        public static ShapeObject CreateText(float x, float y, string text, string fontFamily, float fontSize, float penWidth = 0.3f)
        {
            // Estimate bounds - will be refined on render
            var estWidth = text.Length * fontSize * 0.6f;
            var estHeight = fontSize * 1.2f;

            return new ShapeObject
            {
                Id = NextId(),
                ShapeType = ShapeType.Text,
                X = x,
                Y = y,
                Width = estWidth,
                Height = estHeight,
                PenWidth = penWidth,
                Fill = FillMode.None,
                DrawOutline = true,
                Text = text,
                FontFamily = fontFamily,
                FontSize = fontSize
            };
        }

        /// <summary>
        /// Skapar en form från en SKPath (t.ex. från SVG-import eller boolesk operation).
        /// </summary>
        public static ShapeObject CreateFromPath(SKPath path, float penWidth = 0.3f)
        {
            var bounds = new SKRect();
            path.GetBounds(out bounds);

            var shape = new ShapeObject
            {
                Id = NextId(),
                ShapeType = ShapeType.Path,
                IsPath = true,
                X = bounds.Left,
                Y = bounds.Top,
                Width = bounds.Width,
                Height = bounds.Height,
                PenWidth = penWidth,
                Fill = FillMode.None,
                DrawOutline = true
            };
            shape.SetPathData(path);
            return shape;
        }

        /// <summary>
        /// Duplicerar en form (deep copy av geometri och inställningar).
        /// </summary>
        public static ShapeObject Duplicate(ShapeObject source, float offsetX = 5f, float offsetY = 5f)
        {
            var copy = new ShapeObject
            {
                Id = NextId(),
                ShapeType = source.ShapeType,
                IsPath = source.IsPath,
                X = source.X + offsetX,
                Y = source.Y + offsetY,
                Width = source.Width,
                Height = source.Height,
                Rotation = source.Rotation,
                Radius = source.Radius,
                PenWidth = source.PenWidth,
                Fill = source.Fill,
                FillSpacing = source.FillSpacing,
                FillAngle = source.FillAngle,
                InsetCount = source.InsetCount,
                DrawOutline = source.DrawOutline,
                Text = source.Text,
                FontFamily = source.FontFamily,
                FontSize = source.FontSize
            };

            if (source.PathData != null)
                copy.SetPathData(source.PathData);

            return copy;
        }
    }
}