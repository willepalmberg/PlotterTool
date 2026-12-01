using PlotterTool.Models;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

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


        private sealed class UndoState
        {
            public List<ShapeObject> Shapes = new();
            public int[] Selected = Array.Empty<int>();
            public int Primary = -1;
        }

        private const int MaxUndo = 100;
        private readonly List<UndoState> undoStack = new();
        private readonly Stack<UndoState> redoStack = new();
        private UndoState currentState = new();

        private bool InteractionActive =>
            isDraggingSelected || isDraggingGroup || isResizing || isRotating || isMarquee;

        private void InitUndoRedo()
        {
            currentState = CaptureState();
            UpdateUndoButtons();
        }

        private UndoState CaptureState()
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

        private static bool SameShape(ShapeObject a, ShapeObject b)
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

        private bool SceneMatches(UndoState st)
        {
            if (ShapeObjects.Count != st.Shapes.Count) return false;
            for (int i = 0; i < ShapeObjects.Count; i++)
                if (!SameShape(ShapeObjects[i], st.Shapes[i])) return false;
            return true;
        }

        private void CommitState()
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

        private void Undo()
        {
            if (undoStack.Count == 0 || InteractionActive) return;

            redoStack.Push(currentState);
            currentState = undoStack[^1];
            undoStack.RemoveAt(undoStack.Count - 1);

            RestoreState(currentState);
        }

        private void Redo()
        {
            if (redoStack.Count == 0 || InteractionActive) return;

            undoStack.Add(currentState);
            currentState = redoStack.Pop();

            RestoreState(currentState);
        }

        private void RestoreState(UndoState st)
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
            ShapeObjectLayer.InvalidateVisual();
        }

        private void UpdateUndoButtons()
        {
            if (UndoButton == null || RedoButton == null) return;
            UndoButton.IsEnabled = undoStack.Count > 0;
            RedoButton.IsEnabled = redoStack.Count > 0;
        }

        private void UndoClick(object sender, RoutedEventArgs e) => Undo();
        private void RedoClick(object sender, RoutedEventArgs e) => Redo();

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.FocusedElement is TextBox) return;

            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            bool editor = mode == "editor";

            switch (e.Key)
            {
                case Key.Z when ctrl:
                    if (shift) Redo(); else Undo();
                    break;

                case Key.Y when ctrl:
                    Redo();
                    break;

                case Key.D0 when ctrl:
                case Key.NumPad0 when ctrl:
                    CenterView();
                    break;

                case Key.A when ctrl && editor:
                    if (InteractionActive) return;
                    SelectMany(ShapeObjects.ToList());
                    break;

                case Key.D when ctrl && editor:
                    CopySelected(this, e);
                    break;

                case Key.H when ctrl && shift && editor:
                    FlipSelected(horizontal: true);
                    CommitState();
                    break;

                case Key.V when ctrl && shift && editor:
                    FlipSelected(horizontal: false);
                    CommitState();
                    break;

                case Key.Delete when editor:
                case Key.Back when editor:
                    if (InteractionActive || selectedSet.Count == 0) return;
                    DeleteSelected(this, e);
                    break;

                case Key.Escape when editor:
                    if (InteractionActive) return;
                    Select(null);
                    break;

                case Key.Left when editor:
                case Key.Right when editor:
                case Key.Up when editor:
                case Key.Down when editor:
                    if (InteractionActive || selectedSet.Count == 0) return;
                    float step = shift ? 10f : ctrl ? 0.1f : 1f;
                    float dx = e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0f;
                    float dy = e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0f;
                    NudgeSelected(dx, dy);
                    break;

                default:
                    return;
            }

            e.Handled = true;
        }

        private void NudgeSelected(float dx, float dy)
        {
            foreach (var s in selectedSet)
            {
                s.X += dx;
                s.Y += dy;
            }

            UpdatePropertiesPanel();
            UpdateExportButton();
            ShapeObjectLayer.InvalidateVisual();
            CommitState();
        }
    }
}
