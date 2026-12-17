using PlotterTool.Core.Domain.Shapes;
using PlotterTool.Core.Domain.GCode;
using SkiaSharp;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PlotterTool.Core.Domain.Serialization
{
    /// <summary>
    /// Serialiserar/deserialiserar projekt (former + inställningar).
    /// </summary>
    public static class ProjectSerializer
    {
        public class ProjectFile
        {
            public string Version { get; set; } = "1.0";
            public List<ShapeData> Shapes { get; set; } = new();
            public MachineSettingsData Machine { get; set; } = new();
            public ViewStateData View { get; set; } = new();
        }

        public class ShapeData
        {
            public int Id { get; set; }
            public ShapeType Type { get; set; }
            public bool IsPath { get; set; }
            public float X { get; set; }
            public float Y { get; set; }
            public float Width { get; set; }
            public float Height { get; set; }
            public float Rotation { get; set; }
            public float Radius { get; set; }
            public float PenWidth { get; set; }
            public FillMode Fill { get; set; }
            public float FillSpacing { get; set; }
            public float FillAngle { get; set; }
            public int InsetCount { get; set; }
            public bool DrawOutline { get; set; }
            public string? Text { get; set; }
            public string? FontFamily { get; set; }
            public float FontSize { get; set; }
            public List<List<PathPointData>>? PathContours { get; set; }
        }

        public class PathPointData
        {
            public float X { get; set; }
            public float Y { get; set; }
            public bool IsOnCurve { get; set; }
        }

        public class MachineSettingsData
        {
            public float BedWidth { get; set; } = 200f;
            public float BedHeight { get; set; } = 200f;
            public float DrawFeed { get; set; } = 1000f;
            public float TravelFeed { get; set; } = 3000f;
            public string PenUpCmd { get; set; } = "M3 S0";
            public string PenDownCmd { get; set; } = "M3 S255";
            public OriginCorner Origin { get; set; } = OriginCorner.BottomLeft;
        }

        public class ViewStateData
        {
            public float PanX { get; set; }
            public float PanY { get; set; }
            public float Zoom { get; set; } = 1f;
        }

        /// <summary>
        /// Sparar projekt till fil.
        /// </summary>
        public static void Save(string filePath, IEnumerable<ShapeObject> shapes, GCodeSettings machineSettings, float panX, float panY, float zoom)
        {
            var project = new ProjectFile
            {
                Shapes = new List<ShapeData>(),
                Machine = new MachineSettingsData
                {
                    BedWidth = machineSettings.BedWidth,
                    BedHeight = machineSettings.BedHeight,
                    DrawFeed = machineSettings.DrawFeed,
                    TravelFeed = machineSettings.TravelFeed,
                    PenUpCmd = machineSettings.PenUpCmd,
                    PenDownCmd = machineSettings.PenDownCmd,
                    Origin = machineSettings.Origin
                },
                View = new ViewStateData
                {
                    PanX = panX,
                    PanY = panY,
                    Zoom = zoom
                }
            };

            foreach (var s in shapes)
            {
                var data = new ShapeData
                {
                    Id = s.Id,
                    Type = s.ShapeType,
                    IsPath = s.IsPath,
                    X = s.X,
                    Y = s.Y,
                    Width = s.Width,
                    Height = s.Height,
                    Rotation = s.Rotation,
                    Radius = s.Radius,
                    PenWidth = s.PenWidth,
                    Fill = s.Fill,
                    FillSpacing = s.FillSpacing,
                    FillAngle = s.FillAngle,
                    InsetCount = s.InsetCount,
                    DrawOutline = s.DrawOutline,
                    Text = s.Text,
                    FontFamily = s.FontFamily,
                    FontSize = s.FontSize
                };

                if (s.IsPath && s.PathData != null)
                {
                    data.PathContours = new List<List<PathPointData>>();
                    using var it = s.PathData.CreateRawIterator();
                    var pts = new SKPoint[4];
                    SKPathVerb verb;
                    List<PathPointData>? cur = null;

                    while ((verb = it.Next(pts)) != SKPathVerb.Done)
                    {
                        switch (verb)
                        {
                            case SKPathVerb.Move:
                                if (cur != null && cur.Count > 0)
                                    data.PathContours.Add(cur);
                                cur = new List<PathPointData> { new() { X = pts[0].X, Y = pts[0].Y, IsOnCurve = true } };
                                break;
                            case SKPathVerb.Line:
                                if (cur != null)
                                    cur.Add(new PathPointData { X = pts[1].X, Y = pts[1].Y, IsOnCurve = true });
                                break;
                            case SKPathVerb.Quad:
                            case SKPathVerb.Conic:
                            case SKPathVerb.Cubic:
                                if (cur != null)
                                    cur.Add(new PathPointData { X = pts[pts.Length - 1].X, Y = pts[pts.Length - 1].Y, IsOnCurve = false });
                                break;
                            case SKPathVerb.Close:
                                if (cur != null && cur.Count > 0)
                                {
                                    data.PathContours.Add(cur);
                                    cur = null;
                                }
                                break;
                        }
                    }
                    if (cur != null && cur.Count > 0)
                        data.PathContours.Add(cur);
                }

                project.Shapes.Add(data);
            }

            var json = JsonSerializer.Serialize(project, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            File.WriteAllText(filePath, json);
        }

        /// <summary>
        /// Laddar projekt från fil.
        /// </summary>
        public static (List<ShapeObject> shapes, GCodeSettings machineSettings, float panX, float panY, float zoom) Load(string filePath)
        {
            var json = File.ReadAllText(filePath);
            var project = JsonSerializer.Deserialize<ProjectFile>(json)
                ?? throw new InvalidDataException("Invalid project file");

            var shapes = new List<ShapeObject>();
            foreach (var data in project.Shapes)
            {
                ShapeObject shape;
                if (data.IsPath && data.PathContours != null && data.PathContours.Count > 0)
                {
                    using var builder = new SKPathBuilder();
                    foreach (var contour in data.PathContours)
                    {
                        if (contour.Count == 0) continue;
                        builder.MoveTo(contour[0].X, contour[0].Y);
                        for (int i = 1; i < contour.Count; i++)
                        {
                            if (contour[i].IsOnCurve)
                                builder.LineTo(contour[i].X, contour[i].Y);
                            else
                                builder.LineTo(contour[i].X, contour[i].Y); // Simplified - would need proper curve reconstruction
                        }
                        builder.Close();
                    }
                    shape = ShapeFactory.CreateFromPath(builder.Detach(), data.PenWidth);
                    shape.Id = data.Id;
                    shape.Fill = data.Fill;
                    shape.FillSpacing = data.FillSpacing;
                    shape.FillAngle = data.FillAngle;
                    shape.InsetCount = data.InsetCount;
                    shape.DrawOutline = data.DrawOutline;
                }
                else
                {
                    shape = data.Type switch
                    {
                        ShapeType.Rect => ShapeFactory.CreateRect(data.X, data.Y, data.Width, data.Height, data.PenWidth),
                        ShapeType.RoundRect => ShapeFactory.CreateRoundRect(data.X, data.Y, data.Width, data.Height, data.Radius, data.PenWidth),
                        ShapeType.Circle => ShapeFactory.CreateCircle(data.X, data.Y, data.Width, data.PenWidth),
                        ShapeType.Triangle => ShapeFactory.CreateTriangle(data.X, data.Y, data.Width, data.Height, data.PenWidth),
                        ShapeType.Text => ShapeFactory.CreateText(data.X, data.Y, data.Text ?? "", data.FontFamily ?? "Arial", data.FontSize, data.PenWidth),
                        _ => ShapeFactory.CreateRect(data.X, data.Y, data.Width, data.Height, data.PenWidth)
                    };
                    shape.Id = data.Id;
                    shape.Rotation = data.Rotation;
                    shape.Fill = data.Fill;
                    shape.FillSpacing = data.FillSpacing;
                    shape.FillAngle = data.FillAngle;
                    shape.InsetCount = data.InsetCount;
                    shape.DrawOutline = data.DrawOutline;
                    if (data.Type == ShapeType.Text)
                    {
                        shape.Text = data.Text ?? "";
                        shape.FontFamily = data.FontFamily ?? "Arial";
                        shape.FontSize = data.FontSize;
                    }
                }
                shapes.Add(shape);
            }

            var machineSettings = new GCodeSettings
            {
                BedWidth = project.Machine.BedWidth,
                BedHeight = project.Machine.BedHeight,
                DrawFeed = project.Machine.DrawFeed,
                TravelFeed = project.Machine.TravelFeed,
                PenUpCmd = project.Machine.PenUpCmd,
                PenDownCmd = project.Machine.PenDownCmd,
                Origin = project.Machine.Origin
            };

            return (shapes, machineSettings, project.View.PanX, project.View.PanY, project.View.Zoom);
        }
    }
}