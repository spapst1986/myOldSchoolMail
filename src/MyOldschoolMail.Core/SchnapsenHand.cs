using System.Numerics;

namespace MyOldschoolMail.Core;

public enum Contract { Normal, Bettler, Schnapser, Gang, Zehnergang, Kontraschnapser, Bauernschnapser, Farbenring, Kontrabauernschnapser, Herrenschnapser }

/// <summary>Ein fertiger Stich: je Spieler die Karte, −1 = hat ausgesetzt.</summary>
public sealed record WonTrick(int Winner, int[] Cards);

/// <summary>Karten sind Zahlen von 0 bis 19: Farbe × 5 + Rang. Mengen von Karten sind Bits.</summary>
public static class Cards
{
    public const int Unter = 0, Ober = 1, King = 2, Ten = 3, Ace = 4, All = (1 << 20) - 1;

    /// <summary>Eichel/Treff, Laub/Pik, Herz, Schellen/Karo.</summary>
    public const int Suits = 4;

    private static readonly int[] PointsOf = [2, 3, 4, 10, 11];

    public static int Suit(int card) => card / 5;
    public static int Rank(int card) => card % 5;
    public static int Of(int suit, int rank) => suit * 5 + rank;
    public static int Points(int card) => PointsOf[card % 5];
    public static int SuitMask(int suit) => 31 << (suit * 5);
    public static int Count(int mask) => BitOperations.PopCount((uint)mask);

    public static List<int> List(int mask)
    {
        var result = new List<int>(6);
        for (; mask != 0; mask &= mask - 1)
            result.Add(BitOperations.TrailingZeroCount(mask));
        return result;
    }
}

/// <summary>Das Ausspielen eines Blattes für zwei, drei oder vier Spieler. Kennt nur die Kartenregeln, nicht Ansagen und Punktestand.</summary>
public sealed class SchnapsenHand
{
    public int Players { get; }
    public Contract Contract { get; }
    public int Declarer { get; }

    /// <summary>−1 = kein Trumpf.</summary>
    public int Trump { get; }

    /// <summary>Was der Ansager gewinnt oder verliert; beim normalen Spiel unbenutzt.</summary>
    public int Stake { get; }

    /// <summary>Setzt aus, z. B. der Partner beim Bettler; −1 = niemand.</summary>
    public int SitsOut { get; }

    public int[] Hands { get; private init; }

    /// <summary>Zu zweit: der Reihe nach zu ziehen, zuletzt die offene Trumpfkarte.</summary>
    public int[] Talon { get; private init; }
    public int Drawn { get; private set; }

    /// <summary>Zu dritt: die zwei weggelegten Karten.</summary>
    public int Discarded { get; }

    public int ToMove { get; private set; }
    public int Leader { get; private set; }

    /// <summary>Je Spieler die Karte im laufenden Stich, −1 = noch keine.</summary>
    public int[] Trick { get; private init; }
    public int[] LastTrick { get; private set; } = [];
    public int LastWinner { get; private set; } = -1;
    public int TricksDone { get; private set; }

    /// <summary>Alle Stiche der Reihe nach, nur zum Ansehen; beim Vorausdenken leer.</summary>
    public List<WonTrick> Won { get; } = [];

    /// <summary>Seite 0 ist der Ansager mit seinem Partner.</summary>
    public int[] Points { get; private init; } = new int[2];
    public int[] Tricks { get; private init; } = new int[2];
    public int Played { get; private set; }

    /// <summary>20 oder 40, wenn die letzte Karte eine Ansage war.</summary>
    public int LastMeld { get; private set; }

    public int ClosedBy { get; private set; } = -1;
    private int _closedOpponentPoints, _closedOpponentTricks;

    public bool Over { get; private set; }

    /// <summary>Spielpunkte, positiv für den Ansager.</summary>
    public int Value { get; private set; }

    /// <summary>Was alle wissen: Karten, die ein Spieler sicher hat oder sicher nicht hat.</summary>
    public int[] Known { get; private init; }
    public int[] Excluded { get; private init; }

    /// <summary>Je Seite die offenen Karten im Stichstapel: eine für jede Ansage, als Merker.</summary>
    public List<int>[] Open { get; } = [[], []];
    /// <summary>Je Seite die angesagten Karten, für die noch ein Stich fehlt.</summary>
    private readonly List<int>[] _toOpen = [[], []];
    private bool _searching;
    private readonly bool _closeLate;

    public SchnapsenHand(int players, Contract contract, int declarer, int trump, int leader, int[] hands, int[]? talon = null,
        int discarded = 0, int sitsOut = -1, int stake = 0, bool closeLate = false)
    {
        _closeLate = closeLate;
        (Players, Contract, Declarer, Trump, Stake, SitsOut, Discarded) = (players, contract, declarer, trump, stake, sitsOut, discarded);
        (Hands, Talon) = ((int[])hands.Clone(), talon == null ? [] : (int[])talon.Clone());
        Trick = [.. Enumerable.Repeat(-1, players)];
        (Known, Excluded) = (new int[players], new int[players]);
        Leader = ToMove = leader == sitsOut ? Next(leader) : leader;
    }

    private SchnapsenHand(SchnapsenHand h, int[]? hands, int[]? talon)
    {
        (Players, Contract, Declarer, Trump, Stake, SitsOut, Discarded) = (h.Players, h.Contract, h.Declarer, h.Trump, h.Stake, h.SitsOut, h.Discarded);
        (Hands, Talon, Drawn) = (hands ?? (int[])h.Hands.Clone(), talon ?? h.Talon, h.Drawn);
        _closeLate = h._closeLate;
        (ToMove, Leader, Trick, TricksDone) = (h.ToMove, h.Leader, (int[])h.Trick.Clone(), h.TricksDone);
        (Points, Tricks, Played) = ([h.Points[0], h.Points[1]], [h.Tricks[0], h.Tricks[1]], h.Played);
        (ClosedBy, _closedOpponentPoints, _closedOpponentTricks) = (h.ClosedBy, h._closedOpponentPoints, h._closedOpponentTricks);
        (Over, Value, Known, Excluded, _searching) = (h.Over, h.Value, h.Known, h.Excluded, true);
    }

    /// <summary>Eine Kopie zum Vorausdenken, auf Wunsch mit anders verteilten Karten.</summary>
    public SchnapsenHand Imagine(int[]? hands = null, int[]? talon = null) => new(this, hands, talon);

    public int Side(int player) => player == Declarer || Players == 4 && (player ^ Declarer) == 2 ? 0 : 1;

    public int TalonLeft => Players == 2 ? Talon.Length - Drawn : 0;

    /// <summary>Farb- und Stichzwang; zu zweit erst ohne Talon.</summary>
    public bool Strict => ClosedBy >= 0 || TalonLeft == 0;

    private bool AlwaysAllTricks => Contract is Contract.Gang or Contract.Zehnergang or Contract.Bauernschnapser or Contract.Kontrabauernschnapser;
    private bool IsSchnapser => Contract is Contract.Schnapser or Contract.Kontraschnapser;

    private int Next(int player)
    {
        do
            player = (player + 1) % Players;
        while (player == SitsOut);
        return player;
    }

    // Beim Zehnergang sticht der Zehner das Ass.
    private int Strength(int card) => Contract == Contract.Zehnergang ? (Cards.Rank(card) + 1) % 5 : Cards.Rank(card);

    private bool Beats(int card, int other) => Cards.Suit(card) == Cards.Suit(other) ? Strength(card) > Strength(other) : Cards.Suit(card) == Trump;

    /// <summary>Wer im laufenden Stich vorne liegt, −1 = noch keine Karte.</summary>
    public int Winning()
    {
        if (Trick[Leader] < 0)
            return -1;
        var best = Leader;
        for (var p = 0; p < Players; p++)
            if (Trick[p] >= 0 && Beats(Trick[p], Trick[best]))
                best = p;
        return best;
    }

    /// <summary>Die erlaubten Karten des Spielers am Zug.</summary>
    public int Legal()
    {
        var hand = Hands[ToMove];
        var winner = Winning();
        if (winner < 0 || !Strict)
            return hand;
        var best = Trick[winner];
        var suit = hand & Cards.SuitMask(Cards.Suit(Trick[Leader]));
        if (suit == 0 && Trump >= 0)
            suit = hand & Cards.SuitMask(Trump);
        if (suit == 0)
            return hand;
        var higher = Higher(suit, best);
        return higher != 0 ? higher : suit;
    }

    private int Higher(int cards, int than)
    {
        var result = 0;
        foreach (var c in Cards.List(cards))
            if (Beats(c, than))
                result |= 1 << c;
        return result;
    }

    /// <summary>20 oder 40, wenn diese Karte beim Ausspielen eine Ansage wäre.</summary>
    public int Meld(int card)
    {
        if (Trick[Leader] >= 0 || Contract != Contract.Normal && !IsSchnapser || Cards.Rank(card) is not (Cards.Ober or Cards.King))
            return 0;
        var pair = 3 << (Cards.Suit(card) * 5 + 1);
        return (Hands[ToMove] & pair) != pair ? 0 : Cards.Suit(card) == Trump ? 40 : 20;
    }

    public void Play(int card)
    {
        var (player, side) = (ToMove, Side(ToMove));
        if (!_searching)
            Learn(player, card);
        LastMeld = Meld(card);
        Hands[player] &= ~(1 << card);
        Trick[player] = card;
        Played |= 1 << card;
        if (LastMeld > 0)
        {
            Points[side] += LastMeld;
            if (!_searching)
            {
                Known[player] |= 1 << (Cards.Suit(card) * 5 + Cards.King + Cards.Ober - Cards.Rank(card));
                if (Won.Any(t => Side(t.Winner) == side))
                    OpenCard(side, card);
                else
                    _toOpen[side].Add(card);
            }
            // Beim Schnapser zählt nur, was der Ansager selbst ansagt.
            if (Points[side] >= 66 && Tricks[side] > 0 && (!IsSchnapser || player == Declarer))
            {
                Finish(side);
                return;
            }
        }
        ToMove = Next(player);
        if (Trick[ToMove] >= 0)
            EndTrick();
    }

    /// <summary>Wer nicht bedient oder nicht sticht, verrät, was er nicht hat.</summary>
    private void Learn(int player, int card)
    {
        Known[player] &= ~(1 << card);
        var winner = Winning();
        if (winner < 0 || !Strict)
            return;
        var (lead, best) = (Cards.Suit(Trick[Leader]), Trick[winner]);
        if (Cards.Suit(card) != lead)
        {
            Excluded[player] |= Cards.SuitMask(lead);
            if (Trump >= 0 && Cards.Suit(card) != Trump)
                Excluded[player] |= Cards.SuitMask(Trump);
        }
        if (!Beats(card, best))
            Excluded[player] |= Higher(Cards.SuitMask(Cards.Suit(card)), best);
    }

    /// <summary>Dreht im Stichstapel eine Karte auf: die angesagte, wenn sie im letzten Stich liegt, sonst eine andere daraus.</summary>
    private void OpenCard(int side, int melded)
    {
        var cards = Won.Where(t => Side(t.Winner) == side).Reverse().SelectMany(t => t.Cards.Prepend(t.Cards[t.Winner]));
        Open[side].Add(LastTrick.Contains(melded) ? melded : cards.First(c => c >= 0 && !Open[side].Contains(c)));
    }

    private void EndTrick()
    {
        var winner = Winning();
        var side = Side(winner);
        for (var p = 0; p < Players; p++)
            if (Trick[p] >= 0)
                Points[side] += Cards.Points(Trick[p]);
        if (!_searching)
        {
            LastTrick = (int[])Trick.Clone();
            Won.Add(new(winner, LastTrick));
            foreach (var melded in _toOpen[side])
                OpenCard(side, melded);
            _toOpen[side].Clear();
        }
        Array.Fill(Trick, -1);
        Tricks[side]++;
        TricksDone++;
        LastWinner = Leader = ToMove = winner;

        if (Contract == Contract.Bettler)
        {
            if (winner == Declarer)
                Finish(1);
            else if (Hands[winner] == 0)
                Finish(0);
            return;
        }
        if (AlwaysAllTricks)
        {
            if (winner != Declarer)
                Finish(1);
            else if (Hands[winner] == 0)
                Finish(0);
            return;
        }
        if (IsSchnapser)
        {
            if (winner != Declarer)
                Finish(1);
            else if (Points[0] >= 66)
                Finish(0);
            else if (TricksDone == (Players == 3 ? 4 : 3))
                Finish(1);
            return;
        }

        if (Points[side] >= 66)
            Finish(side);
        else if (TalonLeft > 0 && ClosedBy < 0)
            Draw(winner);
        else if (Hands[winner] == 0)
        {
            // Wer zugedreht hat, muss 66 erreichen; sonst entscheidet der letzte Stich.
            if (ClosedBy >= 0)
                Finish(1 - Side(ClosedBy));
            else
                (Over, Value) = (true, side == 0 ? 1 : -1);
        }
    }

    private void Draw(int winner)
    {
        foreach (var p in new[] { winner, 1 - winner })
        {
            var card = Talon[Drawn++];
            Hands[p] |= 1 << card;
            // Die offene Trumpfkarte haben beide gesehen.
            if (Drawn == Talon.Length && !_searching)
                Known[p] |= 1 << card;
        }
        if (!_searching)
            Array.Clear(Excluded);
    }

    private void Finish(int side)
    {
        Over = true;
        if (Contract != Contract.Normal)
        {
            Value = side == 0 ? Stake : -Stake;
            return;
        }
        var (points, tricks) = (Points[1 - side], Tricks[1 - side]);
        int value;
        if (ClosedBy >= 0 && Side(ClosedBy) == side)
            value = _closedOpponentTricks == 0 ? 3 : _closedOpponentPoints < 33 ? 2 : 1;
        else if (ClosedBy >= 0)
            value = _closedOpponentTricks == 0 ? 3 : 2;
        else
            value = tricks == 0 ? 3 : points < 33 ? 2 : 1;
        Value = side == 0 ? value : -value;
    }

    // ---- Nur zu zweit ----

    private bool OnLead => Players == 2 && !Over && Trick[Leader] < 0 && ClosedBy < 0;

    /// <summary>Zudrehen: Es wird nicht mehr nachgezogen.</summary>
    /// <summary>Üblich sind mindestens drei Karten im Talon, als Hausregel geht es bis zur letzten verdeckten.</summary>
    public bool CanClose => OnLead && TalonLeft >= (_closeLate ? 2 : 3);

    public bool CanExchange => OnLead && TalonLeft > 2 && (Hands[ToMove] & (1 << Cards.Of(Trump, Cards.Unter))) != 0;

    public void Close()
    {
        ClosedBy = ToMove;
        var other = 1 - Side(ToMove);
        (_closedOpponentPoints, _closedOpponentTricks) = (Points[other], Tricks[other]);
    }

    /// <summary>Tauscht den Trumpf-Unter gegen die offene Trumpfkarte.</summary>
    public void Exchange()
    {
        var (unter, open) = (Cards.Of(Trump, Cards.Unter), Talon[^1]);
        Hands[ToMove] ^= 1 << unter | 1 << open;
        Talon[^1] = unter;
        Known[ToMove] = Known[ToMove] & ~(1 << unter) | 1 << open;
    }
}
