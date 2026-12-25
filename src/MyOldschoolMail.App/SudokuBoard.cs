using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Zeichnet das Spielfeld, am Bildschirm und auf Papier.</summary>
public sealed class SudokuBoard : FrameworkElement
{
    private static readonly Typeface Normal = new(new("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface Bold = new(new("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private SudokuGame? _game;
    private int _selected = -1;

    public event Action? SelectionChanged;

    /// <summary>Nur das Rätsel ohne Eingaben und Farben.</summary>
    public bool ForPrint { get; init; }

    /// <summary>Hervorgehobene Felder eines Tipps und das Feld, um das es geht.</summary>
    public IReadOnlyList<int> Marked { get; set; } = [];
    public int Target { get; set; } = -1;

    public SudokuGame? Game
    {
        get => _game;
        set { _game = value; Refresh(); }
    }

    public int Selected
    {
        get => _selected;
        set { _selected = value; Refresh(); SelectionChanged?.Invoke(); }
    }

    public SudokuBoard()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
    }

    public void Refresh()
    {
        InvalidateVisual();
        AutomationProperties.SetName(this, Describe());
    }

    private string Describe()
    {
        if (_game == null || _selected < 0)
            return Texts.Get("Nav_Sudoku");
        var value = _game.Values[_selected];
        return SudokuGame.CellName(_selected) + ": " + (value == 0 ? Texts.Get("Sudoku_CellEmpty") : value.ToString())
            + (_game.IsWrong(_selected) ? ", " + Texts.Get("Sudoku_CellWrong") : "");
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    // Immer quadratisch, so groß wie der Platz erlaubt.
    protected override Size MeasureOverride(Size available)
    {
        var side = Math.Min(available.Width, available.Height);
        return double.IsInfinity(side) ? new(450, 450) : new(side, side);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        var (side, left, top) = Area();
        var p = e.GetPosition(this);
        var (column, row) = ((int)Math.Floor((p.X - left) / side * 9), (int)Math.Floor((p.Y - top) / side * 9));
        if (column is >= 0 and < 9 && row is >= 0 and < 9)
            Selected = row * 9 + column;
        e.Handled = true;
    }

    private (double Side, double Left, double Top) Area()
    {
        // Platz für den dicken Rand.
        var side = Math.Max(0, Math.Min(ActualWidth, ActualHeight) - 6);
        return (side, (ActualWidth - side) / 2, (ActualHeight - side) / 2);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_game == null || Area() is not { Side: > 0 } area)
            return;
        Brush Color(string name) => (Brush)FindResource(name);
        var (side, left, top) = area;
        var size = side / 9;
        var same = _selected >= 0 && !ForPrint ? _game.Values[_selected] : 0;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        for (var c = 0; c < 81; c++)
        {
            var box = new Rect(left + c % 9 * size, top + c / 9 * size, size, size);
            var value = (ForPrint ? _game.Puzzle.Givens : _game.Values)[c];
            var wrong = !ForPrint && _game.IsWrong(c);
            var back = ForPrint ? "Surface" : wrong ? "RedTint" : c == Target || Marked.Contains(c) ? "GreenTint"
                : c == _selected || value != 0 && value == same ? "BlueTint" : _game.IsGiven(c) ? "Tint" : "Surface";
            dc.DrawRectangle(Color(back), null, box);
            if (value != 0)
            {
                var given = ForPrint || _game.IsGiven(c);
                var text = Letter(value, given ? Bold : Normal, size * 0.62, Color(wrong ? "Red" : given ? "Ink" : "Blue"));
                // Nicht nur an der Farbe erkennbar.
                if (wrong)
                    text.SetTextDecorations(TextDecorations.Strikethrough);
                dc.DrawText(text, new(box.X + (size - text.Width) / 2, box.Y + (size - text.Height) / 2));
            }
            else if (!ForPrint)
                foreach (var d in SudokuLogic.Digits(_game.Notes[c]))
                {
                    var text = Letter(d, Normal, size * 0.3, Color("Ink"));
                    dc.DrawText(text, new(box.X + ((d - 1) % 3 + 0.5) * size / 3 - text.Width / 2, box.Y + ((d - 1) / 3 + 0.5) * size / 3 - text.Height / 2));
                }
        }

        var thin = new Pen(Color("FieldBorder"), 1);
        var thick = new Pen(Color("Ink"), 3);
        foreach (var pen in new[] { thin, thick })
            for (var i = 0; i <= 9; i++)
            {
                if (i % 3 == 0 != (pen == thick))
                    continue;
                dc.DrawLine(pen, new(left + i * size, top), new(left + i * size, top + side));
                dc.DrawLine(pen, new(left, top + i * size), new(left + side, top + i * size));
            }
        if (!ForPrint)
        {
            Frame(Target, "Green");
            Frame(_selected, "Blue");
        }

        void Frame(int cell, string color)
        {
            if (cell >= 0)
                dc.DrawRectangle(null, new Pen(Color(color), 4), new(left + cell % 9 * size + 3, top + cell / 9 * size + 3, size - 6, size - 6));
        }

        FormattedText Letter(int digit, Typeface face, double height, Brush brush) =>
            new(digit.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, height, brush, dpi);
    }
}
