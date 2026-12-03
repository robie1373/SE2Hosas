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
/// TEST of the in-game controller settings page (TODO "In-game controller settings page"): a
/// full-screen page opened the game's own way (SharedUIComponent.CreateScreen, as the game opens
/// Save As / Load), so the game blocks gameplay input and shows the cursor while it's open, and
/// Escape closes it. Read-only for now: the game's controls by category with their two keys (from
/// the game) and the active device set's two controller slots (from our files), plus a search box.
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
            if (ReferenceEquals(_open, screen)) _open = null;
            Controls.SettingsPageOpen = _open != null;
        });
        Log.Write($"Controller settings page opened ({vm.Rows.Count} rows).");
    }

    public sealed record Row(string Category, string Name, string Id, string Key1, string Key2, string Slot1, string Slot2);

    private static List<Row> BuildRows(BindingConfig b)
    {
        var rows = new List<Row>();
        (string, string) Slots(string action)
        {
            var l = b.SetBindingsFor(action).Select(b.Describe).ToList();
            return (l.Count > 0 ? l[0] : "", l.Count > 1 ? l[1] + (l.Count > 2 ? $" (+{l.Count - 2})" : "") : "");
        }

        const string Mine = "SE2Hosas";
        foreach (var a in AxisAction.All.Concat(ButtonAction.All))
        {
            var (s1, s2) = Slots(a);
            rows.Add(new Row(Mine, a, a, "", "", s1, s2));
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
            var (s1, s2) = Slots(GameAction.Prefix + id);
            string cat = Text(action.Category.DisplayName.EvaluateText(), action.Category.ToString() ?? "?");
            string k1 = controls.Count > 0 ? KeyText(controls[0]) : "", k2 = controls.Count > 1 ? KeyText(controls[1]) : "";
            game.Add((config.OrderedControlCategories.IndexOf(action.Category), cat,
                new Row(cat, Text(action.DisplayName.EvaluateText(), id), id, k1, k2, s1, s2)));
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

/// <summary>Code-built (no XAML). Brushes and controls are created here, on the UI thread.</summary>
internal sealed class ControllerSettingsView : ScreenView
{
    private static readonly string[] Columns = { "3*", "2*", "2*", "3*", "3*", "2*" };

    public ControllerSettingsView()
    {
        if (DataContext is ControllerSettingsViewModel vm) Content = Build(vm);
    }

    private static Control Build(ControllerSettingsViewModel vm)
    {
        var text = new SolidColorBrush(Color.Parse("#DDE6EE"));
        var muted = new SolidColorBrush(Color.Parse("#8A9BAA"));
        var accent = new SolidColorBrush(Color.Parse("#F0A030"));
        var cell = new SolidColorBrush(Color.Parse("#14324A"));

        TextBlock T(string s, double size, IBrush brush) => new() { Text = s, FontSize = size, Foreground = brush, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };

        Grid RowGrid() { var g = new Grid { Margin = new Thickness(0, 2) }; foreach (var c in Columns) g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Parse(c))); return g; }

        Control Cell(string s, int col, IBrush brush, bool box)
        {
            var tb = T(s, 18, brush);
            tb.HorizontalAlignment = box ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            Control c = box ? new Border { Background = cell, CornerRadius = new CornerRadius(3), Margin = new Thickness(4, 0), Padding = new Thickness(6, 4), Child = tb } : tb;
            Grid.SetColumn(c, col);
            return c;
        }

        var list = new StackPanel();
        var header = RowGrid();
        string[] titles = { "Control", "Key 1 (game)", "Key 2 (game)", "Controller 1", "Controller 2", "Action id" };
        for (int i = 0; i < titles.Length; i++) header.Children.Add(Cell(titles[i], i, muted, false));

        var groups = new List<(TextBlock Title, List<(Grid Row, string Search)> Rows)>();
        foreach (var cat in vm.Rows.GroupBy(r => r.Category))
        {
            var title = T(cat.Key, 26, accent);
            title.Margin = new Thickness(0, 18, 0, 6);
            list.Children.Add(title);
            var rows = new List<(Grid, string)>();
            foreach (var r in cat)
            {
                var g = RowGrid();
                g.Children.Add(Cell(r.Name, 0, text, false));
                g.Children.Add(Cell(r.Key1, 1, text, true));
                g.Children.Add(Cell(r.Key2, 2, text, true));
                g.Children.Add(Cell(r.Slot1, 3, accent, true));
                g.Children.Add(Cell(r.Slot2, 4, accent, true));
                g.Children.Add(Cell(r.Id, 5, muted, false));
                list.Children.Add(g);
                rows.Add((g, $"{r.Category} {r.Name} {r.Id} {r.Key1} {r.Key2} {r.Slot1} {r.Slot2}"));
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
                foreach (var (g, s) in rows)
                {
                    bool show = q.Length == 0 || s.Contains(q, StringComparison.OrdinalIgnoreCase);
                    g.IsVisible = show;
                    any |= show;
                }
                titleBlock.IsVisible = any;
            }
        };

        var top = new StackPanel();
        top.Children.Add(T("SE2Hosas controller settings (test, read-only)", 36, text));
        top.Children.Add(T($"Device set: {vm.DeviceSetName}", 22, accent));
        top.Children.Add(T("Controller bindings only. Keyboard and mouse keys are changed on the game's own Settings > Controls page. " +
                           "Escape closes this page.", 16, muted));
        top.Children.Add(search);
        top.Children.Add(header);
        DockPanel.SetDock(top, Dock.Top);

        var dock = new DockPanel();
        dock.Children.Add(top);
        dock.Children.Add(new ScrollViewer { Content = list, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });

        return new Border { Background = new SolidColorBrush(Color.Parse("#F00A1018")), Padding = new Thickness(60, 40), Child = dock };
    }
}
