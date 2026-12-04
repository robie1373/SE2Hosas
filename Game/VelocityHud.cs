using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using SE2Core;

namespace SE2Hosas.Game;

/// <summary>
/// Velocity HUD (TODO priority 2): while the plugin flies, a small 3D axis gizmo on the game's overlay
/// layer, like the axes widget of a 3D modelling program. The ship's own axes (forward blue, right red,
/// up green) seen from behind and above; the velocity drawn as an amber arrow inside them, with its
/// shadow on the forward/right plane so its height reads. Each axis tip shows its signed component.
/// In gravity a faint "g" arrow shows which way is down, plus the climb rate.
/// Arrow length is speed / (speed + 20 m/s): half way out = 20 m/s (the game's no-crash-damage speed),
/// and the inner ring on the floor marks that.
/// Reads Controls.Ship (10x a second from the flight hook); everything here runs on the Avalonia UI
/// thread (a DispatcherTimer), controls and brushes are created there.
/// Reference frame for now: world space, which is also the planet's (planets don't move).
/// </summary>
internal static class VelocityHud
{
    private static DispatcherTimer? _timer;
    private static VelocityGizmo? _gizmo;
    private static OverlayLayer? _layer;
    private static int _started;

    /// <summary>
    /// Called at 1 Hz from Hooks.Tick. Never touch Dispatcher.UIThread before the game's main window
    /// exists: the first access creates the UI dispatcher, and before Avalonia has started that is a
    /// dead null dispatcher, so the game's whole UI never runs (black screen at the main menu,
    /// 2026-12-03). Reading Application.Current / MainWindow is plain property access and safe.
    /// </summary>
    public static void TryStart()
    {
        if (_started != 0) return;
        var window = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (window == null) return;
        if (Interlocked.Exchange(ref _started, 1) != 0) return;
        Dispatcher.UIThread.Post(() =>
        {
            // 30 Hz redraw; the telemetry arrives at 10 Hz and the gizmo eases between samples.
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            _timer.Tick += (_, _) => Hooks.Hud.Run(Update);
            _timer.Start();
            Log.Write("Velocity HUD timer started.");
        });
    }

    private static void Update()
    {
        var ship = Controls.Ship;
        bool show = Controls.Tuning.VelocityHud && ship.Piloting && Controls.Active && !Controls.GameMenuOpen && !Controls.SettingsPageOpen;
        if (!show) { if (_gizmo != null) _gizmo.IsVisible = false; return; }
        if (!Attach()) return;

        // Scale with the window (designed at 1080 p); right of the game's own right-hand HUD bracket.
        var size = _layer!.Bounds.Size;
        double s = Math.Max(0.5, size.Height / 1080.0);
        _gizmo!.Width = 270 * s;
        _gizmo.Height = 300 * s;
        Canvas.SetLeft(_gizmo, size.Width * 0.775);   // clear of the game's ALT box (ends ~0.76 of the width)
        Canvas.SetTop(_gizmo, size.Height * 0.33);
        _gizmo.Set(ship);
        _gizmo.IsVisible = true;
    }

    /// <summary>Puts the gizmo on the main window's overlay layer (once it exists).</summary>
    private static bool Attach()
    {
        if (_gizmo != null && _layer != null && _gizmo.Parent == _layer) return true;
        var window = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (window == null) return false;
        var layer = OverlayLayer.GetOverlayLayer(window);
        if (layer == null) return false;
        _gizmo ??= new VelocityGizmo { IsHitTestVisible = false, IsVisible = false };
        (_gizmo.Parent as Panel)?.Children.Remove(_gizmo);
        layer.Children.Add(_gizmo);
        _layer = layer;
        Log.Write("Velocity HUD attached.");
        return true;
    }
}

/// <summary>The drawing. Ship frame: x = right, y = up, z = forward.</summary>
internal sealed class VelocityGizmo : Control
{
    // Arrow length = speed / (speed + Ref): Ref m/s sits half way out (the inner floor ring).
    // Normal Ref = 20 m/s (the game's no-crash-damage speed). Zoomed in (every component under 5 m/s,
    // for fine positioning) Ref = 2 m/s; zooms back out once any component passes 6 m/s.
    private const float RefNormal = 20f, RefZoomed = 2f, ZoomIn = 5f, ZoomOut = 6f;
    private bool _zoomed;
    private float _ref = RefNormal;
    private const double Yaw = 35 * Math.PI / 180;  // camera behind-right of the ship...
    private const double Pitch = 22 * Math.PI / 180; // ...and above it

    // Shown values ease toward the targets (telemetry is 10 Hz, drawing 30 Hz).
    private float _vr, _vu, _vf, _tr, _tu, _tf;
    private float _dr, _du, _df;
    private float _speed, _climb = float.NaN;
    private bool _grav;

    private readonly IBrush _red = Brush("#E86A6A"), _green = Brush("#78D878"), _blue = Brush("#6AA6F0");
    private readonly IBrush _amber = Brush("#F0A030"), _text = Brush("#E6EEF4"), _dim = Brush("#9FB3C2");
    private readonly IBrush _bg = Brush("#70081018"), _floor = Brush("#40A0B8C8"), _gravity = Brush("#C0B48CF0");
    private readonly IPen _redPen, _greenPen, _bluePen, _negPen, _floorPen, _arrowPen, _shadowPen, _dropPen, _gravPen;
    private readonly Typeface _face = new(FontFamily.Default);

    public VelocityGizmo()
    {
        _redPen = new Pen(_red, 2); _greenPen = new Pen(_green, 2); _bluePen = new Pen(_blue, 2);
        _negPen = new Pen(Brush("#606E7C88"), 1.2, new DashStyle(new double[] { 3, 3 }, 0));
        _floorPen = new Pen(_floor, 1);
        _arrowPen = new Pen(_amber, 3.5, lineCap: PenLineCap.Round);
        _shadowPen = new Pen(Brush("#80F0A030"), 1.5);
        _dropPen = new Pen(Brush("#A0F0A030"), 1, new DashStyle(new double[] { 2, 3 }, 0));
        _gravPen = new Pen(_gravity, 2, lineCap: PenLineCap.Round);
    }

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));

    public void Set(Telemetry t)
    {
        _tr = t.VelRight; _tu = t.VelUp; _tf = t.VelForward;
        const float k = 0.35f;
        _vr += (_tr - _vr) * k; _vu += (_tu - _vu) * k; _vf += (_tf - _vf) * k;
        float biggest = Math.Max(Math.Abs(_tr), Math.Max(Math.Abs(_tu), Math.Abs(_tf)));
        if (_zoomed ? biggest > ZoomOut : biggest < ZoomIn) _zoomed = !_zoomed;
        _ref += ((_zoomed ? RefZoomed : RefNormal) - _ref) * 0.15f;   // eases over about half a second
        _speed = t.Speed; _climb = t.Climb; _grav = !float.IsNaN(t.Climb);
        _dr = t.DownRight; _du = t.DownUp; _df = t.DownForward;
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        double scale = h / 300.0;
        double r = 95 * scale;                                   // axis length in pixels
        var c = new Point(w * 0.5, h * 0.50);                     // gizmo origin

        Point P(double x, double y, double z)
        {
            double xr = x * Math.Cos(Yaw) - z * Math.Sin(Yaw);
            double zr = x * Math.Sin(Yaw) + z * Math.Cos(Yaw);
            double up = y * Math.Cos(Pitch) + zr * Math.Sin(Pitch);
            return new Point(c.X + xr * r, c.Y - up * r);
        }

        ctx.DrawRectangle(_bg, null, new Rect(0, 0, w, h), 6, 6);
        Text(ctx, _grav ? "VELOCITY · planet" : "VELOCITY · space", 13 * scale, _amber, new Point(10 * scale, 6 * scale));

        // Floor rings on the forward/right plane: 20 m/s (inner) and the edge.
        Ring(ctx, P, 0.5); Ring(ctx, P, 1.0);
        var ringLabel = P(0.5 * Math.Cos(-0.6), 0, 0.5 * Math.Sin(-0.6));
        Text(ctx, _zoomed ? $"{RefZoomed:0} m/s · zoom" : $"{RefNormal:0} m/s", 11 * scale, _zoomed ? _amber : _dim,
            new Point(ringLabel.X + 3 * scale, ringLabel.Y));

        // Negative halves (dashed), then positive axes.
        ctx.DrawLine(_negPen, c, P(-1, 0, 0)); ctx.DrawLine(_negPen, c, P(0, -1, 0)); ctx.DrawLine(_negPen, c, P(0, 0, -1));
        ctx.DrawLine(_bluePen, c, P(0, 0, 1));
        ctx.DrawLine(_redPen, c, P(1, 0, 0));
        ctx.DrawLine(_greenPen, c, P(0, 1, 0));

        // Gravity: which way is down.
        if (_grav)
        {
            var g = P(_dr * 0.75, _du * 0.75, _df * 0.75);
            ctx.DrawLine(_gravPen, c, g);
            Head(ctx, c, g, _gravity, 7 * scale);
            Text(ctx, "g", 13 * scale, _gravity, new Point(g.X + 4 * scale, g.Y - 2 * scale));
        }

        // Velocity: direction kept, length eased so 20 m/s sits half way out.
        double mag = Math.Sqrt(_vr * _vr + _vu * _vu + _vf * _vf);
        if (mag > 0.05)
        {
            double len = mag / (mag + _ref) / mag;
            double x = _vr * len, y = _vu * len, z = _vf * len;
            var tip = P(x, y, z);
            var shadow = P(x, 0, z);
            ctx.DrawLine(_shadowPen, c, shadow);
            ctx.DrawLine(_dropPen, shadow, tip);
            ctx.DrawLine(_arrowPen, c, tip);
            Head(ctx, c, tip, _amber, 10 * scale);
        }
        else ctx.DrawEllipse(_amber, null, c, 3.5 * scale, 3.5 * scale);

        // Axis labels with the exact signed components.
        Label(ctx, P(0, 0, 1.08), "F", _tf, _blue, scale, alignRight: true);
        Label(ctx, P(1.08, 0, 0), "R", _tr, _red, scale, alignRight: false);
        Label(ctx, P(0, 1.1, 0), "U", _tu, _green, scale, alignRight: false, above: true);

        // Bottom line: speed and climb.
        string bottom = $"{_speed:0.0} m/s";
        Text(ctx, bottom, 18 * scale, _text, new Point(10 * scale, h - 28 * scale));
        if (_grav) Text(ctx, $"climb {Signed(_climb)}", 13 * scale, _gravity, new Point(w * 0.55, h - 24 * scale));
    }

    private void Ring(DrawingContext ctx, Func<double, double, double, Point> P, double radius)
    {
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            const int n = 48;
            for (int i = 0; i <= n; i++)
            {
                double a = i * 2 * Math.PI / n;
                var p = P(Math.Cos(a) * radius, 0, Math.Sin(a) * radius);
                if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
            }
            g.EndFigure(false);
        }
        ctx.DrawGeometry(null, _floorPen, geo);
    }

    private static void Head(DrawingContext ctx, Point from, Point to, IBrush brush, double size)
    {
        double dx = to.X - from.X, dy = to.Y - from.Y, l = Math.Sqrt(dx * dx + dy * dy);
        if (l < size * 0.8) return;
        dx /= l; dy /= l;
        var b = new Point(to.X - dx * size, to.Y - dy * size);
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(to, true);
            g.LineTo(new Point(b.X - dy * size * 0.5, b.Y + dx * size * 0.5));
            g.LineTo(new Point(b.X + dy * size * 0.5, b.Y - dx * size * 0.5));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(brush, null, geo);
    }

    private void Label(DrawingContext ctx, Point at, string axis, float value, IBrush brush, double scale, bool alignRight, bool above = false)
    {
        var ft = Format($"{axis} {Signed(value)}", 14 * scale, brush);
        double x = alignRight ? at.X - ft.Width : at.X;
        double y = above ? at.Y - ft.Height : at.Y - ft.Height * 0.5;
        ctx.DrawText(ft, new Point(x, y));
    }

    private void Text(DrawingContext ctx, string s, double size, IBrush brush, Point at) => ctx.DrawText(Format(s, size, brush), at);

    private FormattedText Format(string s, double size, IBrush brush) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _face, size, brush);

    private static string Signed(float v) => Math.Abs(v) < 0.05f ? "0.0" : v.ToString("+0.0;-0.0", CultureInfo.InvariantCulture);
}
