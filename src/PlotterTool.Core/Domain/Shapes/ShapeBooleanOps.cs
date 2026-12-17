using PlotterTool.Core.Domain.Shapes;
using System.Collections.Generic;

namespace PlotterTool.Core.Domain.Shapes
{
    /// <summary>
    /// Typ av boolesk operation.
    /// </summary>
    public enum ShapeBooleanOp
    {
        Union,
        Difference,
        Intersect
    }

    /// <summary>
    /// Booleska operationer på flera former samtidigt.
    /// </summary>
    public static class ShapeBooleanOps
    {
        /// <summary>
        /// Utför en boolesk operation på en lista av former.
        /// </summary>
        public static ShapeObject? Execute(IEnumerable<ShapeObject> shapes, ShapeBooleanOp op)
        {
            var list = new List<ShapeObject>(shapes);
            if (list.Count == 0) return null;
            if (list.Count == 1) return list[0];

            ShapeObject? result = list[0];
            for (int i = 1; i < list.Count; i++)
            {
                result = op switch
                {
                    ShapeBooleanOp.Union => ShapeGeometry.Union(result, list[i]),
                    ShapeBooleanOp.Difference => ShapeGeometry.Difference(result, list[i]),
                    ShapeBooleanOp.Intersect => ShapeGeometry.Intersect(result, list[i]),
                    _ => null
                };
                if (result == null) return null;
            }
            return result;
        }

        /// <summary>
        /// Union av flera former (slår ihop alla till en).
        /// </summary>
        public static ShapeObject? Union(IEnumerable<ShapeObject> shapes)
        {
            return Execute(shapes, ShapeBooleanOp.Union);
        }

        /// <summary>
        /// Differens: subtraherar alla efterföljande former från den första.
        /// </summary>
        public static ShapeObject? Difference(IEnumerable<ShapeObject> shapes)
        {
            return Execute(shapes, ShapeBooleanOp.Difference);
        }

        /// <summary>
        /// Intersection av flera former (behåller bara överlapp).
        /// </summary>
        public static ShapeObject? Intersect(IEnumerable<ShapeObject> shapes)
        {
            return Execute(shapes, ShapeBooleanOp.Intersect);
        }
    }
}