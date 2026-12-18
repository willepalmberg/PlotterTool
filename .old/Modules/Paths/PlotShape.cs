using SkiaSharp;

namespace PlotterTool.Modules.Paths
{
    // Bas objektet för alla former på plattan som kan konverteras till GCode
    public enum FillMode
    {
        None,
        Scanline,
        Crosshatch,
        Concentric,
        Inset,
        Triangles, 
        Wave, 
        Zigzag, 
        Dots, 
        Stipple, 
        Honeycomb, 
        Spiral, 
        Radial, 
        Hilbert
    }

    public class ShapeObject
    {
        public float X, Y, Width = 20, Height = 20, Scale = 1f;
        public string Shape = "rect";
        public float Radius;
        public float Rotation;
        public bool isPath;
        public string Text = "";
        public bool isText;
        public string FontFamily = "Arial";
        public float FontSize = 12f;
        public List<PathPoint> points = new List<PathPoint>();
        public float baseW = 1, baseH = 1;
        public List<List<PathPoint>> Holes = new();
        public FillMode Fill { get; set; } = FillMode.None;
        public float FillSpacing { get; set; } = 0.5f;   // mm between lines
        public float FillAngle { get; set; } = 0f;       // degrees (for Scanline)
        public bool DrawOutline { get; set; } = true;    // whether to keep the outer border
        public float PenWidth { get; set; } = 0.5f;   // mm, edge clearance and preview thickness
        public int InsetCount { get; set; } = 3;      // rings for Inset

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

        public List<SKPoint[]> ToSKContours()
        {
            var sx = Width * Scale / baseW;
            var sy = Height * Scale / baseH;

            SKPoint[] Map(List<PathPoint> l) =>
                l.Select(p => new SKPoint(X + p.X * sx, Y + p.Y * sy)).ToArray();

            var res = new List<SKPoint[]> { Map(points) };
            foreach (var h in Holes) res.Add(Map(h));
            return res;
        }

        public SKPoint[] ToSKPoints()
        {
            var sx = Width * Scale / baseW;
            var sy = Height * Scale / baseH;
            return points.Select(p => new SKPoint(X + p.X * sx, Y + p.Y * sy)).ToArray();
        }

        public SKPath ToSKPath()
        {
            using var builder = new SKPathBuilder();
            var r = ToSKRect();

            if (isPath)
            {
                if (isText)
                    foreach (var c in ToSKContours()) builder.AddPoly(c, true);
                else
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

            var a = -Rotation * Math.PI / 180.0;
            var cos = (float)Math.Cos(a);
            var sin = (float)Math.Sin(a);

            var dx = px - c.X;
            var dy = py - c.Y;

            var rx = c.X + dx * cos - dy * sin;
            var ry = c.Y + dx * sin + dy * cos;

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
            Text = Text,
            isText = isText,
            FontFamily = FontFamily,
            FontSize = FontSize,
            Fill = Fill,
            FillSpacing = FillSpacing,
            FillAngle = FillAngle,
            DrawOutline = DrawOutline,
            PenWidth = PenWidth,
            InsetCount = InsetCount,
            points = points.Select(p => new PathPoint
            {
                X = p.X,
                Y = p.Y,
            }
            ).ToList(),
            Holes = Holes.Select(h => h.Select(p => new PathPoint
            {
                X = p.X,
                Y = p.Y,
            }).ToList()).ToList(),
        };

        void MirrorX(List<PathPoint> l)
        {
            for (int i = 0; i < l.Count; i++)
            {
                var p = l[i];
                l[i] = new PathPoint { X = baseW - p.X, Y = p.Y };
            }
        }

        void MirrorY(List<PathPoint> l)
        {
            for (int i = 0; i < l.Count; i++)
            {
                var p = l[i];
                l[i] = new PathPoint { X = p.X, Y = baseH - p.Y };
            }
        }

        public void FlipHorizontal()
        {
            if (isPath) { MirrorX(points); foreach (var h in Holes) MirrorX(h); }
            Rotation = NormalizeAngle(-Rotation);
        }

        public void FlipVertical()
        {
            if (isPath)
            {
                MirrorY(points); foreach (var h in Holes) MirrorY(h);
                Rotation = NormalizeAngle(-Rotation);
            }
            else
            {
                Rotation = NormalizeAngle(-Rotation - 180f);
            }
        }

        public static ShapeObject? MergeParts(List<ShapeObject> parts)
        {
            if (parts.Count == 0) return null;

            float minX = parts.Min(p => p.X), minY = parts.Min(p => p.Y);
            float maxX = parts.Max(p => p.X + p.Width), maxY = parts.Max(p => p.Y + p.Height);

            List<PathPoint> Shift(ShapeObject s, List<PathPoint> l) =>
                l.Select(p => new PathPoint { X = p.X + s.X - minX, Y = p.Y + s.Y - minY }).ToList();

            var r = new ShapeObject
            {
                isPath = true,
                X = minX,
                Y = minY,
                Width = Math.Max(maxX - minX, 0.01f),
                Height = Math.Max(maxY - minY, 0.01f),
                points = Shift(parts[0], parts[0].points)
            };

            r.baseW = r.Width;
            r.baseH = r.Height;

            foreach (var h in parts[0].Holes) r.Holes.Add(Shift(parts[0], h));

            for (int i = 1; i < parts.Count; i++)
            {
                r.Holes.Add(Shift(parts[i], parts[i].points));
                foreach (var h in parts[i].Holes) r.Holes.Add(Shift(parts[i], h));
            }

            return r;
        }

        public static List<ShapeObject> FromContours(List<List<PathPoint>> input)
        {
            var cs = input.Where(c => c.Count >= 3).Select(c => new List<PathPoint>(c)).ToList();
            var n = cs.Count;
            var result = new List<ShapeObject>();
            if (n == 0) return result;

            var area = new float[n];
            var bmin = new SKPoint[n];
            var bmax = new SKPoint[n];

            for (int i = 0; i < n; i++)
            {
                area[i] = SignedArea(cs[i]);
                bmin[i] = new SKPoint(cs[i].Min(p => p.X), cs[i].Min(p => p.Y));
                bmax[i] = new SKPoint(cs[i].Max(p => p.X), cs[i].Max(p => p.Y));
            }

            var parent = new int[n];
            var depth = new int[n];

            for (int i = 0; i < n; i++)
            {
                parent[i] = -1;

                for (int j = 0; j < n; j++)
                {
                    if (j == i || MathF.Abs(area[j]) <= MathF.Abs(area[i])) continue;

                    if (bmin[j].X > bmin[i].X || bmin[j].Y > bmin[i].Y ||
                        bmax[j].X < bmax[i].X || bmax[j].Y < bmax[i].Y) continue;

                    if (!MostlyInside(cs[i], cs[j])) continue;

                    depth[i]++;

                    if (parent[i] < 0 || MathF.Abs(area[j]) < MathF.Abs(area[parent[i]]))
                        parent[i] = j;
                }
            }

            for (int i = 0; i < n; i++)
                if ((area[i] > 0) != (depth[i] % 2 == 0))
                    cs[i].Reverse();

            for (int i = 0; i < n; i++)
            {
                if (depth[i] % 2 != 0) continue;

                float minX = bmin[i].X, minY = bmin[i].Y;
                var w = Math.Max(bmax[i].X - minX, 0.01f);
                var h = Math.Max(bmax[i].Y - minY, 0.01f);

                List<PathPoint> Shift(List<PathPoint> l) =>
                    l.Select(p => new PathPoint { X = p.X - minX, Y = p.Y - minY }).ToList();

                var s = new ShapeObject
                {
                    isPath = true,
                    X = minX,
                    Y = minY,
                    Width = w,
                    Height = h,
                    points = Shift(cs[i]),
                    Holes = Enumerable.Range(0, n)
                        .Where(k => depth[k] % 2 == 1 && parent[k] == i)
                        .Select(k => Shift(cs[k]))
                        .ToList()
                };

                s.baseW = w;
                s.baseH = h;
                result.Add(s);
            }

            return result;
        }

        static float SignedArea(List<PathPoint> c)
        {
            float a = 0;

            for (int i = 0; i < c.Count; i++)
            {
                var p = c[i];
                var q = c[(i + 1) % c.Count];
                a += p.X * q.Y - q.X * p.Y;
            }

            return a / 2f;
        }

        static bool MostlyInside(List<PathPoint> inner, List<PathPoint> outer)
        {
            int samples = Math.Min(5, inner.Count), hits = 0;

            for (int k = 0; k < samples; k++)
            {
                var p = inner[k * (inner.Count - 1) / Math.Max(samples - 1, 1)];
                if (PointInPoly(outer, p.X, p.Y)) hits++;
            }

            return hits * 2 > samples;
        }

        static bool PointInPoly(List<PathPoint> poly, float x, float y)
        {
            var inside = false;

            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                if ((poly[i].Y > y) != (poly[j].Y > y) &&
                    x < (poly[j].X - poly[i].X) * (y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                    inside = !inside;
            }

            return inside;
        }
    }
}