using PlotterTool.Core.Domain.Shapes;
using PlotterTool.Core.Domain.Fill;
using SkiaSharp;
using System.Collections.Generic;

namespace PlotterTool.Core.Application.Services
{
    /// <summary>
    /// Cache för fyllningsbanor för att undvika omberäkning.
    /// </summary>
    public class FillCacheService
    {
        private readonly Dictionary<long, List<List<SKPoint>>> _cache = new();

        public List<List<SKPoint>>? GetOrGenerate(ShapeObject shape)
        {
            if (shape.Fill == FillMode.None)
                return null;

            var key = ComputeCacheKey(shape);
            if (key == shape.FillCacheKey && _cache.TryGetValue(key, out var cached))
                return cached;

            var paths = FillEngine.GenerateFillPaths(shape);
            _cache[key] = paths;
            shape.FillCacheKey = key;
            return paths;
        }

        public void Invalidate(ShapeObject shape)
        {
            if (shape.FillCacheKey != 0 && _cache.ContainsKey(shape.FillCacheKey))
                _cache.Remove(shape.FillCacheKey);
            shape.FillCacheKey = 0;
        }

        public void InvalidateAll()
        {
            _cache.Clear();
        }

        public void Clear() => _cache.Clear();

        private long ComputeCacheKey(ShapeObject shape)
        {
            unchecked
            {
                long hash = 17;
                hash = hash * 31 + shape.Id;
                hash = hash * 31 + (int)shape.Fill;
                hash = hash * 31 + BitConverter.SingleToInt32Bits(shape.FillSpacing);
                hash = hash * 31 + BitConverter.SingleToInt32Bits(shape.FillAngle);
                hash = hash * 31 + shape.InsetCount;
                hash = hash * 31 + BitConverter.SingleToInt32Bits(shape.PenWidth);
                hash = hash * 31 + BitConverter.SingleToInt32Bits(shape.X);
                hash = hash * 31 + BitConverter.SingleToInt32Bits(shape.Y);
                hash = hash * 31 + BitConverter.SingleToInt32Bits(shape.Width);
                hash = hash * 31 + BitConverter.SingleToInt32Bits(shape.Height);
                hash = hash * 31 + BitConverter.SingleToInt32Bits(shape.Rotation);
                hash = hash * 31 + BitConverter.SingleToInt32Bits(shape.Radius);
                if (shape.IsPath && shape.PathData != null)
                {
                    var bounds = new SKRect();
                    shape.PathData.GetBounds(out bounds);
                    hash = hash * 31 + BitConverter.SingleToInt32Bits(bounds.Left);
                    hash = hash * 31 + BitConverter.SingleToInt32Bits(bounds.Top);
                    hash = hash * 31 + BitConverter.SingleToInt32Bits(bounds.Width);
                    hash = hash * 31 + BitConverter.SingleToInt32Bits(bounds.Height);
                }
                return hash;
            }
        }
    }
}