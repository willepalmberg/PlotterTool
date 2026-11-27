using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows.Media;

namespace PlotterTool.Models
{
    public partial class MainWindow
    {
        private static readonly Brush BrushCmd = Frozen("#FFC792EA");
        private static readonly Brush BrushCoord = Frozen("#FF82AAFF");
        private static readonly Brush BrushX = Frozen("#FFFF5370");
        private static readonly Brush BrushY = Frozen("#FFC3E88D");
        private static readonly Brush BrushComment = Frozen("#FF808080");
        private static readonly Brush BrushFeed = Frozen("#FF5C6370");
        private static readonly Brush BrushPenDown = Frozen("#FF7DDB7D");
        private static readonly Brush BrushPenUp = Frozen("#FFFFC857");

        public sealed class GcodeLineItem : INotifyPropertyChanged
        {
            public string Text { get; init; } = "";
            public string Cmd { get; init; } = "";
            public string XPre { get; init; } = "";
            public string XNum { get; init; } = "";
            public string YPre { get; init; } = "";
            public string YNum { get; init; } = "";
            public string Rest { get; init; } = "";
            public string Comment { get; init; } = "";

            private bool isSelected;
            public bool IsSelected
            {
                get => isSelected;
                set
                {
                    if (isSelected == value) return;
                    isSelected = value;
                    PropertyChanged?.Invoke(this, new(nameof(IsSelected)));
                    PropertyChanged?.Invoke(this, new(nameof(CmdBrush)));
                    PropertyChanged?.Invoke(this, new(nameof(XBrush)));
                    PropertyChanged?.Invoke(this, new(nameof(YBrush)));
                    PropertyChanged?.Invoke(this, new(nameof(RestBrush)));
                    PropertyChanged?.Invoke(this, new(nameof(CommentBrush)));
                    PropertyChanged?.Invoke(this, new(nameof(FeedBrush)));
                }
            }

            public Brush CmdBrush => isSelected ? Brushes.White
                : Cmd == "M3" ? BrushPenDown
                : Cmd == "M5" ? BrushPenUp
                : BrushCmd;

            public Brush XBrush => isSelected ? Brushes.White : BrushX;
            public Brush YBrush => isSelected ? Brushes.White : BrushY;
            public Brush RestBrush => isSelected ? Brushes.White : BrushCoord;
            public Brush CommentBrush => isSelected ? Brushes.White : BrushComment;
            public Brush FeedBrush => isSelected ? Brushes.White : BrushFeed;


            public event PropertyChangedEventHandler? PropertyChanged;
            public override string ToString() => Text;

        }

        public static GcodeLineItem ParseLine(string line)
        {
            static string Fmt(string s) =>
                double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
                    ? d.ToString("0.000", CultureInfo.InvariantCulture).PadLeft(6)
                    : s;

            string code = line, comment = "";
            int semi = line.IndexOf(';');
            if (semi >= 0)
            {
                code = line[..semi];
                comment = " " + line[semi..];
            }

            var tokens = code.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            string cmd = tokens.Length > 0 ? tokens[0] : "";
            string xPre = "", xNum = "", yPre = "", yNum = "", rest = "";

            for (int i = 1; i < tokens.Length; i++)
            {
                var t = tokens[i];
                if (t.StartsWith('X')) { xPre = " X"; xNum = Fmt(t[1..]); }
                else if (t.StartsWith('Y')) { yPre = " Y"; yNum = Fmt(t[1..]); }
                else rest += " " + t;
            }


            return new GcodeLineItem
            {
                Text = line,
                Cmd = cmd,
                XPre = xPre,
                XNum = xNum,
                YPre = yPre,
                YNum = yNum,
                Rest = rest,
                Comment = comment
            };
        }

        public static Brush Frozen(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            b.Freeze();
            return b;
        }
    }
}
