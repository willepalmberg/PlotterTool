using PlotterTool.Models;

namespace PlotterTool
{
    public static class Skeleton
    {
        public static void RemoveCorners(byte[] img, int w, int h)
        {
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    if (img[y * w + x] == 0) continue;

                    int n = 0, ax = 0, ay = 0, bx = 0, by = 0;

                    for (int dy = -1; dy <= 1 && n <= 2; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            if (img[(y + dy) * w + x + dx] == 0) continue;
                            if (n == 0) { ax = dx; ay = dy; } else if (n == 1) { bx = dx; by = dy; }
                            n++;
                            if (n > 2) break;
                        }

                    if (n == 2 && Math.Abs(ax - bx) <= 1 && Math.Abs(ay - by) <= 1)
                        img[y * w + x] = 0;
                }
        }

        public static List<PathPoint> Smooth(List<PathPoint> pts, float sigma)
        {
            var n = pts.Count;
            if (sigma <= 0 || n < 3) return pts;

            var closed = MathF.Abs(pts[0].X - pts[^1].X) < 1.5f &&
                          MathF.Abs(pts[0].Y - pts[^1].Y) < 1.5f;

            var m = closed ? n - 1 : n;
            var r = (int)MathF.Ceiling(sigma * 3);
            var wgt = new float[2 * r + 1];

            for (int j = -r; j <= r; j++)
                wgt[j + r] = MathF.Exp(-(j * j) / (2 * sigma * sigma));

            var res = new List<PathPoint>(n);

            for (int i = 0; i < m; i++)
            {
                if (!closed && (i == 0 || i == m - 1)) { res.Add(pts[i]); continue; }

                float sx = 0, sy = 0, sw = 0;

                for (int j = -r; j <= r; j++)
                {
                    var idx = i + j;

                    if (closed) idx = ((idx % m) + m) % m;
                    else if (idx < 0 || idx >= m) continue;

                    var w = wgt[j + r];
                    sx += pts[idx].X * w;
                    sy += pts[idx].Y * w;
                    sw += w;
                }

                res.Add(new PathPoint { X = sx / sw, Y = sy / sw });
            }

            if (closed) res.Add(new PathPoint { X = res[0].X, Y = res[0].Y });
            return res;
        }

        public static List<List<PathPoint>> JoinEnds(List<List<PathPoint>> input, float tol = 1.5f)
        {
            var paths = input.Where(p => p.Count > 0).Select(p => new List<PathPoint>(p)).ToList();
            var alive = Enumerable.Repeat(true, paths.Count).ToArray();

            var cell = Math.Max(tol, 1f);
            var grid = new Dictionary<(int, int), List<int>>();

            (int, int) Cell(PathPoint p) => ((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Y / cell));

            static float Dist(PathPoint a, PathPoint b) =>
                MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

            void Add(int id, PathPoint p)
            {
                var c = Cell(p);
                if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int>();
                l.Add(id);
            }

            for (int i = 0; i < paths.Count; i++)
            {
                Add(i, paths[i][0]);
                Add(i, paths[i][^1]);
            }

            bool Extend(int i)
            {
                var path = paths[i];
                var end = path[^1];
                if (path.Count > 1 && Dist(path[0], end) <= tol) return false;

                var best = -1;
                var bestAtStart = true;
                var bestD = float.MaxValue;
                var (cx, cy) = Cell(end);

                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (!grid.TryGetValue((cx + dx, cy + dy), out var ids)) continue;

                        foreach (int id in ids)
                        {
                            if (id == i || !alive[id]) continue;

                            var ds = Dist(paths[id][0], end);
                            if (ds <= tol && ds < bestD) { best = id; bestD = ds; bestAtStart = true; }

                            var de = Dist(paths[id][^1], end);
                            if (de <= tol && de < bestD) { best = id; bestD = de; bestAtStart = false; }
                        }
                    }

                if (best < 0) return false;

                var other = paths[best];
                if (!bestAtStart) other.Reverse();

                path.AddRange(bestD < 0.001f ? other.Skip(1) : other);
                alive[best] = false;
                Add(i, path[^1]);
                return true;
            }

            for (int i = 0; i < paths.Count; i++)
            {
                if (!alive[i]) continue;
                while (Extend(i)) { }
                paths[i].Reverse();
                while (Extend(i)) { }
            }

            return paths.Where((_, i) => alive[i]).ToList();
        }

        public static List<List<PathPoint>> Join(List<List<PathPoint>> paths)
        {
            static (int, int) K(PathPoint p) => ((int)p.X, (int)p.Y);

            bool merged;

            do
            {
                merged = false;

                var ends = new Dictionary<(int, int), List<(int idx, bool atStart)>>();

                for (int i = 0; i < paths.Count; i++)
                {
                    foreach (var (pt, atStart) in new[] { (paths[i][0], true), (paths[i][^1], false) })
                    {
                        var key = K(pt);
                        if (!ends.TryGetValue(key, out var list)) ends[key] = list = new();
                        list.Add((i, atStart));
                    }
                }

                var consumed = new HashSet<int>();
                var next = new List<List<PathPoint>>();

                foreach (var list in ends.Values)
                {
                    if (list.Count != 2) continue;
                    var (ia, sa) = list[0];
                    var (ib, sb) = list[1];
                    if (ia == ib || consumed.Contains(ia) || consumed.Contains(ib)) continue;

                    var a = new List<PathPoint>(paths[ia]);
                    var b = new List<PathPoint>(paths[ib]);
                    if (sa) a.Reverse();
                    if (!sb) b.Reverse();

                    a.AddRange(b.Skip(1));
                    next.Add(a);
                    consumed.Add(ia);
                    consumed.Add(ib);
                    merged = true;
                }

                for (int i = 0; i < paths.Count; i++)
                    if (!consumed.Contains(i)) next.Add(paths[i]);

                paths = next;
            } while (merged);

            return paths;
        }

        public static void Thin(byte[] img, int w, int h, CancellationToken ct = default)
        {
            var toDelete = new List<int>();
            bool changed;

            do
            {
                ct.ThrowIfCancellationRequested();
                changed = false;

                for (int step = 0; step < 2; step++)
                {
                    toDelete.Clear();

                    for (int y = 1; y < h - 1; y++)
                        for (int x = 1; x < w - 1; x++)
                        {
                            var i = y * w + x;
                            if (img[i] == 0) continue;

                            int p2 = img[i - w], p3 = img[i - w + 1], p4 = img[i + 1],
                                p5 = img[i + w + 1], p6 = img[i + w], p7 = img[i + w - 1],
                                p8 = img[i - 1], p9 = img[i - w - 1];

                            var b = p2 + p3 + p4 + p5 + p6 + p7 + p8 + p9;
                            if (b < 2 || b > 6) continue;

                            var a = (p2 == 0 && p3 == 1 ? 1 : 0) + (p3 == 0 && p4 == 1 ? 1 : 0)
                                  + (p4 == 0 && p5 == 1 ? 1 : 0) + (p5 == 0 && p6 == 1 ? 1 : 0)
                                  + (p6 == 0 && p7 == 1 ? 1 : 0) + (p7 == 0 && p8 == 1 ? 1 : 0)
                                  + (p8 == 0 && p9 == 1 ? 1 : 0) + (p9 == 0 && p2 == 1 ? 1 : 0);

                            if (a != 1) continue;

                            var ok = step == 0
                                ? (p2 * p4 * p6 == 0 && p4 * p6 * p8 == 0)
                                : (p2 * p4 * p8 == 0 && p2 * p6 * p8 == 0);

                            if (ok) toDelete.Add(i);
                        }

                    foreach (int i in toDelete) img[i] = 0;
                    if (toDelete.Count > 0) changed = true;
                }
            } while (changed);
        }

        static readonly (int dx, int dy)[] N8 =
            { (0,-1),(1,-1),(1,0),(1,1),(0,1),(-1,1),(-1,0),(-1,-1) };

        public static List<List<PathPoint>> Trace(byte[] img, int w, int h)
        {
            var result = new List<List<PathPoint>>();
            var usedEdges = new HashSet<long>();

            bool On(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && img[y * w + x] != 0;

            int Degree(int x, int y)
            {
                var d = 0;
                foreach (var (dx, dy) in N8) if (On(x + dx, y + dy)) d++;
                return d;
            }

            long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

            void Walk(int sx, int sy, int nx, int ny)
            {
                var path = new List<PathPoint> { new() { X = sx, Y = sy } };
                int px = sx, py = sy, cx = nx, cy = ny;
                usedEdges.Add(Key(py * w + px, cy * w + cx));

                while (true)
                {
                    path.Add(new PathPoint { X = cx, Y = cy });
                    if (Degree(cx, cy) != 2) break;

                    var moved = false;

                    foreach (var (dx, dy) in N8)
                    {
                        int tx = cx + dx, ty = cy + dy;
                        if (!On(tx, ty) || (tx == px && ty == py)) continue;
                        var k = Key(cy * w + cx, ty * w + tx);
                        if (usedEdges.Contains(k)) continue;

                        usedEdges.Add(k);
                        px = cx; py = cy; cx = tx; cy = ty;
                        moved = true;
                        break;
                    }

                    if (!moved) break;
                }

                if (path.Count >= 2) result.Add(path);
            }

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!On(x, y) || Degree(x, y) == 2) continue;

                    foreach (var (dx, dy) in N8)
                    {
                        int nx = x + dx, ny = y + dy;

                        if (On(nx, ny) && !usedEdges.Contains(Key(y * w + x, ny * w + nx)))
                            Walk(x, y, nx, ny);
                    }
                }

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!On(x, y)) continue;

                    foreach (var (dx, dy) in N8)
                    {
                        int nx = x + dx, ny = y + dy;

                        if (On(nx, ny) && !usedEdges.Contains(Key(y * w + x, ny * w + nx)))
                            Walk(x, y, nx, ny);
                    }
                }

            return result;
        }
    }
}