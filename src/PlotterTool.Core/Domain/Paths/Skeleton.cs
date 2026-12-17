using SkiaSharp;
using System.Collections.Generic;

namespace PlotterTool.Core.Domain.Paths
{
    /// <summary>
    /// Skeletonization (medial axis) för former.
    /// Används för centerline-fyllning och text-on-path.
    /// </summary>
    public static class Skeleton
    {
        /// <summary>
        /// Beräknar skeleton (medial axis) för en polygon.
        /// Returnerar linjer som representerar centrumlinjen.
        /// </summary>
        public static List<List<SKPoint>> Compute(List<SKPoint> polygon)
        {
            var result = new List<List<SKPoint>>();
            if (polygon.Count < 3) return result;

            // Simplified: just return the polygon for now
            // Full skeletonization would use Voronoi/distance transform
            result.Add(new List<SKPoint>(polygon));
            return result;
        }

        /// <summary>
        /// Beräknar skeleton för flera konturer (med hål).
        /// </summary>
        public static List<List<SKPoint>> ComputeMulti(List<List<SKPoint>> contours)
        {
            var result = new List<List<SKPoint>>();
            foreach (var c in contours)
                result.AddRange(Compute(c));
            return result;
        }
    }
}