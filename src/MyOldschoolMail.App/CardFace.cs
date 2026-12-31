using System.Globalization;
using System.Windows;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Zeichnet eine Spielkarte aus den Bildern in Cards.xaml oder einem eigenen Bild, im Verhältnis 100 zu 156.</summary>
public sealed class CardFace : FrameworkElement
{
    private static readonly Typeface Bold = new(new("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Condensed);
    private static readonly Brush Parchment = new SolidColorBrush(Color.FromRgb(0xFF, 0xF6, 0xDD));
    private static readonly string[] GermanSuits = ["eichel", "laub", "herz", "schellen"];
    private static readonly string[] FrenchSuits = ["club", "spade", "heart", "diamond"];

    /// <summary>−1 = Rückseite.</summary>
    public int Card { get; init; } = -1;
    public CardDeck Deck { get; init; }

    /// <summary>1 = die Vorderseite liegt oben, 0 = die Rückseite, dazwischen wird die Karte gerade umgedreht.</summary>
    public static readonly DependencyProperty FaceUpProperty = DependencyProperty.Register(nameof(FaceUp), typeof(double), typeof(CardFace),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double FaceUp { get => (double)GetValue(FaceUpProperty); set => SetValue(FaceUpProperty, value); }

    private bool German => Deck != CardDeck.French;

    public CardFace(double width) => (Width, Height) = (width, width * 1.56);

    /// <summary>Das Farbzeichen, wenn vorhanden das eigene Bild des Benutzers.</summary>
    public static ImageSource SuitImage(int suit, bool german) => CardPictures.Get(german, CardFileName.Suits + suit)
        ?? new DrawingImage((Drawing)Application.Current.FindResource("card-suit-" + (german ? GermanSuits : FrenchSuits)[suit]));

    public static string SuitName(int suit, bool german) => CardPictures.SuitName(german, suit) is { Length: > 0 } own ? own : UsualSuitName(suit, german);

    public static string UsualSuitName(int suit, bool german) => (suit, german) switch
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

    public static string CardName(int card, CardDeck deck) => SuitName(Cards.Suit(card), deck != CardDeck.French) + " " + RankName(Cards.Rank(card), deck);

    public static string RankName(int rank, CardDeck deck) => rank switch
    {
        Cards.Unter => Texts.Get(deck == CardDeck.GermanOberUnter ? "Schnapsen_RankUnter" : "Schnapsen_RankJack"),
        Cards.Ober => Texts.Get(deck == CardDeck.GermanOberUnter ? "Schnapsen_RankOber" : "Schnapsen_RankQueen"),
        Cards.King => Texts.Get("Schnapsen_RankKing"),
        Cards.Ten => Texts.Get("Schnapsen_RankTen"),
        _ => Texts.Get("Schnapsen_RankAce"),
    };

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(ActualWidth / 100, ActualWidth / 100));
        var edge = new Pen((Brush)FindResource("Ink"), 1);
        var turning = Card >= 0 && FaceUp < 1;
        if (turning)
            dc.PushTransform(new ScaleTransform(Math.Max(0.02, Math.Abs(2 * FaceUp - 1)), 1, 50, 78));
        if (Card < 0 || FaceUp < 0.5)
            Back(dc, edge);
        else if (CardPictures.Get(German, Card) is { } picture)
            Own(dc, edge, picture);
        else
            Front(dc, edge);
        if (turning)
            dc.Pop();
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

    private static void Own(DrawingContext dc, Pen edge, ImageSource picture)
    {
        var card = new Rect(0.5, 0.5, 99, 155);
        dc.DrawRoundedRectangle(Brushes.White, null, card, 8, 8);
        // Ein paar Prozent dehnen fällt nicht auf. Passt das Bild gar nicht, bleibt es ganz und bekommt einen Rand.
        var shape = picture.Height / picture.Width / (card.Height / card.Width);
        var area = shape is > 0.88 and < 1.14 ? card
            : shape > 1 ? new Rect(50 - card.Width / shape / 2, card.Y, card.Width / shape, card.Height)
            : new Rect(card.X, 78 - card.Height * shape / 2, card.Width, card.Height * shape);
        dc.PushClip(new RectangleGeometry(card, 8, 8));
        dc.DrawImage(picture, area);
        dc.Pop();
        dc.DrawRoundedRectangle(null, edge, card, 8, 8);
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
            var court = rank switch { Cards.King => "king", Cards.Ober => German ? "ober" : "queen", Cards.Unter => German ? "unter" : "jack",
                Cards.Ace when German => "ace", _ => null };
            if (court != null)
            {
                Draw(dc, (Drawing)FindResource($"card-{court}-{name}"), 5, 5, 0.45);
                dc.DrawRoundedRectangle(Brushes.White, new Pen(edge.Brush, 0.8), new(0.5, 0.5, 27, 58), 8, 8);
            }
            else if (rank == Cards.Ten)
                foreach (var (x, y) in new[] { (40.0, 12.0), (60, 12), (40, 33), (60, 33), (50, 55) })
                    Draw(dc, symbol, x - 9.5, y, 0.19);
            Corner(dc, rank, symbol);
            if (half == 1)
                dc.Pop();
        }
        dc.DrawRoundedRectangle(null, edge, new(0.5, 0.5, 99, 155), 8, 8);
        if (rank == Cards.Ten)
            return;
        if (rank == Cards.Ace && !German)
            Draw(dc, symbol, 22, 50, 0.56);
        else if (German)
            Ribbon(dc, rank == Cards.King ? Texts.Get("Schnapsen_RankKing") : FigureName(suit, rank), new Pen(edge.Brush, 0.8));
        else
            dc.DrawLine(edge, new(5, 78), new(95, 78));
    }

    private static string FigureName(int suit, int rank) => Texts.Get((suit, rank) switch
    {
        (0, Cards.Unter) => "Card_eichel_0",
        (0, Cards.Ober) => "Card_eichel_1",
        (1, Cards.Unter) => "Card_laub_0",
        (1, Cards.Ober) => "Card_laub_1",
        (2, Cards.Unter) => "Card_herz_0",
        (2, Cards.Ober) => "Card_herz_1",
        (3, Cards.Unter) => "Card_schellen_0",
        (3, Cards.Ober) => "Card_schellen_1",
        (0, _) => "Card_eichel_4",
        (1, _) => "Card_laub_4",
        (2, _) => "Card_herz_4",
        _ => "Card_schellen_4",
    });

    /// <summary>Der Name der Figur in der Mitte, wie auf alten Karten. Zum Spielen braucht man ihn nicht.</summary>
    private void Ribbon(DrawingContext dc, string name, Pen edge)
    {
        // Auf kleinen Karten wäre die Schrift nur ein Gekritzel.
        if (ActualWidth < 80)
        {
            dc.DrawRectangle(Parchment, edge, new(5, 76, 90, 4));
            return;
        }
        dc.DrawRectangle(Parchment, edge, new(5, 71.5, 90, 13));
        var text = new FormattedText(name, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Bold, 9.5, (Brush)FindResource("Ink"),
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new(50 - text.Width / 2, 78 - text.Height / 2));
    }

    private void Corner(DrawingContext dc, int rank, Drawing symbol)
    {
        var letter = rank switch
        {
            Cards.King => "K",
            Cards.Ten => "10",
            Cards.Ace => "A",
            Cards.Ober => Deck == CardDeck.GermanOberUnter ? "O" : Texts.Get("Schnapsen_LetterQueen"),
            _ => Deck == CardDeck.GermanOberUnter ? "U" : Texts.Get("Schnapsen_LetterJack"),
        };
        var color = (Brush)FindResource(!German && Cards.Suit(Card) >= 2 ? "Red" : "Ink");
        var text = new FormattedText(letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, rank == Cards.Ten ? 25 : 28, color,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);
        // Auf doppeldeutschen Karten erkennt man den Ober (die Dame) daran, dass das Farbzeichen oben steht, beim Unter steht es unten.
        var symbolOnTop = German && rank == Cards.Ober;
        dc.DrawText(text, new(15.5 - text.Width / 2, symbolOnTop ? 21 : 1));
        if (symbolOnTop)
            Draw(dc, symbol, 3.5, 4, 0.22);
        else
            Draw(dc, symbol, 5.5, 36, 0.2);
    }

    private static void Draw(DrawingContext dc, Drawing drawing, double x, double y, double scale)
    {
        dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
        dc.DrawDrawing(drawing);
        dc.Pop();
    }
}
