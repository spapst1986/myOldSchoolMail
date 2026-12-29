using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Zeichnet den Aufbau, so groß wie der Platz erlaubt. Höhere Ebenen sind nach links oben versetzt.</summary>
public sealed class MahjongBoard : FrameworkElement
{
    // Maße eines Steins wie in Mahjong.xaml; Depth ist die sichtbare Dicke.
    private const double TileWidth = 60, TileHeight = 80, Depth = 7;
    private static readonly Typeface Bold = new(new("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private MahjongGame? _game;
    private int[] _order = [];
    private int _levels;

    /// <summary>Mit den Pfeiltasten gewählter Platz, −1 = Maus.</summary>
    private int _cursor = -1;

    public event Action<int>? TileClicked;

    /// <summary>Der erste Stein eines Paares.</summary>
    public int Selected { get; set; } = -1;
    public MahjongPair? Hinted { get; set; }

    /// <summary>Steine, die nicht frei sind, dunkler zeigen.</summary>
    public bool Dim { get; set; }

    public MahjongGame? Game
    {
        get => _game;
        set
        {
            _game = value;
            _cursor = -1;
            if (value != null)
            {
                var places = value.Layout.Places;
                _levels = places.Max(p => p.Z);
                // Von hinten nach vorne: Der rechte und der untere Nachbar verdecken die Kante.
                _order = [.. Enumerable.Range(0, places.Count).OrderBy(i => places[i].Z).ThenBy(i => places[i].X + places[i].Y)];
            }
            Refresh();
        }
    }

    public MahjongBoard()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
    }

    public void Refresh()
    {
        if (_game != null && _cursor >= 0 && _game.Tiles[_cursor] < 0)
            _cursor = Nearest(_cursor);
        InvalidateVisual();
        var name = _game == null || _cursor < 0 ? Texts.Get("Nav_Mahjong")
            : MahjongTiles.Name(_game.Tiles[_cursor]) + (_game.IsFree(_cursor) ? "" : ", " + Texts.Get("Mahjong_Taken"));
        if (name != AutomationProperties.GetName(this))
        {
            var old = AutomationProperties.GetName(this);
            AutomationProperties.SetName(this, name);
            UIElementAutomationPeer.FromElement(this)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, old, name);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override Size MeasureOverride(Size available) =>
        new(double.IsInfinity(available.Width) ? 800 : available.Width, double.IsInfinity(available.Height) ? 600 : available.Height);

    private (double Scale, double Left, double Top) Area()
    {
        // Rundum bleibt Platz für die Rahmen.
        var width = _game!.Layout.Columns * TileWidth + (_levels + 1) * Depth + 8;
        var height = _game.Layout.Rows * TileHeight + (_levels + 1) * Depth + 8;
        var scale = Math.Min(ActualWidth / width, ActualHeight / height);
        return (scale, (ActualWidth - width * scale) / 2 + (_levels * Depth + 4) * scale, (ActualHeight - height * scale) / 2 + (_levels * Depth + 4) * scale);
    }

    /// <summary>Lage der Bildseite, noch ohne Vergrößerung.</summary>
    private Rect Box(int place)
    {
        var p = _game!.Layout.Places[place];
        return new(p.X * TileWidth / 2 - p.Z * Depth, p.Y * TileHeight / 2 - p.Z * Depth, TileWidth, TileHeight);
    }

    // ---- Maus und Tastatur ----

    protected override HitTestResult HitTestCore(PointHitTestParameters e) => new PointHitTestResult(this, e.HitPoint);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        e.Handled = true;
        if (_game == null || Area() is not { Scale: > 0 } area)
            return;
        var p = e.GetPosition(this);
        p = new((p.X - area.Left) / area.Scale, (p.Y - area.Top) / area.Scale);
        foreach (var i in _order.Reverse())
        {
            var box = Box(i);
            if (_game.Tiles[i] < 0 || !box.Contains(p) && !Rect.Offset(box, Depth, Depth).Contains(p))
                continue;
            _cursor = -1;
            TileClicked?.Invoke(i);
            return;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_game == null || _game.IsSolved || Keyboard.Modifiers != ModifierKeys.None)
            return;
        if (e.Key is Key.Space or Key.Enter && _cursor >= 0)
            TileClicked?.Invoke(_cursor);
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var (dx, dy) = e.Key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), _ => (0, 1) };
            var next = _cursor < 0 ? Selected >= 0 ? Selected : Nearest(0) : Nearest(_cursor, dx, dy);
            if (next >= 0)
                _cursor = next;
            Refresh();
        }
        else
            return;
        e.Handled = true;
    }

    /// <summary>Der nächste freie Stein, wahlweise nur in eine Richtung.</summary>
    private int Nearest(int from, int dx = 0, int dy = 0)
    {
        var start = Box(from);
        var (best, distance) = (-1, double.MaxValue);
        foreach (var i in _order)
        {
            if (i == from || !_game!.IsFree(i))
                continue;
            var way = Box(i).TopLeft - start.TopLeft;
            var ahead = way.X * dx + way.Y * dy;
            var beside = Math.Abs(way.X * dy) + Math.Abs(way.Y * dx);
            if ((dx, dy) != (0, 0) && (ahead <= 0 || beside > ahead * 2))
                continue;
            var d = (dx, dy) == (0, 0) ? way.Length : ahead + 2 * beside;
            if (d < distance)
                (best, distance) = (i, d);
        }
        return best;
    }

    // ---- Zeichnen ----

    protected override void OnRender(DrawingContext dc)
    {
        if (_game == null || Area() is not { Scale: > 0 } area)
            return;
        Brush Color(string name) => (Brush)FindResource(name);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var edge = new Pen(Color("Soft"), 1);
        var (ink, face, side, shade) = (Color("Ink"), Color("Surface"), Color("Amber"), Color("Soft"));
        var winds = Texts.Get("Mahjong_WindLetters");

        dc.PushTransform(new TranslateTransform(area.Left, area.Top));
        dc.PushTransform(new ScaleTransform(area.Scale, area.Scale));
        foreach (var i in _order)
        {
            var kind = _game.Tiles[i];
            if (kind < 0)
                continue;
            var box = Box(i);
            var hinted = Hinted is { } h && (h.A == i || h.B == i);
            dc.DrawGeometry(side, edge, Body(box));
            dc.DrawRoundedRectangle(i == Selected ? Color("BlueTint") : hinted ? Color("GreenTint") : face, edge, box, 5, 5);

            dc.PushTransform(new TranslateTransform(box.X, box.Y));
            dc.DrawDrawing((Drawing)FindResource("mahjong-" + Picture(kind)));
            // Zahlen und Buchstaben helfen, die Zeichen zu unterscheiden.
            var letter = kind < MahjongTiles.Wind ? (kind % 9 + 1).ToString() : kind < MahjongTiles.Dragon ? winds[kind - MahjongTiles.Wind].ToString() : null;
            if (letter != null)
                dc.DrawText(new(letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, 19, ink, dpi), new(4, -2));
            dc.Pop();

            if (Dim && !_game.IsFree(i))
            {
                dc.PushOpacity(0.32);
                dc.DrawRoundedRectangle(shade, null, box, 5, 5);
                dc.Pop();
            }
            if (i == Selected || hinted)
                dc.DrawRoundedRectangle(null, new Pen(Color(i == Selected ? "Blue" : "Green"), 5), Rect.Inflate(box, -1.5, -1.5), 4, 4);
            if (i == _cursor && IsKeyboardFocused)
                dc.DrawRoundedRectangle(null, new Pen(ink, 2.5) { DashStyle = DashStyles.Dash }, Rect.Inflate(box, -6, -6), 3, 3);
        }
        dc.Pop();
        dc.Pop();
    }

    /// <summary>Bildseite und Dicke zusammen als ein Umriss.</summary>
    private static StreamGeometry Body(Rect b)
    {
        const double r = 5;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(b.Right - 1.5, b.Top + 1.5), true, true);
            c.LineTo(new(b.Right + Depth - 1.5, b.Top + Depth + 1.5), true, true);
            c.LineTo(new(b.Right + Depth, b.Bottom + Depth - r), true, true);
            c.ArcTo(new(b.Right + Depth - r, b.Bottom + Depth), new(r, r), 0, false, SweepDirection.Clockwise, true, true);
            c.LineTo(new(b.Left + Depth + 1.5, b.Bottom + Depth), true, true);
            c.LineTo(new(b.Left + 1.5, b.Bottom - 1.5), true, true);
        }
        g.Freeze();
        return g;
    }

    private static string Picture(int kind) => kind switch
    {
        < MahjongTiles.Bamboo => $"dot-{kind + 1}",
        < MahjongTiles.Character => $"bamboo-{kind - MahjongTiles.Bamboo + 1}",
        < MahjongTiles.Wind => $"character-{kind - MahjongTiles.Character + 1}",
        < MahjongTiles.Dragon => "wind-" + new[] { "east", "south", "west", "north" }[kind - MahjongTiles.Wind],
        < MahjongTiles.Flower => "dragon-" + new[] { "red", "green", "white" }[kind - MahjongTiles.Dragon],
        MahjongTiles.Flower => "flower",
        _ => "butterfly",
    };

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
}
