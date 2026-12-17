using PlotterTool.Core.Domain.GCode;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace PlotterTool.Core.Domain.GCode
{
    /// <summary>
    /// Exporterar G-kod till filer.
    /// </summary>
    public static class GCodeExport
    {
        /// <summary>
        /// Sparar G-kod till fil.
        /// </summary>
        public static void SaveToFile(GCodeResult result, string filePath)
        {
            var sb = new StringBuilder();
            foreach (var line in result.Lines)
            {
                sb.Append(line.Cmd);
                if (!string.IsNullOrEmpty(line.XPre))
                    sb.Append(' ').Append(line.XPre).Append(line.XNum);
                if (!string.IsNullOrEmpty(line.YPre))
                    sb.Append(' ').Append(line.YPre).Append(line.YNum);
                if (!string.IsNullOrEmpty(line.Rest))
                    sb.Append(' ').Append(line.Rest);
                if (!string.IsNullOrEmpty(line.Comment))
                    sb.Append(" ; ").Append(line.Comment);
                sb.AppendLine();
            }
            File.WriteAllText(filePath, sb.ToString(), Encoding.ASCII);
        }

        /// <summary>
        /// Sparar G-kod till fil asynkront.
        /// </summary>
        public static async Task SaveToFileAsync(GCodeResult result, string filePath)
        {
            var sb = new StringBuilder();
            foreach (var line in result.Lines)
            {
                sb.Append(line.Cmd);
                if (!string.IsNullOrEmpty(line.XPre))
                    sb.Append(' ').Append(line.XPre).Append(line.XNum);
                if (!string.IsNullOrEmpty(line.YPre))
                    sb.Append(' ').Append(line.YPre).Append(line.YNum);
                if (!string.IsNullOrEmpty(line.Rest))
                    sb.Append(' ').Append(line.Rest);
                if (!string.IsNullOrEmpty(line.Comment))
                    sb.Append(" ; ").Append(line.Comment);
                sb.AppendLine();
            }
            await File.WriteAllTextAsync(filePath, sb.ToString(), Encoding.ASCII);
        }

        /// <summary>
        /// Exporterar G-kod som råtextsträng.
        /// </summary>
        public static string ToText(GCodeResult result)
        {
            var sb = new StringBuilder();
            foreach (var line in result.Lines)
            {
                sb.Append(line.Cmd);
                if (!string.IsNullOrEmpty(line.XPre))
                    sb.Append(' ').Append(line.XPre).Append(line.XNum);
                if (!string.IsNullOrEmpty(line.YPre))
                    sb.Append(' ').Append(line.YPre).Append(line.YNum);
                if (!string.IsNullOrEmpty(line.Rest))
                    sb.Append(' ').Append(line.Rest);
                if (!string.IsNullOrEmpty(line.Comment))
                    sb.Append(" ; ").Append(line.Comment);
                sb.AppendLine();
            }
            return sb.ToString();
        }

        /// <summary>
        /// Skapar statistiklista för UI-visning.
        /// </summary>
        public static List<GCodeStats> CreateStats(GCodeResult result)
        {
            var stats = new List<GCodeStats>
            {
                new GCodeStats { Icon = "FileCodeOutline", Label = "Rader", Value = result.TotalLines.ToString() },
                new GCodeStats { Icon = "VectorLine", Label = "Ritlängd", Value = $"{result.TotalDrawLength:F1} mm" },
                new GCodeStats { Icon = "VectorLine", Label = "Rörelselängd", Value = $"{result.TotalTravelLength:F1} mm" },
                new GCodeStats { Icon = "ClockOutline", Label = "Uppskattad tid", Value = FormatTime(result.EstimatedTime) },
                new GCodeStats { Icon = "CropFree", Label = "Ytterkant", Value = $"{result.BoundsMinX:F1},{result.BoundsMinY:F1} → {result.BoundsMaxX:F1},{result.BoundsMaxY:F1}" }
            };
            return stats;
        }

        private static string FormatTime(float seconds)
        {
            if (seconds < 60) return $"{seconds:F0}s";
            if (seconds < 3600) return $"{seconds / 60:F1}min";
            return $"{seconds / 3600:F1}h";
        }
    }
}