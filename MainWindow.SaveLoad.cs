using System;
using System.Collections.Generic;
using System.Text;
using PlotterTool.Models;

namespace PlotterTool
{
    public partial class MainWindow
    {
        public class SaveFile
        {
            public float BedWidth { get; set; } = 200;
            public float BedHeight { get; set; } = 200;
            public string Origin { get; set; } = "OriginTopLeft";
            public List<ShapeObject> Shapes { get; set; } = new();
        }

        public void SaveProject(object sender, System.Windows.RoutedEventArgs e)
        {
            var saveFile = new SaveFile
            {
                BedWidth = (float)BuildPlate.Width,
                BedHeight = (float)BuildPlate.Height,
                Origin = origin,
                Shapes = ShapeObjects
            };
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                FileName = "project",
                DefaultExt = ".json",
                Filter = "JSON files (.json)|*.json|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog() == true)
            {
                string json = System.Text.Json.JsonSerializer.Serialize(saveFile, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                System.IO.File.WriteAllText(dlg.FileName, json);
            }
        }

        public void LoadProject(object sender, System.Windows.RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                DefaultExt = ".json",
                Filter = "JSON files (.json)|*.json|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog() == true)
            {
                string json = System.IO.File.ReadAllText(dlg.FileName);
                var saveFile = System.Text.Json.JsonSerializer.Deserialize<SaveFile>(json);
                if (saveFile != null)
                {
                    BuildPlate.Width = saveFile.BedWidth;
                    BuildPlate.Height = saveFile.BedHeight;
                    origin = saveFile.Origin;
                    ShapeObjects.Clear();
                    ShapeObjects.AddRange(saveFile.Shapes);
                    CommitState();
                    UpdatePropertiesPanel();
                    ApplyView();
                }
            }
        }
    }
}
