using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

/// <summary>
/// Der Tisch. Nach jedem Zug wird er neu aufgebaut. Damit man die Karten wandern sieht, merkt er sich, wo jede offene Karte lag,
/// und lässt sie von dort an ihren neuen Platz fliegen.
/// </summary>
public partial class SchnapsenView
{
    private const double TableWidth = 900, TableHeight = 570, HandWidth = 98, HandStep = HandWidth + 6, TalonWidth = 78, TalonTop = 150;

    /// <summary>Mitte und Breite einer Karte am Tisch.</summary>
    private readonly record struct Spot(double X, double Y, double Width);

    private Dictionary<int, Spot> _spots = [];
    private Dictionary<int, Spot> _next = [];
    private readonly int[] _backs = new int[4];
    private readonly string[] _shownSaid = ["", "", "", ""];
    private readonly List<(FrameworkElement View, Spot Spot)> _trickViews = [];
    private Brush _ink = Brushes.White;

    /// <summary>Beim nächsten Aufbau werden die Karten ausgeteilt.</summary>
    private bool _deal;

    /// <summary>Der Stich ist fertig, aber noch hat niemand sichtbar nachgezogen.</summary>
    private bool _undrawn;

    /// <summary>Das Spiel wartet, bis der Mensch auf den Stapel klickt.</summary>
    private bool _drawing;

    private bool Moving => _options.Animate && SystemParameters.ClientAreaAnimation;

    private static double HeightOf(double width) => width * 1.56;

    /// <summary>Ein Aufbau ohne Bewegung, z. B. beim Öffnen einer angefangenen Partie.</summary>
    private void ForgetTable()
    {
        _spots = [];
        Array.Fill(_backs, -1);
        Array.Fill(_shownSaid, "");
        (_undrawn, _drawing, _deal) = (false, false, false);
        Effects.Children.Clear();
        TableTop.Background = TableStyle.Surface(_options.Table);
        InfoText.Foreground = _ink = TableStyle.Ink(_options.Table);
    }

    private Point Put(FrameworkElement element, double x, double y)
    {
        element.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        // Breite Stichstapel sollen nicht über den Rand ragen.
        var left = Math.Max(8, Math.Min(x - element.DesiredSize.Width / 2, TableWidth - 8 - element.DesiredSize.Width));
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, y);
        Table.Children.Add(element);
        return new(left, y);
    }

    /// <summary>Merkt sich den Platz einer offenen Karte und lässt sie vom alten dorthin fliegen.</summary>
    /// <param name="view">Was sich bewegt: die Karte selbst oder ihre Schaltfläche.</param>
    /// <param name="hidden">Woher sie verdeckt kommt, wenn sie vorher nirgends offen lag.</param>
    private void Place(int card, CardFace face, FrameworkElement view, Spot spot, Spot? hidden, int delay = 0)
    {
        _next[card] = spot;
        if (!Moving)
            return;
        var known = _spots.TryGetValue(card, out var from);
        if (!known)
        {
            if (hidden is not { } start)
                return;
            from = start;
            Motion.Turn(face, up: true, delay);
        }
        if (from == spot)
            return;
        Panel.SetZIndex(view, 1);
        Motion.FlyIn(view, new(from.X - spot.X, from.Y - spot.Y), from.Width / spot.Width, known ? 0 : delay);
    }

    /// <summary>Wo ein Spieler sitzt: 0 unten, 1 links, 2 oben, 3 rechts.</summary>
    private int SeatOf(int player) => _game!.Players switch { 2 => player * 2, 3 => player == 2 ? 3 : player, _ => player };

    private Spot SeatSpot(int player) => SeatOf(player) switch { 1 => new(145, 50, 30), 2 => new(490, 46, 30), 3 => new(825, 50, 30), _ => new(TableWidth / 2, TableHeight - 80, HandWidth) };

    private Spot TalonSpot(bool closed) => new(closed ? 165 : 140, TalonTop + HeightOf(TalonWidth) / 2, TalonWidth);

    /// <summary>Woher neue Karten kommen: beim Nachziehen vom Stapel, beim Austeilen vom Geber.</summary>
    private Spot DeckSpot => _game!.Players == 2 ? TalonSpot(false) : SeatSpot(_game.Dealer);

    private void ShowTable(bool mine)
    {
        Table.Children.Clear();
        _trickViews.Clear();
        var game = _game!;
        var hand = game.Hand;
        for (var p = 0; p < game.Players; p++)
            ShowPlayer(p);
        if (hand != null)
            ShowPiles(hand);
        if (hand is { Players: 2 })
            ShowTalon(hand, mine);
        if ((_shownTrick ?? hand?.Trick) is { } trick && hand != null)
            ShowTrick(hand, trick);
    }

    private void ShowPlayer(int p)
    {
        var game = _game!;
        var hand = game.Hand;
        var said = hand?.SitsOut == p ? Texts.Get("Schnapsen_SitsOut") : _said[p];
        var discarding = game.Phase == SchnapsenPhase.Discard && game.ToAct == 0;
        var bubble = said == "" ? null : Bubble(said);
        if (bubble != null && said != _shownSaid[p] && Moving)
            Motion.Pop(bubble);
        _shownSaid[p] = said;

        var turn = game.ToAct == p && !_waiting && game.Phase < SchnapsenPhase.HandOver;
        var face = new PlayerFace(p, _options.Faces[p], p == 0 ? 84 : 70) { Edge = turn ? (Brush)FindResource("Gold") : Brushes.White };
        var picture = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        if (turn)
        {
            // Wer an der Reihe ist, hat einen leuchtenden Rand.
            var glow = new Ellipse { Width = face.Width + 10, Height = face.Height + 10, Margin = new(-5), Stroke = (Brush)FindResource("Gold"), StrokeThickness = 4 };
            if (Moving)
                Motion.Glow(glow);
            picture.Children.Add(glow);
        }
        picture.Children.Add(face);
        if (_shownTrick != null && hand?.LastWinner == p && Moving)
            Motion.Hop(picture);
        var name = new TextBlock { Text = game.Players == 4 && p == 2 ? Texts.Get("Schnapsen_Partner", NameOf(p)) : NameOf(p), FontSize = 20, FontWeight = FontWeights.Bold, Foreground = _ink, TextAlignment = TextAlignment.Center };

        if (p == 0)
        {
            // Beim Weglegen reichen acht Karten bis an den Rand, und das Fragefenster läge über der Sprechblase.
            if (!discarding)
                Put(new StackPanel { Children = { picture, name } }, 70, 402);
            if (bubble != null && (game.ToAct != 0 || game.Phase == SchnapsenPhase.Play))
                Put(bubble, 70, 354);
            return;
        }

        var count = Cards.Count(game.CardsOf(p)) - Cards.Count(Undrawn(p));
        var backs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new(8, 0, 0, 0), MinWidth = 102 };
        var (x, y) = SeatOf(p) switch { 1 => (110, 8), 2 => (450, 6), _ => (790, 8) };
        var before = _deal ? 0 : _backs[p];
        for (var i = 0; i < count; i++)
        {
            var back = new CardFace(30) { Margin = new(i == 0 ? 0 : -12, 0, 0, 0) };
            backs.Children.Add(back);
            if (!Moving || before < 0 || i < before)
                continue;
            var delay = _deal || game.Players > 2 ? (i - before) * 90 + p * 40 : hand?.LastWinner == p ? 0 : 260;
            var seat = SeatSpot(p);
            Motion.FlyIn(back, new(DeckSpot.X - seat.X, DeckSpot.Y - seat.Y), DeckSpot.Width / 30, delay);
        }
        _backs[p] = count;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { picture, backs } };
        var panel = new StackPanel { Children = { row, name } };
        if (bubble != null)
            panel.Children.Add(bubble);
        Put(panel, x, y);

        // Nimmt der Gegner die offene Trumpfkarte, sieht man sie zu ihm wandern.
        if (Moving && hand is { Players: 2 } && !_undrawn)
            foreach (var (card, from) in _spots.Where(s => (hand.Hands[p] & (1 << s.Key)) != 0))
            {
                var ghost = new CardFace(from.Width) { Card = card, Deck = Deck };
                Panel.SetZIndex(ghost, 2);
                Put(ghost, from.X, from.Y - HeightOf(from.Width) / 2);
                Motion.FlyOut(ghost, new(SeatSpot(p).X - from.X, SeatSpot(p).Y - from.Y), 30 / from.Width, hand.Trick[p] < 0 && hand.LastWinner != p ? 260 : 0);
            }
    }

    /// <summary>Die Karte, die der Spieler nach diesem Stich bekommt, aber noch nicht sichtbar genommen hat.</summary>
    private int Undrawn(int player) => _undrawn && _game!.Hand is { } hand ? 1 << hand.Talon[hand.Drawn - (player == hand.LastWinner ? 2 : 1)] : 0;

    private void ShowTalon(SchnapsenHand hand, bool mine)
    {
        var left = hand.TalonLeft + (_undrawn ? 2 : 0);
        if (left == 0)
            return;
        var closed = hand.ClosedBy >= 0;
        var trump = hand.Talon[^1];
        var name = CardFace.CardName(trump, Deck);
        var spot = TalonSpot(closed);
        if (!closed)
        {
            var open = new CardFace(TalonWidth) { Card = trump, Deck = Deck };
            // Wie am Wirtshaustisch: Wer zudreht, dreht einfach die Trumpfkarte um.
            var canClose = mine && hand.CanClose;
            var button = TableButton(open, canClose ? Texts.Get("Schnapsen_CloseHere", name) : name, canClose, () => Act(new(SchnapsenMove.Close)));
            Put(button, 195, TalonTop);
            Place(trump, open, button, new(195, spot.Y, TalonWidth), _deal ? spot : _spots.Count > 0 ? SeatSpot(1) : null, _deal ? 500 : 0);
        }
        var closedCards = closed ? left : left - 1;
        if (closedCards > 0)
        {
            // Ein hoher Stapel sieht auch hoch aus.
            var layers = Math.Min(closedCards, 6);
            var stack = new Canvas { Width = TalonWidth, Height = HeightOf(TalonWidth) };
            for (var i = 0; i < layers; i++)
            {
                var back = new CardFace(TalonWidth);
                Canvas.SetLeft(back, -1.6 * i);
                Canvas.SetTop(back, -1.6 * i);
                stack.Children.Add(back);
            }
            if (_drawing)
            {
                var glow = new Border { Width = TalonWidth + 22, Height = HeightOf(TalonWidth) + 22, CornerRadius = new(14), Background = (Brush)FindResource("Gold") };
                if (Moving)
                    Motion.Glow(glow);
                Put(glow, spot.X - 4, TalonTop - 15);
            }
            var button = TableButton(stack, Texts.Get(_drawing ? "Schnapsen_Draw" : "Schnapsen_Stack"), _drawing, () => _click?.TrySetResult());
            Put(button, spot.X, TalonTop);
        }
        if (closed && _spots.TryGetValue(trump, out var before) && Moving)
        {
            var turned = new CardFace(TalonWidth) { Card = trump, Deck = Deck };
            Put(turned, spot.X, TalonTop);
            Motion.FlyIn(turned, new(before.X - spot.X, 0), 1, 0);
            Motion.Turn(turned, up: false, 0);
        }
        Put(new TextBlock { Text = Texts.Get("Schnapsen_Left", left), FontSize = 20, FontWeight = FontWeights.Bold, Foreground = _ink }, 288, TalonTop + 46);
    }

    /// <summary>Eine Karte am Tisch, die man nur anklicken kann, wenn es gerade etwas bewirkt.</summary>
    private Button TableButton(FrameworkElement content, string name, bool active, Action click)
    {
        var button = new Button { Style = (Style)FindResource("PlayingCard"), Content = content, Width = content.Width, Height = content.Height, IsHitTestVisible = active, Focusable = active };
        AutomationProperties.SetName(button, name);
        if (active)
            button.ToolTip = name;
        button.Click += (_, _) => click();
        return button;
    }

    private void ShowTrick(SchnapsenHand hand, int[] trick)
    {
        // Endet das Spiel mit einer Ansage, bleibt die ausgespielte Karte der anderen sichtbar.
        var ended = hand.Over && _shownTrick == null;
        var first = _shownTrick != null ? -1 : hand.Leader;
        const double width = 88;
        for (var i = 0; i < trick.Length; i++)
        {
            var p = first < 0 ? i : (first + i) % trick.Length;
            if (trick[p] < 0 || ended && p == 0)
                continue;
            var (x, y) = SeatOf(p) switch { 1 => (305, 170), 2 => (402, 162), 3 => (596, 170), _ => (499, 195) };
            var card = new CardFace(width) { Card = trick[p], Deck = Deck };
            AutomationProperties.SetName(card, NameOf(p) + ": " + CardFace.CardName(trick[p], Deck));
            var spot = new Spot(x, y + HeightOf(width) / 2, width);
            // Der Stich gehört sichtbar dem Gewinner.
            if (_shownTrick != null && p == hand.LastWinner)
            {
                var mark = new Border { Width = width + 10, Height = HeightOf(width) + 10, CornerRadius = new(11), Background = (Brush)FindResource("Gold") };
                Put(mark, x, y - 5);
                _trickViews.Add((mark, spot));
                if (Moving)
                    Motion.Appear(mark, Motion.Normal - 80);
            }
            Put(card, x, y);
            _trickViews.Add((card, spot));
            Place(trick[p], card, card, spot, _spots.Count > 0 ? SeatSpot(p) : null);
        }
    }

    /// <summary>Der Gewinner zieht den Stich zu seinem Stapel.</summary>
    private async Task SweepAsync(SchnapsenHand hand)
    {
        if (!Moving)
            return;
        var pile = hand.Side(hand.LastWinner) == hand.Side(0) ? new(832, 442) : OtherPile(hand) + new Vector(0, 36);
        foreach (var (view, spot) in _trickViews)
            Motion.FlyOut(view, new(pile.X - spot.X, pile.Y - spot.Y), 46 / spot.Width);
        await Task.Delay(Motion.Normal);
    }

    // ---- Eigene Karten ----

    private void ShowHand(bool mine)
    {
        HandPanel.Children.Clear();
        HandActions.Children.Clear();
        var game = _game!;
        var discarding = game.Phase == SchnapsenPhase.Discard && game.ToAct == 0;
        var cards = Cards.List((discarding ? game.CardsWithTalon : game.CardsOf(0)) & ~Undrawn(0))
            .OrderBy(c => Cards.Suit(c) == game.Trump ? -1 : Cards.Suit(c)).ThenByDescending(Cards.Rank).ToList();
        var legal = mine ? game.Hand!.Legal() : 0;
        // Nach dem Stich zieht zuerst der Gewinner nach.
        var wait = !_deal && game.Hand is { Players: 2 } h && h.LastWinner != 0 ? 260 : 0;
        var added = 0;
        for (var i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            var chosen = (_discard & (1 << card)) != 0;
            var face = new CardFace(HandWidth) { Card = card, Deck = Deck };
            var button = new Button
            {
                Style = (Style)FindResource("PlayingCard"),
                Content = face,
                Margin = new(3, chosen ? 0 : 14, 3, chosen ? 14 : 0),
                Opacity = mine && (legal & (1 << card)) == 0 ? 0.5 : 1,
            };
            AutomationProperties.SetName(button, CardFace.CardName(card, Deck));
            button.Click += (_, _) => OnCard(card, mine, discarding);
            HandPanel.Children.Add(button);
            var spot = new Spot(HandX(i, cards.Count), TableHeight - 6 - HeightOf(HandWidth) / 2 - (chosen ? 14 : 0), HandWidth);
            var isNew = !_spots.ContainsKey(card);
            Place(card, face, button, spot, _deal || _spots.Count > 0 ? DeckSpot : null, wait + (isNew ? added++ * 90 : 0));
        }
        if (mine)
            ShowHandActions(game.Hand!, cards);
        InfoText.Margin = new(20, 0, 20, HandActions.Children.Count > 0 ? 222 : 172);
    }

    private static double HandX(int index, int count) => TableWidth / 2 + (index - (count - 1) / 2.0) * HandStep;

    /// <summary>Austauschen steht über dem Trumpf-Unter, 20 oder 40 über dem Paar aus Ober und König.</summary>
    private void ShowHandActions(SchnapsenHand hand, List<int> cards)
    {
        void Add(double x, string text, string icon, string hint, SchnapsenAction action)
        {
            var button = new Button { Style = (Style)FindResource("Filled"), Content = text, ToolTip = hint, Width = 152, MinHeight = 44, Padding = new(4, 3, 4, 3), FontSize = 17 };
            Ui.SetIcon(button, icon);
            AutomationProperties.SetHelpText(button, hint);
            button.Click += (_, _) => Act(action);
            Canvas.SetLeft(button, x - 76);
            Canvas.SetTop(button, 358);
            HandActions.Children.Add(button);
            if (Moving)
                Motion.Pop(button);
        }

        for (var i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            if (hand.CanExchange && card == Cards.Of(hand.Trump, Cards.Unter))
                Add(HandX(i, cards.Count), Texts.Get("Schnapsen_ExchangeHere"), "arrow-left-right", Texts.Get("Schnapsen_Exchange"), new(SchnapsenMove.Exchange));
            // König und Ober liegen immer nebeneinander. Der Ober ist weniger wert, deshalb spielt man meistens ihn aus.
            else if (Cards.Rank(card) == Cards.Ober && hand.Meld(card) is > 0 and var points)
                Add(HandX(i, cards.Count) - HandStep / 2, Texts.Get("Schnapsen_MeldHere", points), "megaphone", Texts.Get("Schnapsen_MeldHint", CardFace.CardName(card, Deck)), new(SchnapsenMove.Play, card));
        }
    }

    // ---- Freude am Spiel ----

    /// <summary>Eine Ansage steigt groß neben dem Stich auf.</summary>
    private void Celebrate(int points)
    {
        if (!Moving)
            return;
        var text = new TextBlock { Text = points.ToString(), FontSize = 80, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("Ink") };
        var plate = new Border { Width = 126, Height = 100, CornerRadius = new(20), Background = (Brush)FindResource("Gold"), Child = new Viewbox { Child = text, Margin = new(10, 0, 10, 6) } };
        Canvas.SetLeft(plate, 655);
        Canvas.SetTop(plate, 215);
        Effects.Children.Add(plate);
        Motion.Rise(plate, () => Effects.Children.Remove(plate));
    }

    /// <summary>Nach einer gewonnenen Partie regnet es Karten.</summary>
    private void RainCards()
    {
        if (!Moving)
            return;
        foreach (var i in Enumerable.Range(0, 20))
        {
            var card = new CardFace(56) { Card = i, Deck = Deck };
            Canvas.SetLeft(card, 20 + Random.Shared.NextDouble() * (TableWidth - 100));
            Canvas.SetTop(card, -110);
            Effects.Children.Add(card);
            Motion.Fall(card, TableHeight + 220, Random.Shared.Next(-300, 300), i * 110, Random.Shared.Next(1700, 2600), () => Effects.Children.Remove(card));
        }
    }
}
