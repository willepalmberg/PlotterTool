using System.Windows.Input;

namespace PlotterTool.UI.Input
{
    /// <summary>
    /// Globala tangentbindningar för applikationen.
    /// </summary>
    public static class KeyBindings
    {
        // File
        public static readonly KeyGesture NewProject = new(Key.N, ModifierKeys.Control);
        public static readonly KeyGesture SaveProject = new(Key.S, ModifierKeys.Control);
        public static readonly KeyGesture LoadProject = new(Key.O, ModifierKeys.Control);

        // Edit
        public static readonly KeyGesture Undo = new(Key.Z, ModifierKeys.Control);
        public static readonly KeyGesture Redo = new(Key.Y, ModifierKeys.Control);
        public static readonly KeyGesture Copy = new(Key.C, ModifierKeys.Control);
        public static readonly KeyGesture Paste = new(Key.V, ModifierKeys.Control);
        public static readonly KeyGesture Delete = new(Key.Delete);
        public static readonly KeyGesture SelectAll = new(Key.A, ModifierKeys.Control);
        public static readonly KeyGesture Deselect = new(Key.Escape);

        // View
        public static readonly KeyGesture FitSelection = new(Key.F, ModifierKeys.Control);
        public static readonly KeyGesture CenterView = new(Key.D0, ModifierKeys.Control);
        public static readonly KeyGesture ZoomIn = new(Key.OemPlus, ModifierKeys.Control);
        public static readonly KeyGesture ZoomOut = new(Key.OemMinus, ModifierKeys.Control);

        // Mode
        public static readonly KeyGesture ToggleMode = new(Key.Tab);

        // Alignment (Ctrl+Shift+Arrow)
        public static readonly KeyGesture AlignLeft = new(Key.Left, ModifierKeys.Control | ModifierKeys.Shift);
        public static readonly KeyGesture AlignRight = new(Key.Right, ModifierKeys.Control | ModifierKeys.Shift);
        public static readonly KeyGesture AlignTop = new(Key.Up, ModifierKeys.Control | ModifierKeys.Shift);
        public static readonly KeyGesture AlignBottom = new(Key.Down, ModifierKeys.Control | ModifierKeys.Shift);
        public static readonly KeyGesture AlignCenterH = new(Key.H, ModifierKeys.Control | ModifierKeys.Shift);
        public static readonly KeyGesture AlignCenterV = new(Key.V, ModifierKeys.Control | ModifierKeys.Shift);

        // Order (Ctrl+[ / Ctrl+])
        public static readonly KeyGesture BringForward = new(Key.OemCloseBrackets, ModifierKeys.Control);
        public static readonly KeyGesture SendBackward = new(Key.OemOpenBrackets, ModifierKeys.Control);
        public static readonly KeyGesture BringToFront = new(Key.OemCloseBrackets, ModifierKeys.Control | ModifierKeys.Shift);
        public static readonly KeyGesture SendToBack = new(Key.OemOpenBrackets, ModifierKeys.Control | ModifierKeys.Shift);

        // Match Size
        public static readonly KeyGesture MatchWidth = new(Key.W, ModifierKeys.Control | ModifierKeys.Shift);
        public static readonly KeyGesture MatchHeight = new(Key.H, ModifierKeys.Control | ModifierKeys.Shift);
        public static readonly KeyGesture MatchBoth = new(Key.B, ModifierKeys.Control | ModifierKeys.Shift);

        // Snapping
        public static readonly KeyGesture ToggleSnapping = new(Key.S, ModifierKeys.Control | ModifierKeys.Shift);

        /// <summary>
        /// Kollar om en gestur matchar ett KeyEventArgs.
        /// </summary>
        public static bool Matches(KeyGesture gesture, KeyEventArgs e)
        {
            return gesture.Matches(null, e);
        }
    }
}