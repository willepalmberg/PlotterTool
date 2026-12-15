using OpenCvSharp;
using SkiaSharp;

namespace PlotterTool.Models
{
    public enum ShadingStyle
    {
        AmWavyLines,
        AmSpiral,
        VoronoiTsp,
        VoronoiStipples,
        Crosshatch
    }

    public sealed class ShadingOptions
    {
        public ShadingStyle Style { get; set; } = ShadingStyle.AmWavyLines;
        public float TargetWidthMm { get; set; } = 120f;
        public float LineSpacingMm { get; set; } = 1.6f;
        public float WaveAmplitudeMm { get; set; } = 0.75f;
        public float WaveFrequency { get; set; } = 1.4f;      // cycles per mm
        public float AngleDegrees { get; set; } = 0f;
        public int StippleCount { get; set; } = 1800;
        public int LloydIterations { get; set; } = 3;
        public float Contrast { get; set; } = 1.15f;          // 0.5 .. 2.5
        public float Brightness { get; set; } = 0f;           // -0.5 .. +0.5
        public float Gamma { get; set; } = 1.2f;              // 0.4 .. 2.5
        public bool Invert { get; set; } = false;
        public bool SkipWhiteBackground { get; set; } = true;
        public float WhiteThreshold { get; set; } = 0.06f;    // darkness below this lifts pen
    }

    public static class ArtisticShadingService
    {
        public static (List<SKPoint[]> Contours, float WidthMm, float HeightMm) Generate(
            string imagePath, ShadingOptions opt)
        {
            using var src = Cv2.ImRead(imagePath, ImreadModes.Grayscale);
            if (src.Empty())
                throw new InvalidOperationException("Could not load image.");

            return Generate(src, opt);
        }

        public static (List<SKPoint[]> Contours, float WidthMm, float HeightMm) Generate(
            Mat grayscaleSrc, ShadingOptions opt)
        {
            float aspect = (float)grayscaleSrc.Height / Math.Max(1, grayscaleSrc.Width);
            float widthMm = Math.Max(5f, opt.TargetWidthMm);
            float heightMm = widthMm * aspect;

            // Resample to a clean working resolution (~3 px/mm, capped at 600 px)
            int workW = Math.Clamp((int)MathF.Round(widthMm * 3f), 80, 600);
            int workH = Math.Max(40, (int)MathF.Round(workW * aspect));

            using var resized = new Mat();
            Cv2.Resize(grayscaleSrc, resized, new Size(workW, workH), 0, 0, InterpolationFlags.Area);

            using var blurred = new Mat();
            Cv2.GaussianBlur(resized, blurred, new Size(3, 3), 0);

            float[,] darkness = BuildDarknessMap(blurred, opt);

            var contours = opt.Style switch
            {
                ShadingStyle.AmWavyLines => GenerateWavyLines(darkness, widthMm, heightMm, opt),
                ShadingStyle.AmSpiral => GenerateSpiral(darkness, widthMm, heightMm, opt),
                ShadingStyle.VoronoiTsp => GenerateVoronoi(darkness, widthMm, heightMm, opt, connectTsp: true),
                ShadingStyle.VoronoiStipples => GenerateVoronoi(darkness, widthMm, heightMm, opt, connectTsp: false),
                ShadingStyle.Crosshatch => GenerateCrosshatch(darkness, widthMm, heightMm, opt),
                _ => new List<SKPoint[]>()
            };

            return (contours, widthMm, heightMm);
        }

        static float[,] BuildDarknessMap(Mat gray, ShadingOptions opt)
        {
            int w = gray.Width;
            int h = gray.Height;
            var map = new float[h, w];
            var indexer = gray.GetGenericIndexer<byte>();

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float lum = indexer[y, x] / 255f;
                    lum = (lum - 0.5f) * opt.Contrast + 0.5f + opt.Brightness;
                    lum = Math.Clamp(lum, 0f, 1f);

                    float dark = opt.Invert ? lum : 1f - lum;
                    dark = MathF.Pow(Math.Clamp(dark, 0f, 1f), opt.Gamma);
                    map[y, x] = dark;
                }
            }

            return map;
        }

        static float SampleBilinear(float[,] map, float nx, float ny)
        {
            int h = map.GetLength(0);
            int w = map.GetLength(1);
            float fx = Math.Clamp(nx, 0f, 1f) * (w - 1);
            float fy = Math.Clamp(ny, 0f, 1f) * (h - 1);

            int x0 = (int)fx;
            int y0 = (int)fy;
            int x1 = Math.Min(x0 + 1, w - 1);
            int y1 = Math.Min(y0 + 1, h - 1);

            float tx = fx - x0;
            float ty = fy - y0;

            float top = map[y0, x0] * (1f - tx) + map[y0, x1] * tx;
            float bot = map[y1, x0] * (1f - tx) + map[y1, x1] * tx;
            return top * (1f - ty) + bot * ty;
        }

        // ============================================================ 1. AM WAVY LINES

        static List<SKPoint[]> GenerateWavyLines(float[,] map, float wMm, float hMm, ShadingOptions opt)
        {
            var result = new List<SKPoint[]>();
            float spacing = Math.Max(0.25f, opt.LineSpacingMm);
            float maxAmp = Math.Max(0.05f, opt.WaveAmplitudeMm);
            float stepMm = Math.Clamp(0.25f / Math.Max(0.2f, opt.WaveFrequency), 0.08f, 0.35f);

            float rad = opt.AngleDegrees * MathF.PI / 180f;
            float cos = MathF.Cos(rad);
            float sin = MathF.Sin(rad);

            float cx = wMm * 0.5f;
            float cy = hMm * 0.5f;
            float diag = MathF.Hypot(wMm, hMm);
            int rowIndex = 0;

            for (float v = -diag * 0.5f; v <= diag * 0.5f; v += spacing)
            {
                var current = new List<SKPoint>();
                float phase = 0f;
                bool reverse = (rowIndex++ % 2) == 1;

                float uStart = reverse ? diag * 0.5f : -diag * 0.5f;
                float uEnd = reverse ? -diag * 0.5f : diag * 0.5f;
                float uStep = reverse ? -stepMm : stepMm;

                for (float u = uStart; reverse ? u >= uEnd : u <= uEnd; u += uStep)
                {
                    float px = cx + u * cos - v * sin;
                    float py = cy + u * sin + v * cos;

                    if (px < 0f || px > wMm || py < 0f || py > hMm)
                    {
                        FlushRun(current, result);
                        continue;
                    }

                    float dark = SampleBilinear(map, px / wMm, py / hMm);
                    if (opt.SkipWhiteBackground && dark < opt.WhiteThreshold)
                    {
                        FlushRun(current, result);
                        continue;
                    }

                    phase += stepMm * opt.WaveFrequency * MathF.Tau;
                    float offset = MathF.Sin(phase) * maxAmp * dark;

                    float ox = px - offset * sin;
                    float oy = py + offset * cos;
                    current.Add(new SKPoint(Math.Clamp(ox, 0f, wMm), Math.Clamp(oy, 0f, hMm)));
                }

                FlushRun(current, result);
            }

            return result;
        }

        // ============================================================ 2. AM CONTINUOUS SPIRAL

        static List<SKPoint[]> GenerateSpiral(float[,] map, float wMm, float hMm, ShadingOptions opt)
        {
            float cx = wMm * 0.5f;
            float cy = hMm * 0.5f;
            float maxR = MathF.Min(cx, cy);
            float spacing = Math.Max(0.3f, opt.LineSpacingMm);
            float maxAmp = Math.Min(spacing * 0.48f, Math.Max(0.05f, opt.WaveAmplitudeMm));
            float stepMm = 0.22f;

            // Archimedean spiral: r = b * theta, where one full revolution increases r by `spacing`
            float b = spacing / MathF.Tau;
            float theta = 0.5f;
            float phase = 0f;

            var stroke = new List<SKPoint>(4096);

            while (true)
            {
                float baseR = b * theta;
                if (baseR > maxR) break;

                float px = cx + baseR * MathF.Cos(theta);
                float py = cy + baseR * MathF.Sin(theta);

                float dark = SampleBilinear(map, px / wMm, py / hMm);
                phase += stepMm * opt.WaveFrequency * MathF.Tau;

                float modR = baseR + MathF.Sin(phase) * maxAmp * dark;
                float sx = cx + modR * MathF.Cos(theta);
                float sy = cy + modR * MathF.Sin(theta);
                stroke.Add(new SKPoint(Math.Clamp(sx, 0f, wMm), Math.Clamp(sy, 0f, hMm)));

                float dTheta = stepMm / Math.Max(baseR, spacing * 0.35f);
                theta += dTheta;
            }

            return stroke.Count >= 2 ? new List<SKPoint[]> { stroke.ToArray() } : new List<SKPoint[]>();
        }

        // ============================================================ 3. VORONOI STIPPLING & TSP ART

        static List<SKPoint[]> GenerateVoronoi(
            float[,] map, float wMm, float hMm, ShadingOptions opt, bool connectTsp)
        {
            int count = Math.Clamp(opt.StippleCount, 50, 8000);
            int h = map.GetLength(0);
            int w = map.GetLength(1);

            var rng = new Random(42);
            var pts = new SKPoint[count];

            // Initial importance-weighted rejection sampling
            int placed = 0;
            int attempts = 0;
            int maxAttempts = count * 80;

            while (placed < count && attempts < maxAttempts)
            {
                attempts++;
                float nx = (float)rng.NextDouble();
                float ny = (float)rng.NextDouble();
                float d = SampleBilinear(map, nx, ny);

                if (rng.NextDouble() < d * d)
                {
                    pts[placed++] = new SKPoint(nx * wMm, ny * hMm);
                }
            }

            while (placed < count)
            {
                pts[placed++] = new SKPoint((float)rng.NextDouble() * wMm, (float)rng.NextDouble() * hMm);
            }

            // Weighted Lloyd's Voronoi relaxation using spatial grid acceleration
            int iters = Math.Clamp(opt.LloydIterations, 0, 8);
            for (int iter = 0; iter < iters; iter++)
            {
                LloydStep(pts, map, wMm, hMm);
            }

            if (!connectTsp)
            {
                // Draw small stipple rings scaled by local darkness
                var dots = new List<SKPoint[]>(count);
                float maxDotR = Math.Clamp(MathF.Sqrt((wMm * hMm) / count) * 0.35f, 0.12f, 0.9f);

                foreach (var p in pts)
                {
                    float dark = SampleBilinear(map, p.X / wMm, p.Y / hMm);
                    if (opt.SkipWhiteBackground && dark < opt.WhiteThreshold) continue;

                    float r = Math.Max(0.08f, maxDotR * dark);
                    dots.Add(new[]
                    {
                        new SKPoint(p.X - r, p.Y),
                        new SKPoint(p.X, p.Y - r),
                        new SKPoint(p.X + r, p.Y),
                        new SKPoint(p.X, p.Y + r),
                        new SKPoint(p.X - r, p.Y)
                    });
                }

                return dots;
            }

            // Filter out pure white points if requested, then solve TSP tour
            var active = opt.SkipWhiteBackground
                ? pts.Where(p => SampleBilinear(map, p.X / wMm, p.Y / hMm) >= opt.WhiteThreshold).ToArray()
                : pts;

            if (active.Length < 2) return new List<SKPoint[]>();

            var ordered = SolveTsp2Opt(active);
            return new List<SKPoint[]> { ordered };
        }

        static void LloydStep(SKPoint[] pts, float[,] map, float wMm, float hMm)
        {
            int n = pts.Length;
            int gridCols = Math.Max(4, (int)MathF.Sqrt(n));
            int gridRows = Math.Max(4, (int)MathF.Sqrt(n));
            float cellW = wMm / gridCols;
            float cellH = hMm / gridRows;

            var buckets = new List<int>[gridRows, gridCols];
            for (int r = 0; r < gridRows; r++)
                for (int c = 0; c < gridCols; c++)
                    buckets[r, c] = new List<int>(4);

            for (int i = 0; i < n; i++)
            {
                int c = Math.Clamp((int)(pts[i].X / cellW), 0, gridCols - 1);
                int r = Math.Clamp((int)(pts[i].Y / cellH), 0, gridRows - 1);
                buckets[r, c].Add(i);
            }

            var sumX = new double[n];
            var sumY = new double[n];
            var sumW = new double[n];

            int imgH = map.GetLength(0);
            int imgW = map.GetLength(1);

            for (int iy = 0; iy < imgH; iy++)
            {
                float py = (iy + 0.5f) / imgH * hMm;
                int gr = Math.Clamp((int)(py / cellH), 0, gridRows - 1);

                for (int ix = 0; ix < imgW; ix++)
                {
                    float weight = map[iy, ix] + 0.005f;
                    float px = (ix + 0.5f) / imgW * wMm;
                    int gc = Math.Clamp((int)(px / cellW), 0, gridCols - 1);

                    int bestIdx = -1;
                    float bestDistSq = float.MaxValue;

                    for (int radius = 1; radius <= 3 && bestIdx < 0; radius++)
                    {
                        int rMin = Math.Max(0, gr - radius);
                        int rMax = Math.Min(gridRows - 1, gr + radius);
                        int cMin = Math.Max(0, gc - radius);
                        int cMax = Math.Min(gridCols - 1, gc + radius);

                        for (int rr = rMin; rr <= rMax; rr++)
                        {
                            for (int cc = cMin; cc <= cMax; cc++)
                            {
                                foreach (int idx in buckets[rr, cc])
                                {
                                    float dx = px - pts[idx].X;
                                    float dy = py - pts[idx].Y;
                                    float d2 = dx * dx + dy * dy;
                                    if (d2 < bestDistSq)
                                    {
                                        bestDistSq = d2;
                                        bestIdx = idx;
                                    }
                                }
                            }
                        }
                    }

                    if (bestIdx >= 0)
                    {
                        sumX[bestIdx] += px * weight;
                        sumY[bestIdx] += py * weight;
                        sumW[bestIdx] += weight;
                    }
                }
            }

            for (int i = 0; i < n; i++)
            {
                if (sumW[i] > 0)
                {
                    pts[i] = new SKPoint(
                        Math.Clamp((float)(sumX[i] / sumW[i]), 0f, wMm),
                        Math.Clamp((float)(sumY[i] / sumW[i]), 0f, hMm));
                }
            }
        }

        static SKPoint[] SolveTsp2Opt(SKPoint[] pts)
        {
            int n = pts.Length;
            var visited = new bool[n];
            var tour = new SKPoint[n];

            // Start near top-left
            int cur = 0;
            float bestCorner = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                float d = pts[i].X + pts[i].Y;
                if (d < bestCorner) { bestCorner = d; cur = i; }
            }

            visited[cur] = true;
            tour[0] = pts[cur];

            for (int step = 1; step < n; step++)
            {
                int next = -1;
                float bestD2 = float.MaxValue;
                var p = tour[step - 1];

                for (int j = 0; j < n; j++)
                {
                    if (visited[j]) continue;
                    float dx = p.X - pts[j].X;
                    float dy = p.Y - pts[j].Y;
                    float d2 = dx * dx + dy * dy;
                    if (d2 < bestD2)
                    {
                        bestD2 = d2;
                        next = j;
                    }
                }

                visited[next] = true;
                tour[step] = pts[next];
            }

            // 2-Opt uncrossing pass (windowed to keep large stipple sets fast)
            int window = Math.Min(n - 1, 250);
            for (int pass = 0; pass < 3; pass++)
            {
                bool improved = false;
                for (int i = 0; i < n - 2; i++)
                {
                    int jMax = Math.Min(n - 1, i + window);
                    for (int j = i + 2; j < jMax; j++)
                    {
                        float dBefore = Dist(tour[i], tour[i + 1]) + Dist(tour[j], tour[j + 1]);
                        float dAfter = Dist(tour[i], tour[j]) + Dist(tour[i + 1], tour[j + 1]);
                        if (dAfter + 1e-4f < dBefore)
                        {
                            Array.Reverse(tour, i + 1, j - i);
                            improved = true;
                        }
                    }
                }
                if (!improved) break;
            }

            return tour;
        }

        static float Dist(SKPoint a, SKPoint b) => MathF.Hypot(a.X - b.X, a.Y - b.Y);

        // ============================================================ 4. DENSITY CROSSHATCHING

        static List<SKPoint[]> GenerateCrosshatch(float[,] map, float wMm, float hMm, ShadingOptions opt)
        {
            var result = new List<SKPoint[]>();
            float spacing = Math.Max(0.3f, opt.LineSpacingMm);
            float stepMm = 0.35f;
            float diag = MathF.Hypot(wMm, hMm);
            float cx = wMm * 0.5f;
            float cy = hMm * 0.5f;

            // 4 progressive density layers
            (float angleDeg, float threshold)[] layers =
            [
                (opt.AngleDegrees, 0.18f),
                (opt.AngleDegrees + 45f, 0.42f),
                (opt.AngleDegrees - 45f, 0.65f),
                (opt.AngleDegrees + 90f, 0.82f),
            ];

            foreach (var (angleDeg, threshold) in layers)
            {
                float rad = angleDeg * MathF.PI / 180f;
                float cos = MathF.Cos(rad);
                float sin = MathF.Sin(rad);
                int row = 0;

                for (float v = -diag * 0.5f; v <= diag * 0.5f; v += spacing)
                {
                    var run = new List<SKPoint>();
                    bool rev = (row++ % 2) == 1;
                    float u0 = rev ? diag * 0.5f : -diag * 0.5f;
                    float u1 = rev ? -diag * 0.5f : diag * 0.5f;
                    float du = rev ? -stepMm : stepMm;

                    for (float u = u0; rev ? u >= u1 : u <= u1; u += du)
                    {
                        float px = cx + u * cos - v * sin;
                        float py = cy + u * sin + v * cos;

                        if (px < 0f || px > wMm || py < 0f || py > hMm)
                        {
                            FlushRun(run, result);
                            continue;
                        }

                        float dark = SampleBilinear(map, px / wMm, py / hMm);
                        if (dark >= threshold)
                            run.Add(new SKPoint(px, py));
                        else
                            FlushRun(run, result);
                    }

                    FlushRun(run, result);
                }
            }

            return result;
        }

        static void FlushRun(List<SKPoint> run, List<SKPoint[]> output)
        {
            if (run.Count >= 2)
                output.Add(run.ToArray());
            run.Clear();
        }
    }
}