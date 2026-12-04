using Avalonia;
using Avalonia.Controls;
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

    /// <summary>The two slot texts for an action in the active device set (a third+ binding shows as "(+n)").</summary>
    public static (string, string) Slots(BindingConfig b, string action)
    {
        var l = b.SetBindingsFor(action).Select(x => b.Describe(x) + (x.Invert && AxisAction.All.Contains(x.Action) ? " (inv)" : "")).ToList();
        return (l.Count > 0 ? l[0] : "", l.Count > 1 ? l[1] + (l.Count > 2 ? $" (+{l.Count - 2})" : "") : "");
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
        foreach (var (action, controls) in mapping.ControlsPerAction)
        {
            if (action.Category == null || action.Category == hidden) continue;
            string id = action.Name.String;
            var (s1, s2) = Slots(b, GameAction.Prefix + id);
            string cat = Text(action.Category.DisplayName.EvaluateText(), action.Category.ToString() ?? "?");
            string k1 = controls.Count > 0 ? KeyText(controls[0]) : "", k2 = controls.Count > 1 ? KeyText(controls[1]) : "";
            game.Add((config.OrderedControlCategories.IndexOf(action.Category), cat,
                new Row(cat, Text(action.DisplayName.EvaluateText(), id), id, GameAction.Prefix + id, false, k1, k2, s1, s2)));
        }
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

    private sealed class Slot
    {
        public required ControllerSettingsScreen.Row Row;
        public required int Index;
        public required Button Button;
        public required TextBlock Label;
        public Slot? Other;
        public RowEntry Entry = null!;
    }

    private sealed class RowEntry { public required Grid Grid; public string Search = ""; }

    public ControllerSettingsView()
    {
        if (DataContext is ControllerSettingsViewModel vm) Content = Build(vm);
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

        Slot SlotCell(ControllerSettingsScreen.Row r, int index, string s, int col)
        {
            var label = T(s, 18, _accent);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var button = new Button
            {
                Content = label, Background = _cell, Margin = new Thickness(4, 0), Padding = new Thickness(6, 4),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
                MinHeight = 32,
            };
            Grid.SetColumn(button, col);
            var slot = new Slot { Row = r, Index = index, Button = button, Label = label };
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
                var s1 = SlotCell(r, 0, r.Slot1, 3);
                var s2 = SlotCell(r, 1, r.Slot2, 4);
                s1.Other = s2; s2.Other = s1;
                g.Children.Add(s1.Button);
                g.Children.Add(s2.Button);
                g.Children.Add(Cell(r.Id, 5, _muted, false));
                list.Children.Add(g);
                var entry = new RowEntry { Grid = g };
                s1.Entry = s2.Entry = entry;
                SetSearch(s1);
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
        slot.Button.Background = _listenCell;
        slot.Label.Text = r.IsAxis ? $"Move an axis toward {Direction(r.Action)}..." : "Press a button...";
        Status(r.IsAxis
                ? $"{r.Name}, Controller {slot.Index + 1}: move the axis you want toward {Direction(r.Action)} (pushing the other way inverts it)."
                : $"{r.Name}, Controller {slot.Index + 1}: press the button you want.", _accent);
        Controls.StartCapture(r.IsAxis, result => Dispatcher.UIThread.Post(() => Hooks.SettingsPage.Run(() => Captured(slot, result))));
    }

    private void Captured(Slot slot, CaptureResult result)
    {
        // A press that raced the page closing (or a click on another slot) is dropped, not saved.
        if (VisualRoot == null || _listening != slot) return;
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

    /// <summary>File work off the UI thread; the row is redrawn from the reloaded bindings.</summary>
    private void Save(Slot slot, Binding? binding)
    {
        var r = slot.Row;
        // One save per row at a time: slot indexes shift when a slot is cleared.
        slot.Button.IsEnabled = slot.Other!.Button.IsEnabled = false;
        Task.Run(() =>
        {
            string? err;
            try { err = Controls.SetSlot(r.Action, slot.Index, binding); }
            catch (Exception ex) { err = ex.Message; }
            var b = Controls.Bindings;
            var others = binding == null || err != null ? new List<string>()
                : b.ActionsUsing(InputDevices.Current, binding, r.Action).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Dispatcher.UIThread.Post(() => Hooks.SettingsPage.Run(() =>
            {
                slot.Button.IsEnabled = slot.Other!.Button.IsEnabled = true;
                Refresh(slot, b);
                if (err != null) Status($"Not saved: {err}", _warn);
                else if (binding == null) Status($"{r.Name}: Controller {slot.Index + 1} cleared.", _good);
                else if (others.Count > 0) Status($"Saved {r.Name} = {b.Describe(binding)}. Note: that input is also bound to {string.Join(", ", others)}.", _warn);
                else Status($"Saved {r.Name} = {b.Describe(binding)}.", _good);
            }));
        });
    }

    private void Refresh(Slot slot, BindingConfig b)
    {
        var (s1, s2) = ControllerSettingsScreen.Slots(b, slot.Row.Action);
        var first = slot.Index == 0 ? slot : slot.Other!;
        var second = first.Other!;
        if (_listening != first) first.Label.Text = s1;
        if (_listening != second) second.Label.Text = s2;
        SetSearch(first);
    }

    private static void SetSearch(Slot s)
    {
        var r = s.Row;
        string a = s.Index == 0 ? s.Label.Text ?? "" : s.Other!.Label.Text ?? "";
        string c = s.Index == 0 ? s.Other!.Label.Text ?? "" : s.Label.Text ?? "";
        s.Entry.Search = $"{r.Category} {r.Name} {r.Id} {r.Key1} {r.Key2} {a} {c}";
    }
}