using OpenCvSharp;
using PlotterTool.Modules.Paths;

namespace PlotterTool.Modules.Shapes
{
    public static class ArtisticShading
    {
        public static List<List<PathPoint>> WavyLines(
            Mat gray, float spacingPx, float angleDeg, float ampFactor,
            float freqCyclesPerPx, bool skipWhite, CancellationToken ct)
        {
            int w = gray.Width, h = gray.Height;
            gray.GetArray(out byte[] buf);

            var result = new List<List<PathPoint>>();
            float spacing = Math.Max(2f, spacingPx);
            float maxAmp = spacing * Math.Clamp(ampFactor, 0.05f, 1.5f);
            float freq = Math.Clamp(freqCyclesPerPx, 0.02f, 1.0f);
            float step = Math.Clamp(0.22f / freq, 0.75f, 3.0f);

            float rad = angleDeg * MathF.PI / 180f;
            float cos = MathF.Cos(rad);
            float sin = MathF.Sin(rad);

            float cx = w * 0.5f;
            float cy = h * 0.5f;
            float diag = Hypot(w, h);
            int row = 0;

            for (float v = -diag * 0.5f; v <= diag * 0.5f; v += spacing)
            {
                if ((row & 3) == 0) ct.ThrowIfCancellationRequested();

                var run = new List<PathPoint>();
                float phase = 0f;
                bool reverse = (row++ % 2) == 1;

                float uStart = reverse ? diag * 0.5f : -diag * 0.5f;
                float uEnd = reverse ? -diag * 0.5f : diag * 0.5f;
                float uStep = reverse ? -step : step;

                for (float u = uStart; reverse ? u >= uEnd : u <= uEnd; u += uStep)
                {
                    float px = cx + u * cos - v * sin;
                    float py = cy + u * sin + v * cos;

                    if (px < 0f || px >= w || py < 0f || py >= h)
                    {
                        Flush(run, result);
                        continue;
                    }

                    float dark = SampleDarkness(buf, w, h, px, py, 1.15f);
                    if (skipWhite && dark < 0.06f)
                    {
                        Flush(run, result);
                        continue;
                    }

                    phase += step * freq * MathF.Tau;
                    float offset = MathF.Sin(phase) * maxAmp * dark;

                    float ox = Math.Clamp(px - offset * sin, 0f, w - 1f);
                    float oy = Math.Clamp(py + offset * cos, 0f, h - 1f);
                    run.Add(new PathPoint { X = ox, Y = oy });
                }

                Flush(run, result);
            }

            return result;
        }

        public static List<List<PathPoint>> Spiral(
            Mat gray, float spacingPx, float ampFactor, float freqCyclesPerPx,
            bool skipWhite, CancellationToken ct)
        {
            int w = gray.Width, h = gray.Height;
            gray.GetArray(out byte[] buf);

            float cx = w * 0.5f;
            float cy = h * 0.5f;
            float maxR = MathF.Min(cx, cy);
            float spacing = Math.Max(2f, spacingPx);
            float maxAmp = Math.Min(spacing * 0.48f, spacing * Math.Clamp(ampFactor, 0.05f, 1.5f));
            float freq = Math.Clamp(freqCyclesPerPx, 0.02f, 1.0f);
            float step = 1.5f;

            float b = spacing / MathF.Tau;
            float theta = 0.5f;
            float phase = 0f;
            int iter = 0;

            var result = new List<List<PathPoint>>();
            var run = new List<PathPoint>(4096);

            while (true)
            {
                if ((++iter & 511) == 0) ct.ThrowIfCancellationRequested();

                float baseR = b * theta;
                if (baseR > maxR) break;

                float cosT = MathF.Cos(theta);
                float sinT = MathF.Sin(theta);
                float px = cx + baseR * cosT;
                float py = cy + baseR * sinT;

                float dark = SampleDarkness(buf, w, h, px, py, 1.15f);
                phase += step * freq * MathF.Tau;

                if (skipWhite && dark < 0.05f)
                {
                    Flush(run, result);
                }
                else
                {
                    float modR = baseR + MathF.Sin(phase) * maxAmp * dark;
                    float sx = Math.Clamp(cx + modR * cosT, 0f, w - 1f);
                    float sy = Math.Clamp(cy + modR * sinT, 0f, h - 1f);
                    run.Add(new PathPoint { X = sx, Y = sy });
                }

                theta += step / Math.Max(baseR, spacing * 0.35f);
            }

            Flush(run, result);
            return result;
        }

        public static List<List<PathPoint>> Voronoi(
            Mat gray, int stippleCount, int lloydIterations, float gamma,
            bool skipWhite, bool connectTsp, CancellationToken ct)
        {
            int origW = gray.Width, origH = gray.Height;

            // Work on a capped density grid (max 360px) so Lloyd relaxation stays fast at 100% resolution
            float scale = Math.Min(1f, 360f / Math.Max(1, Math.Max(origW, origH)));
            int w = Math.Max(32, (int)MathF.Round(origW * scale));
            int h = Math.Max(32, (int)MathF.Round(origH * scale));

            using var small = new Mat();
            if (scale < 0.999f)
                Cv2.Resize(gray, small, new Size(w, h), 0, 0, InterpolationFlags.Area);
            else
                gray.CopyTo(small);

            small.GetArray(out byte[] raw);
            var darkMap = new float[w * h];
            for (int i = 0; i < raw.Length; i++)
            {
                float d = 1f - raw[i] / 255f;
                darkMap[i] = MathF.Pow(Math.Clamp(d, 0f, 1f), gamma);
            }

            int count = Math.Clamp(stippleCount, 50, 6000);
            var rng = new Random(42);
            var pts = new Point2f[count];

            int placed = 0, attempts = 0, maxAttempts = count * 80;
            while (placed < count && attempts < maxAttempts)
            {
                attempts++;
                float x = (float)rng.NextDouble() * (w - 1);
                float y = (float)rng.NextDouble() * (h - 1);
                float d = darkMap[(int)y * w + (int)x];
                if (rng.NextDouble() < d * d)
                    pts[placed++] = new Point2f(x, y);
            }

            while (placed < count)
                pts[placed++] = new Point2f((float)rng.NextDouble() * (w - 1), (float)rng.NextDouble() * (h - 1));

            int iters = Math.Clamp(lloydIterations, 0, 6);
            for (int it = 0; it < iters; it++)
            {
                ct.ThrowIfCancellationRequested();
                LloydStep(pts, darkMap, w, h);
            }

            float invScale = 1f / scale;

            if (!connectTsp)
            {
                var rings = new List<List<PathPoint>>(count);
                float baseR = Math.Clamp(MathF.Sqrt((origW * origH) / (float)count) * 0.30f, 0.8f, 6f);

                foreach (var p in pts)
                {
                    float d = darkMap[Math.Clamp((int)p.Y, 0, h - 1) * w + Math.Clamp((int)p.X, 0, w - 1)];
                    if (skipWhite && d < 0.06f) continue;

                    float cx = p.X * invScale;
                    float cy = p.Y * invScale;
                    float r = Math.Max(0.6f, baseR * d);

                    rings.Add(new List<PathPoint>
                    {
                        new() { X = cx - r, Y = cy },
                        new() { X = cx, Y = cy - r },
                        new() { X = cx + r, Y = cy },
                        new() { X = cx, Y = cy + r },
                        new() { X = cx - r, Y = cy }
                    });
                }

                return rings;
            }

            var filtered = skipWhite
                ? pts.Where(p => darkMap[Math.Clamp((int)p.Y, 0, h - 1) * w + Math.Clamp((int)p.X, 0, w - 1)] >= 0.06f).ToArray()
                : pts;

            if (filtered.Length < 2) return new List<List<PathPoint>>();

            var tour = SolveTsp2Opt(filtered, ct);
            var singlePath = tour
                .Select(p => new PathPoint { X = p.X * invScale, Y = p.Y * invScale })
                .ToList();

            return new List<List<PathPoint>> { singlePath };
        }

        static void LloydStep(Point2f[] pts, float[] darkMap, int w, int h)
        {
            int n = pts.Length;
            int cols = Math.Max(4, (int)MathF.Sqrt(n));
            int rows = Math.Max(4, (int)MathF.Sqrt(n));
            float cellW = (float)w / cols;
            float cellH = (float)h / rows;

            var buckets = new List<int>[rows, cols];
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                    buckets[r, c] = new List<int>(4);

            for (int i = 0; i < n; i++)
            {
                int c = Math.Clamp((int)(pts[i].X / cellW), 0, cols - 1);
                int r = Math.Clamp((int)(pts[i].Y / cellH), 0, rows - 1);
                buckets[r, c].Add(i);
            }

            var sumX = new double[n];
            var sumY = new double[n];
            var sumW = new double[n];

            for (int y = 0; y < h; y++)
            {
                int gr = Math.Clamp((int)(y / cellH), 0, rows - 1);
                int rowOff = y * w;

                for (int x = 0; x < w; x++)
                {
                    float weight = darkMap[rowOff + x] + 0.005f;
                    int gc = Math.Clamp((int)(x / cellW), 0, cols - 1);

                    int bestIdx = -1;
                    float bestD2 = float.MaxValue;

                    for (int rad = 1; rad <= 3 && bestIdx < 0; rad++)
                    {
                        int r0 = Math.Max(0, gr - rad), r1 = Math.Min(rows - 1, gr + rad);
                        int c0 = Math.Max(0, gc - rad), c1 = Math.Min(cols - 1, gc + rad);

                        for (int rr = r0; rr <= r1; rr++)
                        {
                            for (int cc = c0; cc <= c1; cc++)
                            {
                                foreach (int idx in buckets[rr, cc])
                                {
                                    float dx = x - pts[idx].X;
                                    float dy = y - pts[idx].Y;
                                    float d2 = dx * dx + dy * dy;
                                    if (d2 < bestD2)
                                    {
                                        bestD2 = d2;
                                        bestIdx = idx;
                                    }
                                }
                            }
                        }
                    }

                    if (bestIdx >= 0)
                    {
                        sumX[bestIdx] += x * weight;
                        sumY[bestIdx] += y * weight;
                        sumW[bestIdx] += weight;
                    }
                }
            }

            for (int i = 0; i < n; i++)
            {
                if (sumW[i] > 0)
                {
                    pts[i] = new Point2f(
                        Math.Clamp((float)(sumX[i] / sumW[i]), 0f, w - 1f),
                        Math.Clamp((float)(sumY[i] / sumW[i]), 0f, h - 1f));
                }
            }
        }

        static Point2f[] SolveTsp2Opt(Point2f[] pts, CancellationToken ct)
        {
            int n = pts.Length;
            var visited = new bool[n];
            var tour = new Point2f[n];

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
                if ((step & 255) == 0) ct.ThrowIfCancellationRequested();

                int next = -1;
                float bestD2 = float.MaxValue;
                var p = tour[step - 1];

                for (int j = 0; j < n; j++)
                {
                    if (visited[j]) continue;
                    float dx = p.X - pts[j].X;
                    float dy = p.Y - pts[j].Y;
                    float d2 = dx * dx + dy * dy;
                    if (d2 < bestD2) { bestD2 = d2; next = j; }
                }

                visited[next] = true;
                tour[step] = pts[next];
            }

            int window = Math.Min(n - 1, 220);
            for (int pass = 0; pass < 3; pass++)
            {
                ct.ThrowIfCancellationRequested();
                bool improved = false;

                for (int i = 0; i < n - 2; i++)
                {
                    int jMax = Math.Min(n - 1, i + window);
                    for (int j = i + 2; j < jMax; j++)
                    {
                        float dBefore = Hypot(tour[i].X - tour[i + 1].X, tour[i].Y - tour[i + 1].Y)
                                      + Hypot(tour[j].X - tour[j + 1].X, tour[j].Y - tour[j + 1].Y);
                        float dAfter = Hypot(tour[i].X - tour[j].X, tour[i].Y - tour[j].Y)
                                     + Hypot(tour[i + 1].X - tour[j + 1].X, tour[i + 1].Y - tour[j + 1].Y);

                        if (dAfter + 1e-3f < dBefore)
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

        static float SampleDarkness(byte[] buf, int w, int h, float x, float y, float gamma)
        {
            float fx = Math.Clamp(x, 0f, w - 1f);
            float fy = Math.Clamp(y, 0f, h - 1f);

            int x0 = (int)fx, y0 = (int)fy;
            int x1 = Math.Min(x0 + 1, w - 1);
            int y1 = Math.Min(y0 + 1, h - 1);

            float tx = fx - x0, ty = fy - y0;
            float top = buf[y0 * w + x0] * (1f - tx) + buf[y0 * w + x1] * tx;
            float bot = buf[y1 * w + x0] * (1f - tx) + buf[y1 * w + x1] * tx;
            float lum = (top * (1f - ty) + bot * ty) / 255f;

            return MathF.Pow(Math.Clamp(1f - lum, 0f, 1f), gamma);
        }

        static void Flush(List<PathPoint> run, List<List<PathPoint>> output)
        {
            if (run.Count >= 2)
                output.Add(new List<PathPoint>(run));
            run.Clear();
        }

        static float Hypot(float x, float y) => MathF.Sqrt(x * x + y * y);
    }
}