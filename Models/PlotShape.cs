using SkiaSharp;

namespace PlotterTool.Models
{
    // Bas objektet för alla former på plattan som kan konverteras till GCode
    public class ShapeObject
    {
        public float X, Y, Width = 20, Height = 20, Scale = 1f;
        public string Shape = "rect";
        public float Radius = 0f;
        public float Rotation = 0f;
        public bool isPath = false;
        public List<PathPoint> points = new List<PathPoint>();
        private float baseW = 1, baseH = 1;


        // Skapar en rektangel runt objectet för handles
        public SKRect ToSKRect() =>
            new SKRect(X, Y, X + Width * Scale, Y + Height * Scale);

        static float NormalizeAngle(float a) => ((a % 360f) + 360f) % 360f;


        // Skapar ett ShapeObject från en linjemed flera punkter och
        // hittar totala brädden och höjden
        public static ShapeObject FromPoints(List<PathPoint> pts)
        {
            float minX = pts.Min(p => p.X), minY = pts.Min(p => p.Y);
            float maxX = pts.Max(p => p.X), maxY = pts.Max(p => p.Y);

            var s = new ShapeObject
            {
                isPath = true,
                X = minX,
                Y = minY,
                Width = Math.Max(maxX - minX, 0.01f),
                Height = Math.Max(maxY - minY, 0.01f),
                points = pts.Select(p => new PathPoint { X = p.X - minX, Y = p.Y - minY }).ToList()
            };
            s.baseW = s.Width;
            s.baseH = s.Height;
            return s;
        }

        public SKPoint[] ToSKPoints()
        {
            float sx = Width * Scale / baseW;
            float sy = Height * Scale / baseH;
            return points.Select(p => new SKPoint(X + p.X * sx, Y + p.Y * sy)).ToArray();
        }

        public SKPath ToSKPath()
        {
            using var builder = new SKPathBuilder();
            var r = ToSKRect();

            if (isPath)
            {
                builder.AddPoly(ToSKPoints(), true);
            }
            else
            {
                switch (Shape)
                {
                    case "rect":
                        builder.AddRect(r);
                        break;
                    case "roundrect":
                        builder.AddRoundRect(r, Radius, Radius);
                        break;
                    case "circle":
                        builder.AddOval(r);
                        break;
                    case "triangle":
                        builder.MoveTo(r.Left, r.Bottom);
                        builder.LineTo(r.Right, r.Bottom);
                        builder.LineTo(r.MidX, r.Top);
                        builder.Close();
                        break;
                }
            }

            var path = builder.Detach();

            if (Rotation != 0f)
                path.Transform(SKMatrix.CreateRotationDegrees(Rotation, r.MidX, r.MidY));

            return path;
        }

        public SKPoint Center
        {
            get { var r = ToSKRect(); return new SKPoint(r.MidX, r.MidY); }
        }

        // Ser om en punkt finns inom ett ShapeObject, används för mus interaktion på plattan
        public bool Contains(float px, float py)
        {
            var r = ToSKRect();
            var c = Center;

            double a = -Rotation * Math.PI / 180.0;
            float cos = (float)Math.Cos(a);
            float sin = (float)Math.Sin(a);

            float dx = px - c.X;
            float dy = py - c.Y;

            float rx = c.X + dx * cos - dy * sin;
            float ry = c.Y + dx * sin + dy * cos;

            return r.Contains(rx, ry);
        }

        public ShapeObject Clone() => new ShapeObject
        {
            X = X,
            Y = Y,
            Width = Width,
            Height = Height,
            Scale = Scale,
            Shape = Shape,
            Radius = Radius,
            Rotation = Rotation,
            isPath = isPath,
            baseW = baseW,
            baseH = baseH,
            points = points.Select(p => new PathPoint
            {
                X = p.X,
                Y = p.Y,
                PenChanged = p.PenChanged,
                PenDown = p.PenDown
            }).ToList()
        };

        public void FlipHorizontal()
        {
            if (isPath)
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    points[i] = new PathPoint { X = baseW - p.X, Y = p.Y, PenChanged = p.PenChanged, PenDown = p.PenDown };
                }
            Rotation = NormalizeAngle(-Rotation);
        }

        public void FlipVertical()
        {
            if (isPath)
            {
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    points[i] = new PathPoint { X = p.X, Y = baseH - p.Y, PenChanged = p.PenChanged, PenDown = p.PenDown };
                }
                Rotation = NormalizeAngle(-Rotation);
            }
            else
            {
                Rotation = NormalizeAngle(-Rotation - 180f);
            }
        }
    }
}