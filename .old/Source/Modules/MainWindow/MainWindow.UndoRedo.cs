using PlotterTool.Modules.Paths;
using PlotterTool.src.Modules.MainWindow;
using System.Windows;

namespace PlotterTool
{
    public partial class MainWindow
    {
        // ───────────────────────── Keybindings ─────────────────────────
        //  Ctrl+Z                Undo
        //  Ctrl+Y / Ctrl+Shift+Z Redo
        //  Ctrl+A                Markera alla
        //  Ctrl+D                Duplicera
        //  Delete / Backspace    Ta bort
        //  Esc                   Avmarkera
        //  Piltangenter          Flytta 1 mm  (Shift = 10 mm, Ctrl = 0.1 mm)
        //  Ctrl+Shift+H / V      Flip horisontellt / vertikalt
        //  Ctrl+0                Centrera vyn

        sealed class UndoState
        {
            public List<ShapeObject> Shapes = new();
            public int[] Selected = Array.Empty<int>();
            public int Primary = -1;
        }

        private int MaxUndo = 100;
        readonly List<UndoState> undoStack = new();
        readonly Stack<UndoState> redoStack = new();
        UndoState currentState = new();

        bool InteractionActive =>
            isDraggingSelected || isDraggingGroup || isResizing || isRotating || isMarquee;

        void InitUndoRedo()
        {
            MaxUndo = Math.Max(1, AppSettings.Current.UndoSteps);
            currentState = CaptureState();
            UpdateUndoButtons();
        }

        UndoState CaptureState()
        {
            var st = new UndoState
            {
                Shapes = ShapeObjects.Select(s => s.Clone()).ToList(),
                Primary = selected == null ? -1 : ShapeObjects.IndexOf(selected)
            };

            st.Selected = ShapeObjects
                .Select((s, i) => (s, i))
                .Where(t => selectedSet.Contains(t.s))
                .Select(t => t.i)
                .ToArray();

            return st;
        }

        public void UpdateMaxUndo(int maxUndo)
        {
            MaxUndo = Math.Max(1, maxUndo);
            if (undoStack.Count > MaxUndo)
            {
                undoStack.RemoveRange(0, undoStack.Count - MaxUndo);
                UpdateUndoButtons();
            }
        }

        static bool SameShape(ShapeObject a, ShapeObject b)
        {
            if (a.X != b.X || a.Y != b.Y || a.Width != b.Width || a.Height != b.Height ||
                a.Scale != b.Scale || a.Shape != b.Shape || a.Radius != b.Radius ||
                a.Rotation != b.Rotation || a.isPath != b.isPath ||
                a.points.Count != b.points.Count)
                return false;

            for (int i = 0; i < a.points.Count; i++)
            {
                var p = a.points[i];
                var q = b.points[i];
                if (p.X != q.X || p.Y != q.Y) return false;
            }

            return true;
        }

        bool SceneMatches(UndoState st)
        {
            if (ShapeObjects.Count != st.Shapes.Count) return false;

            for (int i = 0; i < ShapeObjects.Count; i++)
                if (!SameShape(ShapeObjects[i], st.Shapes[i])) return false;

            return true;
        }

        void CommitState()
        {
            var now = CaptureState();

            if (SceneMatches(currentState))
            {
                currentState.Selected = now.Selected;
                currentState.Primary = now.Primary;
                return;
            }

            undoStack.Add(currentState);
            if (undoStack.Count > MaxUndo) undoStack.RemoveAt(0);
            redoStack.Clear();
            currentState = now;
            UpdateUndoButtons();
            SetDirty(true);
        }

        void Undo()
        {
            if (undoStack.Count == 0 || InteractionActive) return;

            redoStack.Push(currentState);
            currentState = undoStack[^1];
            undoStack.RemoveAt(undoStack.Count - 1);

            RestoreState(currentState);
        }

        void Redo()
        {
            if (redoStack.Count == 0 || InteractionActive) return;

            undoStack.Add(currentState);
            if (undoStack.Count > MaxUndo) undoStack.RemoveAt(0);
            currentState = redoStack.Pop();

            RestoreState(currentState);
        }

        void RestoreState(UndoState st)
        {
            ShapeObjects.Clear();
            foreach (var s in st.Shapes) ShapeObjects.Add(s.Clone());

            selectedSet.Clear();
            selectionHistory.Clear();
            selectionOrder.Clear();
            selected = null;

            foreach (int i in st.Selected)
                if (i >= 0 && i < ShapeObjects.Count)
                    selectedSet.Add(ShapeObjects[i]);

            if (st.Primary >= 0 && st.Primary < ShapeObjects.Count &&
                selectedSet.Contains(ShapeObjects[st.Primary]))
                selected = ShapeObjects[st.Primary];
            else
                selected = selectedSet.FirstOrDefault();

            foreach (var s in selectedSet.Where(s => s != selected)) selectionHistory.Add(s);
            if (selected != null) selectionHistory.Add(selected);
            SyncSelectionOrder();

            if (mode == "gcode") EditorMode();

            UpdatePropertiesPanel();
            UpdateExportButton();
            UpdateUndoButtons();
            RequestRedraw();
        }

        void UpdateUndoButtons()
        {
            if (UndoButton == null || RedoButton == null) return;
            UndoButton.IsEnabled = undoStack.Count > 0;
            RedoButton.IsEnabled = redoStack.Count > 0;
        }

        void UndoClick(object sender, RoutedEventArgs e) => Undo();

        void RedoClick(object sender, RoutedEventArgs e) => Redo();

        void NudgeSelected(float dx, float dy)
        {
            foreach (var s in selectedSet)
            {
                s.X += dx;
                s.Y += dy;
            }

            UpdatePropertiesPanel();
            UpdateExportButton();
            RequestRedraw();
            CommitState();
        }
    }
}