using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Windows.Controls;
using System.Windows.Input;

namespace PlotterTool
{
    public partial class MainWindow
    {
        public sealed class HintItem
        {
            public string Key { get; init; } = "";
            public string Label { get; init; } = "";
            public bool IsModifier { get; init; }
            public bool IsActive { get; init; }
        }

        private sealed record HotKey(
            string Display,
            ModifierKeys Mods,
            Key[] Keys,
            string Label,
            Action<KeyEventArgs> Run,
            bool EditorOnly = false,
            Func<bool>? CanRun = null);

        private static readonly (ModifierKeys Mod, string Name)[] ModOrder =
        {
            (ModifierKeys.Control, "CTRL"),
            (ModifierKeys.Shift,   "SHIFT"),
            (ModifierKeys.Alt,     "ALT"),
        };

        private static readonly Dictionary<ModifierKeys, string> ModifierTitles = new()
        {
            [ModifierKeys.Control] = "Actions",
            [ModifierKeys.Shift] = "Modify",
            [ModifierKeys.Alt] = "Alt",
        };

        private readonly ObservableCollection<HintItem> Hints = new();
        private List<HotKey> hotKeys = null!;
        private (ModifierKeys, bool, bool) lastHintState;

        private void InitHotKeys()
        {
            const ModifierKeys C = ModifierKeys.Control, S = ModifierKeys.Shift, N = ModifierKeys.None;
            var arrows = new[] { Key.Left, Key.Right, Key.Up, Key.Down };

            hotKeys = new List<HotKey>
            {
                new("Z",   C,     new[]{Key.Z}, "Undo",          e => Undo()),
                new("Y",   C,     new[]{Key.Y}, "Redo",          e => Redo()),
                new("Z",   C | S, new[]{Key.Z}, "Redo",          e => Redo()),
                new("0",   C,     new[]{Key.D0, Key.NumPad0}, "Center view", e => CenterView()),
                new("S",   C,     new[]{Key.S}, "Save",          e => SaveProject(this, e)),
                new("O",   C,     new[]{Key.O}, "Open",          e => LoadProject(this, e)),

                new("A",   C,     new[]{Key.A}, "Select all",    e => SelectMany(ShapeObjects.ToList()),
                    EditorOnly: true, CanRun: () => !InteractionActive),
                new("D",   C,     new[]{Key.D}, "Duplicate",     e => CopySelected(this, e),
                    EditorOnly: true),
                new("H",   C | S, new[]{Key.H}, "Flip H",        e => { FlipSelected(horizontal: true);  CommitState(); },
                    EditorOnly: true),
                new("V",   C | S, new[]{Key.V}, "Flip V",        e => { FlipSelected(horizontal: false); CommitState(); },
                    EditorOnly: true),

                new("DEL", N, new[]{Key.Delete, Key.Back}, "Delete", e => DeleteSelected(this, e),
                    EditorOnly: true, CanRun: () => !InteractionActive && selectedSet.Count > 0),
                new("ESC", N, new[]{Key.Escape}, "Deselect", e => Select(null),
                    EditorOnly: true, CanRun: () => !InteractionActive),

                new("← ↑ ↓ →", N, arrows, "Nudge",       e => Nudge(e.Key, 1f),
                    EditorOnly: true, CanRun: NudgeAllowed),
                new("← ↑ ↓ →", S, arrows, "Nudge ×10",   e => Nudge(e.Key, 10f),
                    EditorOnly: true, CanRun: NudgeAllowed),
                new("← ↑ ↓ →", C, arrows, "Nudge fine",  e => Nudge(e.Key, 0.1f),
                    EditorOnly: true, CanRun: NudgeAllowed),
            };

            HintBar.ItemsSource = Hints;

            PreviewKeyDown += (_, _) => RefreshHints();
            PreviewKeyUp += (_, _) => RefreshHints();
            Activated += (_, _) => RefreshHints();
            Deactivated += (_, _) => RefreshHints();
            RefreshHints();
        }

        private bool NudgeAllowed() => !InteractionActive && selectedSet.Count > 0;

        private void Nudge(Key key, float step)
        {
            float dx = key == Key.Left ? -step : key == Key.Right ? step : 0f;
            float dy = key == Key.Up ? -step : key == Key.Down ? step : 0f;
            NudgeSelected(dx, dy);
        }

        private static ModifierKeys HeldMods =>
            Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt);

        private void RefreshHints()
        {
            bool editor = mode == "editor";
            bool typing = Keyboard.FocusedElement is TextBox;
            var held = HeldMods;

            var state = (held, editor, typing);
            if (state == lastHintState && Hints.Count > 0) return; 
            lastHintState = state;

            Hints.Clear();
            if (typing) return;

            var available = hotKeys.Where(h => !h.EditorOnly || editor).ToList();

            foreach (var (mod, name) in ModOrder.Where(m => held.HasFlag(m.Mod)))
                Hints.Add(new HintItem { Key = name, IsModifier = true, IsActive = true });

            foreach (var (mod, name) in ModOrder.Where(m => !held.HasFlag(m.Mod)))
            {
                if (!available.Any(h => h.Mods == (held | mod))) continue;
                Hints.Add(new HintItem
                {
                    Key = name,
                    Label = held == ModifierKeys.None ? ModifierTitles[mod] : "+ more",
                    IsModifier = true
                });
            }

            foreach (var g in available.Where(h => h.Mods == held).GroupBy(h => h.Label))
                Hints.Add(new HintItem
                {
                    Key = string.Join("/", g.Select(h => h.Display).Distinct()),
                    Label = g.Key
                });
        }

    }
}
