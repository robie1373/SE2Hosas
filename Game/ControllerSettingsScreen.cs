using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Keen.Game2.Client.UI.Library;
using Keen.VRage.Core;
using Keen.VRage.Input;
using Keen.VRage.Input.Definitions;
using Keen.VRage.Library.Definitions;
using Keen.VRage.Library.Utils;
using Keen.VRage.UI.Screens;
using SE2Core;
using SE2Hosas.Input;

namespace SE2Hosas.Game;

/// <summary>
/// The in-game controller settings page (TODO "In-game controller settings page"): a full-screen
/// page opened the game's own way (SharedUIComponent.CreateScreen, as the game opens Save As /
/// Load), so the game blocks gameplay input and shows the cursor while it's open, and Escape closes
/// it. The game's controls by category with their two keys (from the game, read-only) and the
/// active device set's two controller slots (editable: click, then press), plus a search box.
/// Opened with OpenControllerSettings (Numpad8 unless a binding says otherwise); a pause-menu button
/// comes later.
/// </summary>
internal static class ControllerSettingsScreen
{
    private static volatile SharedUIComponent? _ui;
    private static IObservableDisposable? _open;   // UI thread only
    private static bool _subscribed;
    private static int _loggedUnpressable;

    /// <summary>Postfix on SharedUIComponent.ConfigureSession: runs when a world's session is set up.</summary>
    public static void Captured(object __instance)
    {
        _ui = (SharedUIComponent)__instance;
        if (_subscribed) return;
        _subscribed = true;
        Controls.OpenControllerSettingsRequested += Toggle;
        Log.Write($"Game UI found: {ButtonAction.OpenControllerSettings} opens the controller settings page.");
    }

    /// <summary>
    /// Any thread: open the page (closing is Escape; the button doesn't close it, so typing an 8 into
    /// the search box can't). The rows are read from the game on the engine thread (its input
    /// processor isn't thread-safe); only the finished list goes to the UI thread.
    /// </summary>
    private static void Toggle()
    {
        if (Controls.SettingsPageOpen) return;
        var bindings = Controls.Bindings;
        Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() => Hooks.SettingsPage.Run(() =>
        {
            var rows = BuildRows(bindings);
            Dispatcher.UIThread.Post(() => Hooks.SettingsPage.Run(() => Open(rows, bindings.Active?.Name ?? "(no device set)")));
        }));
    }

    private static void Open(List<Row> rows, string setName)
    {
        if (_open != null) return;
        var ui = _ui;
        if (ui == null) { Log.Write("Controller settings page: no game UI yet (load a world first)."); return; }
        var vm = new ControllerSettingsViewModel(rows, setName);
        var screen = ui.CreateScreen<ControllerSettingsView>(vm, showCursor: true);
        _open = screen;
        Controls.SettingsPageOpen = true;
        screen.OnDisposed += _ => Dispatcher.UIThread.Post(() =>
        {
            Controls.CancelCapture();
            if (ReferenceEquals(_open, screen)) _open = null;
            Controls.SettingsPageOpen = _open != null;
        });
        Log.Write($"Controller settings page opened ({vm.Rows.Count} rows).");
    }

    /// <summary>Action = what the bindings file says ("Pitch", "ToggleCA", "Game:ToggleLights"); Id = what the page shows.</summary>
    public sealed record Row(string Category, string Name, string Id, string Action, bool IsAxis, string Key1, string Key2, string Slot1, string Slot2);

    /// <summary>
    /// The text of one settings-page slot: the index-th binding of that kind. The last slot of a
    /// kind shows how many more there are ("(+n)"): Controller 2 for index 1, the single button slots.
    /// </summary>
    public static string SlotText(BindingConfig b, string action, SlotKind kind, int index)
    {
        var l = b.SetBindingsFor(action, kind).Select(x => b.Describe(x) + (kind == SlotKind.Axis && x.Invert ? " (inv)" : "")).ToList();
        if (index >= l.Count) return "";
        bool last = kind is SlotKind.ButtonPlus or SlotKind.ButtonMinus || index == 1;
        int more = l.Count - index - 1;
        return l[index] + (last && more > 0 ? $" (+{more})" : "");
    }

    public static (string, string) Slots(BindingConfig b, string action)
    {
        var kind = AxisAction.All.Contains(action) ? SlotKind.Axis : SlotKind.Any;
        return (SlotText(b, action, kind, 0), SlotText(b, action, kind, 1));
    }

    private static List<Row> BuildRows(BindingConfig b)
    {
        var rows = new List<Row>();
        const string Mine = "SE2Hosas";
        foreach (var a in AxisAction.All.Concat(ButtonAction.All))
        {
            var (s1, s2) = Slots(b, a);
            rows.Add(new Row(Mine, ActionLabels.For(a), a, a, AxisAction.All.Contains(a), "", "", s1, s2));
        }

        var p = GameInput.Processor();
        if (p == null) return rows;
        var mapping = p.Mapping;
        var config = Singleton<DefinitionManager>.Instance.GetConfiguration<ActionCategoryConfiguration>();
        var hidden = config.HiddenActionCategory;
        var game = new List<(int Order, string Category, Row Row)>();
        var unpressable = new List<string>();
        foreach (var (action, controls) in mapping.ControlsPerAction)
        {
            string id = action.Name.String;
            bool isHidden = action.Category != null && action.Category == hidden;
            bool offPage = action.Category == null || isHidden;
            // The game presses an action by its key, so one with no key can't be pressed from here,
            // and the game's Controls page can't give it one (it isn't listed there).
            if (offPage && controls.Count == 0) { unpressable.Add(id); continue; }
            var (s1, s2) = Slots(b, GameAction.Prefix + id);
            // Actions the game's own Controls page doesn't list but that can still be pressed: ones
            // pointing at a category the game doesn't define (ShootPrimary = fire weapons,
            // ToolPrimaryAction = drills/grinders/welders, both on the left mouse button), and ones in
            // its hidden category. Listed last.
            string cat = offPage ? "Other (not on the game's Controls page)"
                : Text(action.Category!.DisplayName.EvaluateText(), action.Category.ToString() ?? "?");
            string k1 = controls.Count > 0 ? KeyText(controls[0]) : "", k2 = controls.Count > 1 ? KeyText(controls[1]) : "";
            game.Add((offPage ? int.MaxValue : config.OrderedControlCategories.IndexOf(action.Category!), cat,
                new Row(cat, Text(action.DisplayName.EvaluateText(), id), id, GameAction.Prefix + id, false, k1, k2, s1, s2)));
        }
        if (unpressable.Count > 0 && _loggedUnpressable++ == 0)
            Log.Write($"Settings page: {unpressable.Count} game actions not listed (no key, not on the game's Controls page): {string.Join(", ", unpressable)}");
        rows.AddRange(game.OrderBy(g => g.Order).ThenBy(g => g.Row.Id, StringComparer.Ordinal).Select(g => g.Row));
        return rows;
    }

    private static string Text(string? s, string fallback) => string.IsNullOrWhiteSpace(s) ? fallback : s;

    /// <summary>The game draws keys as glyphs from its own font; show plain text where GuiString isn't.</summary>
    private static string KeyText(InputControl c)
    {
        string g = "";
        try { g = c.GuiString ?? ""; } catch { }
        if (g.Length > 0 && g.All(ch => ch >= ' ' && ch < 0x7F)) return g;
        try { return c.DebugString ?? g; } catch { return g; }
    }
}

/// <summary>Blocks gameplay input below it (AllowsInputBelowUI defaults to false); Escape closes.</summary>
internal sealed class ControllerSettingsViewModel : ScreenViewModel
{
    public IReadOnlyList<ControllerSettingsScreen.Row> Rows { get; }
    public string DeviceSetName { get; }

    public ControllerSettingsViewModel(IReadOnlyList<ControllerSettingsScreen.Row> rows, string deviceSetName)
    {
        Rows = rows;
        DeviceSetName = deviceSetName;
        KeepsOtherScreensVisible = false;
        InitializeInputContext();
    }
}


/// <summary>
/// Code-built (no XAML). Brushes and controls are created here, on the UI thread.
/// The two Controller columns are buttons: click one and the page listens for the next button press
/// (or, on an axis row, axis move) on a controller of the active device set, then saves it into
/// that slot (versioned, applied at once). Click again to cancel; right-click clears the slot.
/// </summary>
internal sealed class ControllerSettingsView : ScreenView
{
    private static readonly string[] Columns = { "3*", "2*", "2*", "3*", "3*", "2*" };

    private IBrush _text = null!, _muted = null!, _accent = null!, _cell = null!, _listenCell = null!, _good = null!, _warn = null!;
    private TextBlock _status = null!;
    private Slot? _listening;
    private int _captureSeq;   // which listen a result belongs to (a late result of a cancelled listen is dropped)
    // Saves run one at a time, in click order (UI thread assigns): slot indexes shift on a clear.
    private Task _saves = Task.CompletedTask;
    private void Queue(Action work) => _saves = _saves.ContinueWith(_ => work(), TaskScheduler.Default);

    private sealed class Slot
    {
        public required ControllerSettingsScreen.Row Row;
        public required int Index;
        public required SlotKind Kind;
        public required Button Button;
        public required TextBlock Label;
        public List<Slot> Siblings = new();   // every slot of this row, this one included
        public RowEntry Entry = null!;
        public SlotTuner? Tuner;   // axis rows only
    }

    private sealed class RowEntry { public required Control Grid; public string Search = ""; }

    private readonly List<SlotTuner> _tuners = new();
    private DispatcherTimer? _live;

    public ControllerSettingsView()
    {
        if (DataContext is ControllerSettingsViewModel vm) Content = Build(vm);
        // Live input -> output bars on the axis rows, 20 Hz while the page is open.
        _live = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _live.Tick += (_, _) => Hooks.SettingsPage.Run(() =>
        {
            var snap = InputDevices.Current;
            var cfg = Controls.Bindings;
            foreach (var t in _tuners) t.Live(snap, cfg);
        });
        _live.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _live?.Stop();
        _live = null;
        foreach (var t in _tuners) t.Flush();   // a slider moved just before Escape still gets saved
    }

    private Control Build(ControllerSettingsViewModel vm)
    {
        _text = new SolidColorBrush(Color.Parse("#DDE6EE"));
        _muted = new SolidColorBrush(Color.Parse("#8A9BAA"));
        _accent = new SolidColorBrush(Color.Parse("#F0A030"));
        _cell = new SolidColorBrush(Color.Parse("#14324A"));
        _listenCell = new SolidColorBrush(Color.Parse("#5A3A08"));
        _good = new SolidColorBrush(Color.Parse("#78D878"));
        _warn = new SolidColorBrush(Color.Parse("#F07060"));

        TextBlock T(string s, double size, IBrush brush) => new() { Text = s, FontSize = size, Foreground = brush, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

        Grid RowGrid() { var g = new Grid { Margin = new Thickness(0, 2) }; foreach (var c in Columns) g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Parse(c))); return g; }

        Control Cell(string s, int col, IBrush brush, bool box)
        {
            var tb = T(s, 18, brush);
            tb.HorizontalAlignment = box ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            Control c = box ? new Border { Background = _cell, CornerRadius = new CornerRadius(3), Margin = new Thickness(4, 0), Padding = new Thickness(6, 4), Child = tb } : tb;
            Grid.SetColumn(c, col);
            return c;
        }

        Slot SlotCell(ControllerSettingsScreen.Row r, SlotKind kind, int index, int col)
        {
            var label = T("", 18, _accent);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var button = new Button
            {
                Content = label, Background = _cell, Margin = new Thickness(4, 0), Padding = new Thickness(6, 4),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                MinHeight = 32,
            };
            Grid.SetColumn(button, col);
            var slot = new Slot { Row = r, Kind = kind, Index = index, Button = button, Label = label };
            label.Text = Text(slot, Controls.Bindings);
            button.Click += (_, _) => Hooks.SettingsPage.Run(() => Clicked(slot));
            button.AddHandler(Avalonia.Input.InputElement.PointerReleasedEvent, (object? _, Avalonia.Input.PointerReleasedEventArgs e) =>
            {
                if (e.InitialPressMouseButton != Avalonia.Input.MouseButton.Right) return;
                e.Handled = true;
                Hooks.SettingsPage.Run(() => Clear(slot));
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            return slot;
        }

        var list = new StackPanel();
        var header = RowGrid();
        string[] titles = { "Control", "Key 1 (game)", "Key 2 (game)", "Controller 1", "Controller 2", "Action id" };
        for (int i = 0; i < titles.Length; i++) header.Children.Add(Cell(titles[i], i, _muted, false));

        var groups = new List<(TextBlock Title, List<RowEntry> Rows)>();
        foreach (var cat in vm.Rows.GroupBy(r => r.Category))
        {
            var title = T(cat.Key, 26, _accent);
            title.Margin = new Thickness(0, 18, 0, 6);
            list.Children.Add(title);
            var rows = new List<RowEntry>();
            foreach (var r in cat)
            {
                var g = RowGrid();
                g.Children.Add(Cell(r.Name, 0, _text, false));
                g.Children.Add(Cell(r.Key1, 1, _text, true));
                g.Children.Add(Cell(r.Key2, 2, _text, true));
                var main = r.IsAxis ? SlotKind.Axis : SlotKind.Any;
                var s1 = SlotCell(r, main, 0, 3);
                var s2 = SlotCell(r, main, 1, 4);
                var slots = new List<Slot> { s1, s2 };
                g.Children.Add(s1.Button);
                g.Children.Add(s2.Button);
                g.Children.Add(Cell(r.Id, 5, _muted, false));
                Control rowControl = g;
                if (r.IsAxis)
                {
                    // Button pair: one button each way (e.g. a hat for strafing), full axis while held.
                    var buttons = RowGrid();
                    var bHint = T("Buttons (full axis while held)", 14, _muted);
                    Grid.SetColumnSpan(bHint, 3);
                    buttons.Children.Add(bHint);
                    var plus = SlotCell(r, SlotKind.ButtonPlus, 0, 3);
                    var minus = SlotCell(r, SlotKind.ButtonMinus, 0, 4);
                    buttons.Children.Add(plus.Button);
                    buttons.Children.Add(minus.Button);
                    slots.Add(plus); slots.Add(minus);

                    // Shaping under each axis slot: invert, lever, deadzone, expo, live bar.
                    var detail = RowGrid();
                    var hint = T("Axis shaping for each controller slot (explained at the top of the page).", 14, _muted);
                    Grid.SetColumnSpan(hint, 3);
                    detail.Children.Add(hint);
                    foreach (var (s, col) in new[] { (s1, 3), (s2, 4) })
                    {
                        s.Tuner = new SlotTuner(this, s);
                        Grid.SetColumn(s.Tuner.Panel, col);
                        detail.Children.Add(s.Tuner.Panel);
                        _tuners.Add(s.Tuner);
                    }
                    var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
                    stack.Children.Add(g);
                    stack.Children.Add(detail);
                    stack.Children.Add(buttons);
                    rowControl = stack;
                }
                list.Children.Add(rowControl);
                var entry = new RowEntry { Grid = rowControl };
                foreach (var s in slots) { s.Siblings = slots; s.Entry = entry; }
                SetSearch(s1);
                s1.Tuner?.Load(Controls.Bindings);
                s2.Tuner?.Load(Controls.Bindings);
                rows.Add(entry);
            }
            groups.Add((title, rows));
        }

        var search = new TextBox { Watermark = "Search controls", FontSize = 20, Margin = new Thickness(0, 12, 0, 8) };
        search.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBox.TextProperty) return;
            string q = (search.Text ?? "").Trim();
            foreach (var (titleBlock, rows) in groups)
            {
                bool any = false;
                foreach (var row in rows)
                {
                    bool show = q.Length == 0 || row.Search.Contains(q, StringComparison.OrdinalIgnoreCase);
                    row.Grid.IsVisible = show;
                    any |= show;
                }
                titleBlock.IsVisible = any;
            }
        };

        _status = T("", 18, _good);
        _status.Margin = new Thickness(0, 6, 0, 0);

        var top = new StackPanel();
        top.Children.Add(T("SE2Hosas controller settings", 36, _text));
        top.Children.Add(T($"Device set: {vm.DeviceSetName}", 22, _accent));
        top.Children.Add(T("Click a Controller slot, then press the button you want on your controllers (on axis rows, move the axis). " +
                           "Click it again to cancel; right-click a slot to clear it. Every change is saved at once and the old file is kept in history. " +
                           "Keyboard and mouse keys are changed on the game's own Settings > Controls page. Escape closes this page.", 16, _muted));
        top.Children.Add(T("Axis shaping: No centre (lever) is for a throttle lever or slider without a centre detent (back = 0, forward = full; " +
                           "unticked, centre = 0 and back = full reverse). Deadzone ignores small movements near rest; Expo softens the centre " +
                           "for fine control. Changes save a moment after you stop moving a slider.", 16, _muted));
        top.Children.Add(_status);
        top.Children.Add(search);
        top.Children.Add(header);
        DockPanel.SetDock(top, Dock.Top);

        var dock = new DockPanel();
        dock.Children.Add(top);
        dock.Children.Add(new ScrollViewer { Content = list, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });

        return new Border { Background = new SolidColorBrush(Color.Parse("#F00A1018")), Padding = new Thickness(60, 40), Child = dock };
    }

    private static string Direction(string action) => action switch
    {
        AxisAction.Forward => "forward", AxisAction.Right => "right", AxisAction.Up => "up",
        AxisAction.Pitch => "nose up", AxisAction.Yaw => "nose right", AxisAction.Roll => "right wing down",
        _ => "its positive direction",
    };

    private static string Opposite(string action) => action switch
    {
        AxisAction.Forward => "backward", AxisAction.Right => "left", AxisAction.Up => "down",
        AxisAction.Pitch => "nose down", AxisAction.Yaw => "nose left", AxisAction.Roll => "left wing down",
        _ => "its negative direction",
    };

    /// <summary>What a slot shows: its binding, with "+ forward:" / "- backward:" on button slots.</summary>
    private static string Text(Slot s, BindingConfig b)
    {
        string t = ControllerSettingsScreen.SlotText(b, s.Row.Action, s.Kind, s.Index);
        return s.Kind switch
        {
            SlotKind.ButtonPlus => $"+ {Direction(s.Row.Action)}: {(t.Length > 0 ? t : "-")}",
            SlotKind.ButtonMinus => $"- {Opposite(s.Row.Action)}: {(t.Length > 0 ? t : "-")}",
            _ => t,
        };
    }

    private static string SlotName(Slot s) => s.Kind switch
    {
        SlotKind.ButtonPlus => $"button {Direction(s.Row.Action)}",
        SlotKind.ButtonMinus => $"button {Opposite(s.Row.Action)}",
        _ => $"Controller {s.Index + 1}",
    };

    private void Status(string s, IBrush brush) { _status.Text = s; _status.Foreground = brush; }

    private void Clicked(Slot slot)
    {
        if (_listening == slot)
        {
            _listening = null;
            Controls.CancelCapture();
            slot.Button.Background = _cell;
            Refresh(slot, Controls.Bindings);
            Status("Cancelled.", _muted);
            return;
        }
        if (_listening is { } prev)
        {
            _listening = null;
            Controls.CancelCapture();
            prev.Button.Background = _cell;
            Refresh(prev, Controls.Bindings);
        }
        _listening = slot;
        var r = slot.Row;
        bool axis = slot.Kind == SlotKind.Axis;
        slot.Button.Background = _listenCell;
        slot.Label.Text = axis ? $"Move an axis toward {Direction(r.Action)}..." : "Press a button...";
        Status(axis
                ? $"{r.Name}, {SlotName(slot)}: move the axis you want toward {Direction(r.Action)} (pushing the other way saves it inverted)."
                : $"{r.Name}, {SlotName(slot)}: press the button you want.", _accent);
        int seq = ++_captureSeq;
        Controls.StartCapture(axis, result => Dispatcher.UIThread.Post(() => Hooks.SettingsPage.Run(() => Captured(slot, result, seq))));
    }

    private void Captured(Slot slot, CaptureResult result, int seq)
    {
        // A press that raced the page closing (or a click on another slot) is dropped, not saved.
        if (VisualRoot == null || _listening != slot || seq != _captureSeq) return;
        _listening = null;
        slot.Button.Background = _cell;
        if (result.Binding == null)
        {
            Refresh(slot, Controls.Bindings);
            Status(result.Message, _muted);
            return;
        }
        slot.Label.Text = "Saving...";
        Save(slot, result.Binding);
    }

    private void Clear(Slot slot)
    {
        if (_listening == slot) { _listening = null; Controls.CancelCapture(); slot.Button.Background = _cell; }
        slot.Label.Text = "Saving...";
        Save(slot, null);
    }

    private static void Enable(Slot slot, bool on) { foreach (var s in slot.Siblings) s.Button.IsEnabled = on; }

    /// <summary>File work off the UI thread; the row is redrawn from the reloaded bindings.</summary>
    private void Save(Slot slot, Binding? binding)
    {
        var r = slot.Row;
        // One save per row at a time: slot indexes shift when a slot is cleared.
        Enable(slot, false);
        Queue(() =>
        {
            string? err;
            try { err = Controls.SetSlot(r.Action, slot.Kind, slot.Index, binding); }
            catch (Exception ex) { err = ex.Message; }
            var b = Controls.Bindings;
            var others = binding == null || err != null ? new List<string>()
                : b.ActionsUsing(InputDevices.Current, binding, r.Action).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Dispatcher.UIThread.Post(() => Hooks.SettingsPage.Run(() =>
            {
                Enable(slot, true);
                Refresh(slot, b);
                if (err != null) Status($"Not saved: {err}", _warn);
                else if (binding == null) Status($"{r.Name}: {SlotName(slot)} cleared.", _good);
                else if (others.Count > 0) Status($"Saved {r.Name}, {SlotName(slot)} = {b.Describe(binding)}. Note: that input is also bound to {string.Join(", ", others)}.", _warn);
                else Status($"Saved {r.Name}, {SlotName(slot)} = {b.Describe(binding)}.", _good);
            }));
        });
    }

    private void Refresh(Slot slot, BindingConfig b, bool reloadTuners = true)
    {
        foreach (var s in slot.Siblings)
            if (_listening != s) s.Label.Text = Text(s, b);
        SetSearch(slot);
        if (!reloadTuners) return;
        foreach (var s in slot.Siblings) s.Tuner?.Load(b);
    }
    /// <summary>
    /// Invert / lever / deadzone / expo for one slot of an axis row, with a live bar (raw input in
    /// grey, shaped output in amber). Edits apply to the bar at once and are saved (versioned) 0.8 s
    /// after the last change, so dragging a slider makes one version, not hundreds.
    /// </summary>
    private sealed class SlotTuner
    {
        private readonly ControllerSettingsView _view;
        private readonly Slot _slot;
        public readonly StackPanel Panel;
        private readonly CheckBox _invert, _lever;
        private readonly Slider _dz, _expo;
        private readonly TextBlock _dzText, _expoText, _value;
        private readonly AxisBar _bar;
        private readonly DispatcherTimer _debounce;
        private Binding? _edit;      // the slot's binding with the unsaved edits
        private bool _loading, _dirty;

        public SlotTuner(ControllerSettingsView view, Slot slot)
        {
            _view = view; _slot = slot;
            TextBlock Small(string s) => new() { Text = s, FontSize = 14, Foreground = view._muted, VerticalAlignment = VerticalAlignment.Center };
            _bar = new AxisBar { Height = 14, Margin = new Thickness(0, 4, 0, 2) };
            _value = Small("");
            _invert = new CheckBox { Content = Small("Invert"), Margin = new Thickness(0, 0, 12, 0) };
            // A lever or slider with no centre: its whole travel becomes 0 to full (pulled back = 0)
            // instead of full reverse to full forward.
            _lever = new CheckBox { Content = Small("No centre (lever)") };
            _dz = new Slider { Minimum = 0, Maximum = 0.5, SmallChange = 0.01, LargeChange = 0.05, Width = double.NaN };
            _expo = new Slider { Minimum = 0, Maximum = 1, SmallChange = 0.05, LargeChange = 0.1, Width = double.NaN };
            _dzText = Small(""); _expoText = Small("");

            Grid Line(string label, Slider s, TextBlock v)
            {
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("70,*,44") };
                var l = Small(label);
                Grid.SetColumn(s, 1); Grid.SetColumn(v, 2);
                g.Children.Add(l); g.Children.Add(s); g.Children.Add(v);
                return g;
            }
            var checks = new StackPanel { Orientation = Orientation.Horizontal };
            checks.Children.Add(_invert); checks.Children.Add(_lever);

            Panel = new StackPanel { Margin = new Thickness(8, 0, 8, 0) };
            Panel.Children.Add(_bar);
            Panel.Children.Add(_value);
            Panel.Children.Add(checks);
            Panel.Children.Add(Line("Deadzone", _dz, _dzText));
            Panel.Children.Add(Line("Expo", _expo, _expoText));

            _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            _debounce.Tick += (_, _) => Hooks.SettingsPage.Run(() => { _debounce.Stop(); Flush(); });

            _invert.PropertyChanged += (_, e) => { if (e.Property == ToggleButton.IsCheckedProperty) Changed(); };
            _lever.PropertyChanged += (_, e) => { if (e.Property == ToggleButton.IsCheckedProperty) Changed(); };
            _dz.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) Changed(); };
            _expo.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) Changed(); };
        }

        /// <summary>Show the slot's current binding (empty slot: hidden). Unsaved edits are dropped.</summary>
        public void Load(BindingConfig cfg)
        {
            var now = cfg.SetBindingsFor(_slot.Row.Action, SlotKind.Axis).ElementAtOrDefault(_slot.Index);
            // The other slot of this row changed while this one has unsaved edits for the same
            // input: keep them (the debounce still saves them).
            if (_dirty && _edit != null && now != null && now.Device == _edit.Device && now.Input == _edit.Input && now.DeviceIndex == _edit.DeviceIndex) return;
            _debounce.Stop();
            _dirty = false;
            _edit = now?.Copy();
            Panel.IsVisible = _edit != null;
            if (_edit == null) return;
            _loading = true;
            _invert.IsChecked = _edit.Invert;
            _lever.IsChecked = _edit.Range.Equals("Unit", StringComparison.OrdinalIgnoreCase);
            _dz.Value = Math.Clamp(_edit.Deadzone, 0, 0.5);
            _expo.Value = Math.Clamp(_edit.Expo, 0, 1);
            _loading = false;
            Texts();
        }

        private void Texts()
        {
            _dzText.Text = $"{_dz.Value:0.00}";
            _expoText.Text = $"{_expo.Value:0.00}";
        }

        private void Changed()
        {
            if (_loading || _edit == null) return;
            _edit.Invert = _invert.IsChecked == true;
            _edit.Range = _lever.IsChecked == true ? "Unit" : "Full";
            _edit.Deadzone = (float)Math.Round(_dz.Value, 2);
            _edit.Expo = (float)Math.Round(_expo.Value, 2);
            Texts();
            _dirty = true;
            _debounce.Stop();
            _debounce.Start();
        }

        /// <summary>Save pending edits now (debounce fired, or the page is closing).</summary>
        public void Flush()
        {
            _debounce.Stop();
            if (!_dirty || _edit == null) return;
            _dirty = false;
            var e = _edit.Copy();
            var r = _slot.Row;
            int index = _slot.Index;
            _view.Queue(() =>
            {
                string? err;
                try { err = Controls.SetSlotTuning(r.Action, index, e, e.Invert, e.Deadzone, e.Expo, e.Range == "Unit"); }
                catch (Exception ex) { err = ex.Message; }
                Dispatcher.UIThread.Post(() => Hooks.SettingsPage.Run(() =>
                {
                    if (_view.VisualRoot == null) return;
                    _view.Refresh(_slot, Controls.Bindings, reloadTuners: false);   // "(inv)" in the slot label
                    if (err != null) _view.Status($"Not saved: {err}", _view._warn);
                    else _view.Status($"Saved {r.Name}, Controller {index + 1}: deadzone {e.Deadzone:0.00}, expo {e.Expo:0.00}" +
                                      $"{(e.Invert ? ", inverted" : "")}{(e.Range == "Unit" ? ", lever" : "")}.", _view._good);
                }));
            });
        }

        public void Live(InputSnapshot snap, BindingConfig cfg)
        {
            if (_edit == null || !Panel.IsVisible || !_view.IsEffectivelyVisible) return;
            var dev = cfg.FindDevice(snap, _edit);
            if (dev == null || !dev.TryGet(_edit.Input, out float raw)) { _value.Text = "not connected"; _bar.Set(0, 0, false); return; }
            float shaped = BindingConfig.Shape(_edit, raw);
            _value.Text = $"in {raw:+0.00;-0.00;0.00}  ->  out {shaped:+0.00;-0.00;0.00}";
            _bar.Set(raw, shaped, true);
        }
    }

    /// <summary>A -1..+1 bar: centre line, raw input as a thin grey marker, shaped output as an amber fill.</summary>
    private sealed class AxisBar : Control
    {
        private float _raw, _out;
        private bool _on;
        private IBrush? _bg, _fill, _rawBrush, _mid;   // made in Render, on the UI thread

        public void Set(float raw, float shaped, bool on)
        {
            if (raw == _raw && shaped == _out && on == _on) return;
            _raw = raw; _out = shaped; _on = on;
            InvalidateVisual();
        }

        public override void Render(DrawingContext ctx)
        {
            _bg ??= new SolidColorBrush(Color.Parse("#14324A"));
            _fill ??= new SolidColorBrush(Color.Parse("#F0A030"));
            _rawBrush ??= new SolidColorBrush(Color.Parse("#B0C0CC"));
            _mid ??= new SolidColorBrush(Color.Parse("#506070"));
            double w = Bounds.Width, h = Bounds.Height, c = w / 2;
            ctx.DrawRectangle(_bg, null, new Rect(0, 0, w, h), 2, 2);
            if (_on)
            {
                double o = Math.Clamp(_out, -1, 1) * c;
                ctx.DrawRectangle(_fill, null, new Rect(Math.Min(c, c + o), 2, Math.Abs(o), h - 4));
                double r = c + Math.Clamp(_raw, -1, 1) * c;
                ctx.DrawRectangle(_rawBrush, null, new Rect(r - 1, 0, 2, h));
            }
            ctx.DrawRectangle(_mid, null, new Rect(c - 0.5, 0, 1, h));
        }
    }

    private static void SetSearch(Slot s)
    {
        var r = s.Row;
        s.Entry.Search = $"{r.Category} {r.Name} {r.Id} {r.Key1} {r.Key2} " + string.Join(" ", s.Siblings.Select(x => x.Label.Text ?? ""));
    }
}