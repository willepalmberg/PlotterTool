using PlotterTool.Modules.Paths;
using Cv = OpenCvSharp;

namespace PlotterTool.Modules.ImageProcessing
{
    // Methods that turn a grayscale image directly into pen paths (no edge map in between).
    // Dark = more ink. All coordinates are in image pixels.
    public static class ImageVectorizer
    {
        public static int Length(List<PathPoint> p)
        {
            float sum = 0;
            for (int i = 1; i < p.Count; i++)
            {
                float dx = p[i].X - p[i - 1].X, dy = p[i].Y - p[i - 1].Y;
                sum += MathF.Sqrt(dx * dx + dy * dy);
            }

            return (int)sum;
        }

        // ------------------------------------------------------------ tonal contours
        // Isolines of brightness, like a topographic map. Each level traces the boundary
        // of "everything darker than X". Gives an engraved look and keeps shapes closed.
        public static List<List<PathPoint>> TonalContours(Cv.Mat gray, int levels)
        {
            var result = new List<List<PathPoint>>();
            int w = gray.Width, h = gray.Height;

            for (int i = 1; i <= levels; i++)
            {
                double t = 255.0 * i / (levels + 1);

                using var mask = new Cv.Mat();
                Cv.Cv2.Threshold(gray, mask, t, 255, Cv.ThresholdTypes.BinaryInv); // dark -> 255

                Cv.Cv2.FindContours(mask, out Cv.Point[][] contours, out _,
                    Cv.RetrievalModes.List, Cv.ContourApproximationModes.ApproxNone);

                foreach (var c in contours)
                {
                    if (c.Length < 8) continue;
                    result.AddRange(SplitAtBorder(c, w, h));
                }
            }

            return result;
        }

        // Contours of regions cut off by the image edge would trace a frame around the picture.
        // Cut the loop open wherever it runs along the border and drop those points.
        static IEnumerable<List<PathPoint>> SplitAtBorder(Cv.Point[] c, int w, int h)
        {
            bool OnBorder(Cv.Point p) => p.X <= 0 || p.Y <= 0 || p.X >= w - 1 || p.Y >= h - 1;

            int start = Array.FindIndex(c, OnBorder);
            if (start < 0)
            {
                var all = c.Select(p => new PathPoint { X = p.X, Y = p.Y }).ToList();
                all.Add(new PathPoint { X = all[0].X, Y = all[0].Y }); // close the loop
                yield return all;
                yield break;
            }

            var cur = new List<PathPoint>();
            for (int i = 1; i <= c.Length; i++)
            {
                var p = c[(start + i) % c.Length];
                if (OnBorder(p))
                {
                    if (cur.Count >= 2) yield return cur;
                    cur = new List<PathPoint>();
                }
                else
                {
                    cur.Add(new PathPoint { X = p.X, Y = p.Y });
                }
            }

            if (cur.Count >= 2) yield return cur;
        }

        // ------------------------------------------------------------ hatching
        // Straight parallel lines. Layer 0 covers everything that is not white, and each further
        // layer is rotated and only covers darker areas, so shadows get cross-hatched.
        public static List<List<PathPoint>> Hatch(Cv.Mat gray, int levels, float spacing, float angleDeg)
        {
            int w = gray.Width, h = gray.Height;
            gray.GetArray(out byte[] px);

            var result = new List<List<PathPoint>>();

            for (int layer = 0; layer < levels; layer++)
            {
                int threshold = (int)(255f * (levels - layer) / (levels + 1));
                float angle = (angleDeg + layer * 180f / levels) * MathF.PI / 180f;

                var starts = LineStarts(w, h, spacing, angle, out float ux, out float uy, out float length);
                int steps = (int)length;

                for (int li = 0; li < starts.Count; li++)
                {
                    var (sx, sy) = starts[li];
                    var segs = new List<List<PathPoint>>();

                    bool open = false;
                    int gap = 0;
                    float x0 = 0, y0 = 0, x1 = 0, y1 = 0;

                    void Emit()
                    {
                        float dx = x1 - x0, dy = y1 - y0;
                        if (dx * dx + dy * dy >= 2.25f)
                            segs.Add(new List<PathPoint>
                            {
                                new PathPoint { X = x0, Y = y0 },
                                new PathPoint { X = x1, Y = y1 }
                            });
                        open = false;
                    }

                    for (int i = 0; i <= steps; i++)
                    {
                        float x = sx + ux * i, y = sy + uy * i;
                        int ix = (int)MathF.Round(x), iy = (int)MathF.Round(y);
                        bool on = ix >= 0 && iy >= 0 && ix < w && iy < h && px[iy * w + ix] < threshold;

                        if (on)
                        {
                            if (!open) { x0 = x; y0 = y; open = true; }
                            x1 = x; y1 = y;
                            gap = 0;
                        }
                        else if (open && ++gap > 2)
                        {
                            Emit(); // tolerate tiny holes so noise doesn't chop lines up
                        }
                    }

                    if (open) Emit();

                    // Serpentine: every other line runs backwards so the pen travels less
                    if ((li & 1) == 1)
                    {
                        segs.Reverse();
                        foreach (var sg in segs) sg.Reverse();
                    }

                    result.AddRange(segs);
                }
            }

            return result;
        }

        // ------------------------------------------------------------ wavy lines
        // One continuous line per row. Darkness controls both how tall and how tight the waves are.
        public static List<List<PathPoint>> Wave(Cv.Mat gray, float spacing, float angleDeg)
        {
            int w = gray.Width, h = gray.Height;
            gray.GetArray(out byte[] px);

            float angle = angleDeg * MathF.PI / 180f;
            var starts = LineStarts(w, h, spacing, angle, out float ux, out float uy, out float length);
            float nx = -uy, ny = ux;

            float step = Math.Max(1f, spacing * 0.6f / 6f);
            var result = new List<List<PathPoint>>();

            for (int li = 0; li < starts.Count; li++)
            {
                var (sx, sy) = starts[li];
                var segs = new List<List<PathPoint>>();
                var cur = new List<PathPoint>();
                float phase = 0f;
                int gap = 0;

                void Flush()
                {
                    if (cur.Count >= 2) segs.Add(cur);
                    cur = new List<PathPoint>();
                }

                for (float t = 0; t <= length; t += step)
                {
                    float x = sx + ux * t, y = sy + uy * t;
                    int ix = (int)MathF.Round(x), iy = (int)MathF.Round(y);
                    float dark = ix >= 0 && iy >= 0 && ix < w && iy < h ? 1f - px[iy * w + ix] / 255f : 0f;

                    if (dark < 0.06f)
                    {
                        if (cur.Count > 0 && ++gap > 2) Flush();
                        continue;
                    }

                    gap = 0;
                    float lambda = spacing * (1.3f - 0.7f * dark);
                    phase += 2f * MathF.PI * step / lambda;
                    float off = dark * spacing * 0.55f * MathF.Sin(phase);

                    cur.Add(new PathPoint { X = x + nx * off, Y = y + ny * off });
                }

                Flush();

                if ((li & 1) == 1)
                {
                    segs.Reverse();
                    foreach (var sg in segs) sg.Reverse();
                }

                result.AddRange(segs);
            }

            return result;
        }

        // Start points of parallel lines that sweep across the whole image at the given angle
        static List<(float x, float y)> LineStarts(
            int w, int h, float spacing, float angle, out float ux, out float uy, out float length)
        {
            ux = MathF.Cos(angle);
            uy = MathF.Sin(angle);
            float nx = -uy, ny = ux;
            float cx = w / 2f, cy = h / 2f;
            float R = MathF.Sqrt((float)w * w + (float)h * h) / 2f + 1f;
            length = 2f * R;

            var list = new List<(float, float)>();
            for (float d = -R; d <= R; d += spacing)
                list.Add((cx + nx * d - ux * R, cy + ny * d - uy * R));

            return list;
        }

        // ------------------------------------------------------------ pen travel
        // Greedy nearest-neighbour ordering. Open paths may be reversed. Skipped for huge
        // path counts, where the O(n^2) search would take too long.
        public static List<List<PathPoint>> Order(List<List<PathPoint>> paths)
        {
            var remaining = paths.Where(p => p.Count > 0).ToList();
            if (remaining.Count < 3 || remaining.Count > 8000) return paths;

            var result = new List<List<PathPoint>>(remaining.Count);
            float cx = 0, cy = 0;

            while (remaining.Count > 0)
            {
                int best = 0;
                bool reverse = false;
                float bestD = float.MaxValue;

                for (int i = 0; i < remaining.Count; i++)
                {
                    var p = remaining[i];
                    var a = p[0];
                    var b = p[^1];

                    float da = (a.X - cx) * (a.X - cx) + (a.Y - cy) * (a.Y - cy);
                    if (da < bestD) { bestD = da; best = i; reverse = false; }

                    float ex = a.X - b.X, ey = a.Y - b.Y;
                    bool closed = ex * ex + ey * ey <= 4f;
                    if (!closed)
                    {
                        float db = (b.X - cx) * (b.X - cx) + (b.Y - cy) * (b.Y - cy);
                        if (db < bestD) { bestD = db; best = i; reverse = true; }
                    }
                }

                var next = remaining[best];
                remaining.RemoveAt(best);
                if (reverse) next = Enumerable.Reverse(next).ToList();

                result.Add(next);
                cx = next[^1].X;
                cy = next[^1].Y;
            }

            return result;
        }
    }
}
