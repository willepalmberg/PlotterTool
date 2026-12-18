using PlotterTool.Core.Domain.Fill;
using SkiaSharp;
using System.Collections.Generic;
using System.ComponentModel;

namespace PlotterTool.Core.Domain.Shapes
{
    /// <summary>
    /// Huvuddatamodell för en form i editorn.
    /// Innehåller all geometri, utseende och fyllningsinställningar.
    /// </summary>
    public class ShapeObject : INotifyPropertyChanged
    {
        // --- Identitet ---
        public int Id { get; set; }
        public ShapeType ShapeType { get; set; } = ShapeType.Rect;
        public bool IsPath { get; set; }

        // --- Geometri (världskoordinater, oroterat) ---
        private float _x, _y, _width, _height, _rotation, _radius;
        public float X { get => _x; set { if (SetField(ref _x, value)) OnGeometryChanged(); } }
        public float Y { get => _y; set { if (SetField(ref _y, value)) OnGeometryChanged(); } }
        public float Width { get => _width; set { if (SetField(ref _width, value)) OnGeometryChanged(); } }
        public float Height { get => _height; set { if (SetField(ref _height, value)) OnGeometryChanged(); } }
        public float Rotation { get => _rotation; set { if (SetField(ref _rotation, value)) OnGeometryChanged(); } }
        public float Radius { get => _radius; set { if (SetField(ref _radius, value)) OnGeometryChanged(); } }

        // --- Beräknade egenskaper ---
        public SKPoint Center => new(X + Width / 2f, Y + Height / 2f);
        public SKRect Bounds => new(X, Y, X + Width, Y + Height);

        // --- Utseende ---
        private float _penWidth = 0.3f;
        public float PenWidth { get => _penWidth; set { if (SetField(ref _penWidth, value)) OnPropertyChanged(nameof(PenWidth)); } }

        private bool _drawOutline = true;
        public bool DrawOutline { get => _drawOutline; set { if (SetField(ref _drawOutline, value)) OnPropertyChanged(nameof(DrawOutline)); } }

        // --- Fyllning ---
        private FillMode _fill = FillMode.None;
        public FillMode Fill { get => _fill; set { if (SetField(ref _fill, value)) OnPropertyChanged(nameof(Fill)); } }

        private float _fillSpacing = 1f;
        public float FillSpacing { get => _fillSpacing; set { if (SetField(ref _fillSpacing, value)) OnPropertyChanged(nameof(FillSpacing)); } }

        private float _fillAngle;
        public float FillAngle { get => _fillAngle; set { if (SetField(ref _fillAngle, value)) OnPropertyChanged(nameof(FillAngle)); } }

        private int _insetCount;
        public int InsetCount { get => _insetCount; set { if (SetField(ref _insetCount, value)) OnPropertyChanged(nameof(InsetCount)); } }

        // --- Text-specifika ---
        private string _text = "Text";
        public string Text { get => _text; set { if (SetField(ref _text, value)) OnPropertyChanged(nameof(Text)); } }

        private string _fontFamily = "Arial";
        public string FontFamily { get => _fontFamily; set { if (SetField(ref _fontFamily, value)) OnPropertyChanged(nameof(FontFamily)); } }

        private float _fontSize = 12f;
        public float FontSize { get => _fontSize; set { if (SetField(ref _fontSize, value)) OnPropertyChanged(nameof(FontSize)); } }

        // --- Fyllningscache (transient, ej serialiserad) ---
        public List<List<SKPoint>>? FillPaths { get; set; }
        public long FillCacheKey { get; set; }

        // --- Selection/Interaction state (transient) ---
        public bool IsSelected { get; set; }
        public bool IsHovered { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged(string propertyName)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        protected bool SetField<T>(ref T field, T value, string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName ?? "");
            return true;
        }

        private void OnGeometryChanged()
        {
            OnPropertyChanged("Center");
            OnPropertyChanged("Bounds");
            FillPaths = null; // Invalidate fill cache
            FillCacheKey = 0;
        }

        // --- Geometri-konvertering ---

        public SKRect ToSKRect() => Bounds;

        public List<List<SKPoint>> ToSKContours()
        {
            var contours = new List<List<SKPoint>>();
            var path = GetRawPath();
            if (path == null) return contours;

            using var it = path.CreateRawIterator();
            var pts = new SKPoint[4];
            SKPathVerb verb;
            List<SKPoint>? cur = null;

            while ((verb = it.Next(pts)) != SKPathVerb.Done)
            {
                switch (verb)
                {
                    case SKPathVerb.Move:
                        if (cur != null && cur.Count > 0)
                            contours.Add(cur);
                        cur = new List<SKPoint> { pts[0] };
                        break;
                    case SKPathVerb.Line:
                    case SKPathVerb.Quad:
                    case SKPathVerb.Conic:
                    case SKPathVerb.Cubic:
                        if (cur != null) cur.Add(pts[pts.Length - 1]);
                        break;
                    case SKPathVerb.Close:
                        if (cur != null && cur.Count > 0)
                        {
                            cur.Add(cur[0]);
                            contours.Add(cur);
                            cur = null;
                        }
                        break;
                }
            }
            if (cur != null && cur.Count > 0)
            {
                cur.Add(cur[0]);
                contours.Add(cur);
            }
            return contours;
        }

        internal SKPath? GetRawPath()
        {
            if (IsPath)
            {
                // Path shapes store their geometry in PathData
                return PathData;
            }

            var r = ToSKRect();
            using var builder = new SKPathBuilder();
            switch (ShapeType)
            {
                case ShapeType.Rect:
                    builder.AddRect(r);
                    break;
                case ShapeType.RoundRect:
                    var rad = System.Math.Min(Radius, System.Math.Min(r.Width, r.Height) / 2f);
                    builder.AddRoundRect(r, rad, rad);
                    break;
                case ShapeType.Circle:
                    builder.AddOval(r);
                    break;
                case ShapeType.Triangle:
                    builder.MoveTo(r.Left, r.Bottom);
                    builder.LineTo(r.Right, r.Bottom);
                    builder.LineTo(r.MidX, r.Top);
                    builder.Close();
                    break;
            }
            return builder.Detach();
        }

        // Path data for custom paths (imported SVG, boolean ops result, etc)
        public SKPath? PathData { get; set; }

        public void SetPathData(SKPath path)
        {
            IsPath = true;
            ShapeType = ShapeType.Path;
            PathData?.Dispose();
            PathData = new SKPath(path);
            OnGeometryChanged();
        }

        public override string ToString() => $"{ShapeType} #{Id} @({X:F1},{Y:F1}) {Width:F1}x{Height:F1}";

        /// <summary>
        /// Kollar om en punkt är inom formen (med liten marginal för träffyta).
        /// </summary>
        public bool ContainsPoint(SKPoint p, float hitInflation = 5f)
        {
            var bounds = Bounds;
            bounds.Inflate(hitInflation, hitInflation);
            return bounds.Contains(p.X, p.Y);
        }
    }
}