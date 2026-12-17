using PlotterTool.Core.Domain.Shapes;
using System.Collections.Generic;
using System.Linq;

namespace PlotterTool.Core.Domain.Shapes
{
    /// <summary>
    /// Justering, fördelning, ordning och storleksmatchning för former.
    /// Alla operationer arbetar på världskoordinater (X, Y, Width, Height).
    /// </summary>
    public static class ShapeAlignment
    {
        /// <summary>
        /// Justerar former horisontellt/vertikalt.
        /// </summary>
        public static void Align(IEnumerable<ShapeObject> shapes, AlignType type)
        {
            var list = shapes.Where(s => s != null).ToList();
            if (list.Count < 2) return;

            float target = type switch
            {
                AlignType.Left => list.Min(s => s.X),
                AlignType.CenterHorizontal => list.Average(s => s.X + s.Width / 2f),
                AlignType.Right => list.Max(s => s.X + s.Width),
                AlignType.Top => list.Min(s => s.Y),
                AlignType.CenterVertical => list.Average(s => s.Y + s.Height / 2f),
                AlignType.Bottom => list.Max(s => s.Y + s.Height),
                _ => 0
            };

            foreach (var s in list)
            {
                switch (type)
                {
                    case AlignType.Left: s.X = target; break;
                    case AlignType.CenterHorizontal: s.X = target - s.Width / 2f; break;
                    case AlignType.Right: s.X = target - s.Width; break;
                    case AlignType.Top: s.Y = target; break;
                    case AlignType.CenterVertical: s.Y = target - s.Height / 2f; break;
                    case AlignType.Bottom: s.Y = target - s.Height; break;
                }
            }
        }

        /// <summary>
        /// Fördelar former jämnt horisontellt eller vertikalt.
        /// </summary>
        public static void Distribute(IEnumerable<ShapeObject> shapes, DistributeType type)
        {
            var list = shapes.Where(s => s != null).OrderBy(s => type == DistributeType.Horizontal ? s.X + s.Width / 2f : s.Y + s.Height / 2f).ToList();
            if (list.Count < 3) return;

            float firstCenter = type == DistributeType.Horizontal ? list.First().X + list.First().Width / 2f : list.First().Y + list.First().Height / 2f;
            float lastCenter = type == DistributeType.Horizontal ? list.Last().X + list.Last().Width / 2f : list.Last().Y + list.Last().Height / 2f;
            float step = (lastCenter - firstCenter) / (list.Count - 1);

            for (int i = 1; i < list.Count - 1; i++)
            {
                float targetCenter = firstCenter + i * step;
                if (type == DistributeType.Horizontal)
                    list[i].X = targetCenter - list[i].Width / 2f;
                else
                    list[i].Y = targetCenter - list[i].Height / 2f;
            }
        }

        /// <summary>
        /// Ändrar Z-ordning (rendering order) för former.
        /// Antas att listan redan är sorterad efter Z-index (index 0 = bakst).
        /// </summary>
        public static void Order(List<ShapeObject> shapes, OrderType type, int selectedIndex)
        {
            if (selectedIndex < 0 || selectedIndex >= shapes.Count) return;

            var item = shapes[selectedIndex];
            shapes.RemoveAt(selectedIndex);

            int newIndex = type switch
            {
                OrderType.BringToFront => shapes.Count,
                OrderType.BringForward => System.Math.Min(selectedIndex + 1, shapes.Count),
                OrderType.SendBackward => System.Math.Max(selectedIndex - 1, 0),
                OrderType.SendToBack => 0,
                _ => selectedIndex
            };

            shapes.Insert(newIndex, item);
        }

        /// <summary>
        /// Matchar storlek (bredd, höjd eller båda) till referensformen (först i listan).
        /// </summary>
        public static void MatchSize(IEnumerable<ShapeObject> shapes, MatchSizeType type)
        {
            var list = shapes.Where(s => s != null).ToList();
            if (list.Count < 2) return;

            var reference = list[0];
            float refWidth = reference.Width;
            float refHeight = reference.Height;

            for (int i = 1; i < list.Count; i++)
            {
                var s = list[i];
                switch (type)
                {
                    case MatchSizeType.Width:
                        s.Width = refWidth;
                        break;
                    case MatchSizeType.Height:
                        s.Height = refHeight;
                        break;
                    case MatchSizeType.Both:
                        s.Width = refWidth;
                        s.Height = refHeight;
                        break;
                }
            }
        }

        /// <summary>
        /// Centrerar former på en given punkt (t.ex. bäddcentrum).
        /// </summary>
        public static void CenterOn(IEnumerable<ShapeObject> shapes, float centerX, float centerY)
        {
            var list = shapes.Where(s => s != null).ToList();
            if (list.Count == 0) return;

            // Compute collective bounds
            float minX = list.Min(s => s.X);
            float minY = list.Min(s => s.Y);
            float maxX = list.Max(s => s.X + s.Width);
            float maxY = list.Max(s => s.Y + s.Height);

            float groupW = maxX - minX;
            float groupH = maxY - minY;
            float offsetX = centerX - (minX + groupW / 2f);
            float offsetY = centerY - (minY + groupH / 2f);

            foreach (var s in list)
            {
                s.X += offsetX;
                s.Y += offsetY;
            }
        }

        /// <summary>
        /// Justerar former till en grid (snap to grid).
        /// </summary>
        public static void SnapToGrid(IEnumerable<ShapeObject> shapes, float gridSize)
        {
            if (gridSize <= 0) return;
            foreach (var s in shapes)
            {
                s.X = MathF.Round(s.X / gridSize) * gridSize;
                s.Y = MathF.Round(s.Y / gridSize) * gridSize;
                s.Width = MathF.Round(s.Width / gridSize) * gridSize;
                s.Height = MathF.Round(s.Height / gridSize) * gridSize;
            }
        }
    }
}