using System.Collections.ObjectModel;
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

        static readonly (ModifierKeys Mod, string Name)[] ModOrder =
        [
            (ModifierKeys.Control, "CTRL"),
            (ModifierKeys.Shift,   "SHIFT"),
            (ModifierKeys.Alt,     "ALT"),
        ];

        static readonly Dictionary<ModifierKeys, string> ModifierTitles = new()
        {
            [ModifierKeys.Control] = "Actions",
            [ModifierKeys.Shift] = "Modify",
            [ModifierKeys.Alt] = "Alt",
        };

        readonly ObservableCollection<HintItem> Hints = [];
        List<HotKey> hotKeys = null!;
        (ModifierKeys, bool, bool) lastHintState;

        void InitHotKeys()
        {
            const ModifierKeys C = ModifierKeys.Control, S = ModifierKeys.Shift, N = ModifierKeys.None;
            var arrows = new[] { Key.Left, Key.Right, Key.Up, Key.Down };

            hotKeys =
            [
                new("Z",   C,     [Key.Z], "Undo",          e => Undo()),
                new("Y",   C,     [Key.Y], "Redo",          e => Redo()),
                new("Z",   C | S, [Key.Z], "Redo",          e => Redo()),
                new("0",   C,     [Key.D0, Key.NumPad0], "Center view", e => CenterView()),
                new("S",   C,     [Key.S], "Save",          e => SaveProject(this, e)),
                new("O",   C,     [Key.O], "Open",          e => LoadProject(this, e)),

                // Mode toggle
                new("Tab", N,     [Key.Tab], "Toggle Editor/G-code", e => ToggleMode(),
                    EditorOnly: false),
                new("F",   C,     [Key.F], "Fit selection / Center view", e => { if (selectedSet.Count > 0) FitSelection(); else CenterView(); },
                    EditorOnly: true),

                new("A",   C,     [Key.A], "Select all",    e => SelectMany([.. ShapeObjects]),
                    EditorOnly: true, CanRun: () => !InteractionActive),
                new("D",   C,     [Key.D], "Duplicate",     e => CopySelected(this, e),
                    EditorOnly: true),
                new("H",   C | S, [Key.H], "Flip H",        e => { FlipSelected(horizontal: true);  CommitState(); },
                    EditorOnly: true),
                new("V",   C | S, [Key.V], "Flip V",        e => { FlipSelected(horizontal: false); CommitState(); },
                    EditorOnly: true),

                new("DEL", N, [Key.Delete, Key.Back], "Delete", e => DeleteSelected(this, e),
                    EditorOnly: true, CanRun: () => !InteractionActive && selectedSet.Count > 0),
                new("ESC", N, [Key.Escape], "Deselect", e => Select(null),
                    EditorOnly: true, CanRun: () => !InteractionActive),

                // Alignment (Ctrl+Shift+Arrow)
                new("←",   C | S, [Key.Left],  "Align left",   e => { Align(ShapeAlignment.AlignMode.Left); CommitState(); },
                    EditorOnly: true, CanRun: () => selectedSet.Count >= 2),
                new("→",   C | S, [Key.Right], "Align right",  e => { Align(ShapeAlignment.AlignMode.Right); CommitState(); },
                    EditorOnly: true, CanRun: () => selectedSet.Count >= 2),
                new("↑",   C | S, [Key.Up],    "Align top",    e => { Align(ShapeAlignment.AlignMode.Top); CommitState(); },
                    EditorOnly: true, CanRun: () => selectedSet.Count >= 2),
                new("↓",   C | S, [Key.Down],  "Align bottom", e => { Align(ShapeAlignment.AlignMode.Bottom); CommitState(); },
                    EditorOnly: true, CanRun: () => selectedSet.Count >= 2),

                // Order (Ctrl+[ / Ctrl+] and Ctrl+Shift+[ / Ctrl+Shift+])
                new("[",   C,     [Key.OemOpenBrackets], "Send backward",  e => { Order(ShapeAlignment.OrderMode.SendBackward); CommitState(); },
                    EditorOnly: true, CanRun: () => selectedSet.Count > 0),
                new("]",   C,     [Key.OemCloseBrackets], "Bring forward",  e => { Order(ShapeAlignment.OrderMode.BringForward); CommitState(); },
                    EditorOnly: true, CanRun: () => selectedSet.Count > 0),
                new("[",   C | S, [Key.OemOpenBrackets], "Send to back",   e => { Order(ShapeAlignment.OrderMode.SendToBack); CommitState(); },
                    EditorOnly: true, CanRun: () => selectedSet.Count > 0),
                new("]",   C | S, [Key.OemCloseBrackets], "Bring to front", e => { Order(ShapeAlignment.OrderMode.BringToFront); CommitState(); },
                    EditorOnly: true, CanRun: () => selectedSet.Count > 0),

                // Match Size
                new("W",   C | S, [Key.W], "Match width",  e => { MatchSize(ShapeAlignment.MatchSizeMode.Width); CommitState(); },
                    EditorOnly: true, CanRun: () => selectedSet.Count >= 2),
                new("H",   C | S, [Key.H], "Match height", e => { MatchSize(ShapeAlignment.MatchSizeMode.Height); CommitState(); },
                    EditorOnly: true, CanRun: () => selectedSet.Count >= 2),
                new("B",   C | S, [Key.B], "Match both",   e => { MatchSize(ShapeAlignment.MatchSizeMode.Both); CommitState(); },
                    EditorOnly: true, CanRun: () => selectedSet.Count >= 2),

                new("← ↑ ↓ →", N, arrows, "Nudge",       e => Nudge(e.Key, 1f),
                    EditorOnly: true, CanRun: NudgeAllowed),
                new("← ↑ ↓ →", S, arrows, "Nudge ×10",   e => Nudge(e.Key, 10f),
                    EditorOnly: true, CanRun: NudgeAllowed),
                new("← ↑ ↓ →", C, arrows, "Nudge fine",  e => Nudge(e.Key, 0.1f),
                    EditorOnly: true, CanRun: NudgeAllowed),
            ];

            HintBar.ItemsSource = Hints;

            PreviewKeyDown += (_, _) => RefreshHints();
            PreviewKeyUp += (_, _) => RefreshHints();
            Activated += (_, _) => RefreshHints();
            Deactivated += (_, _) => RefreshHints();
            RefreshHints();
        }

        bool NudgeAllowed() => !InteractionActive && selectedSet.Count > 0;

        void Nudge(Key key, float step)
        {
            var dx = key == Key.Left ? -step : key == Key.Right ? step : 0f;
            var dy = key == Key.Up ? -step : key == Key.Down ? step : 0f;
            NudgeSelected(dx, dy);
        }

        static ModifierKeys HeldMods =>
            Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt);

        void RefreshHints()
        {
            var editor = mode == "editor";
            var typing = Keyboard.FocusedElement is TextBox;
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