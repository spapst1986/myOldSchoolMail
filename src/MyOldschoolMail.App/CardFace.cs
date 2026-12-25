using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Zeichnet eine Spielkarte aus den Bildern in Cards.xaml, im Verhältnis 100 zu 156.</summary>
public sealed class CardFace : FrameworkElement
{
    private static readonly Typeface Bold = new(new("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Condensed);
    private static readonly string[] GermanSuits = ["eichel", "laub", "herz", "schellen"];
    private static readonly string[] FrenchSuits = ["club", "spade", "heart", "diamond"];

    /// <summary>−1 = Rückseite.</summary>
    public int Card { get; init; } = -1;
    public bool German { get; init; }

    public CardFace(double width) => (Width, Height) = (width, width * 1.56);

    public static string SuitKey(int suit, bool german) => "card-suit-" + (german ? GermanSuits : FrenchSuits)[suit];

    public static string SuitName(int suit, bool german) => (suit, german) switch
    {
        (0, true) => Texts.Get("Schnapsen_Suit0"),
        (1, true) => Texts.Get("Schnapsen_Suit1"),
        (2, true) => Texts.Get("Schnapsen_Suit2"),
        (3, true) => Texts.Get("Schnapsen_Suit3"),
        (0, false) => Texts.Get("Schnapsen_SuitF0"),
        (1, false) => Texts.Get("Schnapsen_SuitF1"),
        (2, false) => Texts.Get("Schnapsen_SuitF2"),
        _ => Texts.Get("Schnapsen_SuitF3"),
    };

    public static string CardName(int card, bool german) => SuitName(Cards.Suit(card), german) + " " + Cards.Rank(card) switch
    {
        Cards.Unter => Texts.Get(german ? "Schnapsen_RankUnter" : "Schnapsen_RankJack"),
        Cards.Ober => Texts.Get(german ? "Schnapsen_RankOber" : "Schnapsen_RankQueen"),
        Cards.King => Texts.Get("Schnapsen_RankKing"),
        Cards.Ten => Texts.Get("Schnapsen_RankTen"),
        _ => Texts.Get("Schnapsen_RankAce"),
    };

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(ActualWidth / 100, ActualWidth / 100));
        var edge = new Pen((Brush)FindResource("Ink"), 1);
        if (Card < 0)
            Back(dc, edge);
        else
            Front(dc, edge);
        dc.Pop();
    }

    private void Back(DrawingContext dc, Pen edge)
    {
        dc.DrawRoundedRectangle(Brushes.White, edge, new(0.5, 0.5, 99, 155), 8, 8);
        dc.DrawRoundedRectangle((Brush)FindResource("Blue"), null, new(6, 6, 88, 144), 5, 5);
        dc.PushClip(new RectangleGeometry(new(6, 6, 88, 144), 5, 5));
        var line = new Pen((Brush)FindResource("BlueTint"), 1.6);
        for (var x = -156; x < 256; x += 14)
        {
            dc.DrawLine(line, new(x, 0), new(x + 156, 156));
            dc.DrawLine(line, new(x, 156), new(x + 156, 0));
        }
        dc.Pop();
    }

    private void Front(DrawingContext dc, Pen edge)
    {
        var (suit, rank) = (Cards.Suit(Card), Cards.Rank(Card));
        var name = (German ? GermanSuits : FrenchSuits)[suit];
        var symbol = (Drawing)FindResource("card-suit-" + name);
        dc.DrawRoundedRectangle(Brushes.White, edge, new(0.5, 0.5, 99, 155), 8, 8);

        for (var half = 0; half < 2; half++)
        {
            if (half == 1)
                dc.PushTransform(new RotateTransform(180, 50, 78));
            var court = rank switch { Cards.King => "king", Cards.Ober => German ? "ober" : "queen", Cards.Unter => German ? "unter" : "jack", _ => null };
            if (court != null)
                Draw(dc, (Drawing)FindResource($"card-{court}-{name}"), 7, 78 - 64.5, 0.43);
            else if (rank == Cards.Ten)
                foreach (var (x, y) in new[] { (40.0, 12.0), (60, 12), (40, 33), (60, 33), (50, 55) })
                    Draw(dc, symbol, x - 9.5, y, 0.19);
            Corner(dc, rank, symbol);
            if (half == 1)
                dc.Pop();
        }
        if (rank == Cards.Ace)
            Draw(dc, symbol, 22, 50, 0.56);
        else if (rank != Cards.Ten)
            dc.DrawLine(edge, new(8, 78), new(92, 78));
    }

    private void Corner(DrawingContext dc, int rank, Drawing symbol)
    {
        var letter = rank switch
        {
            Cards.King => "K",
            Cards.Ten => "10",
            Cards.Ace => "A",
            Cards.Ober => German ? "O" : Texts.Get("Schnapsen_LetterQueen"),
            _ => German ? "U" : Texts.Get("Schnapsen_LetterJack"),
        };
        var color = (Brush)FindResource(!German && Cards.Suit(Card) >= 2 ? "Red" : "Ink");
        var text = new FormattedText(letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, rank == Cards.Ten ? 25 : 28, color,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new(15.5 - text.Width / 2, 1));
        Draw(dc, symbol, 5.5, 36, 0.2);
    }

    private static void Draw(DrawingContext dc, Drawing drawing, double x, double y, double scale)
    {
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
        dc.DrawDrawing(drawing);
        dc.Pop();
    }
}
