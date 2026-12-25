using System.Diagnostics;

namespace MyOldschoolMail.Core;

public enum SchnapsenLevel { Easy, Medium, Hard }

/// <summary>
/// Die Computerspieler. Sie sehen nur, was auch ein Mensch an ihrem Platz sähe: Für die verdeckten Karten denken sie sich viele
/// mögliche Verteilungen aus, rechnen jede durch und nehmen den im Schnitt besten Zug.
/// </summary>
public sealed class SchnapsenAi(Random random, SchnapsenLevel level = SchnapsenLevel.Hard, int milliseconds = 800)
{
    /// <summary>Wie viele Verteilungen er sich ausdenkt. Auch in der schweren Stufe schaut er nicht in fremde Karten.</summary>
    private readonly int _worlds = level switch { SchnapsenLevel.Easy => 1, SchnapsenLevel.Medium => 6, _ => 60 };

    /// <summary>Wie oft in Prozent er nicht aufpasst und irgendeine erlaubte Karte spielt.</summary>
    private readonly int _careless = level switch { SchnapsenLevel.Easy => 35, SchnapsenLevel.Medium => 10, _ => 0 };

    // ---- Ausspielen ----

    /// <returns>Eine Karte oder −1 = zudrehen.</returns>
    public int ChooseCard(SchnapsenHand hand)
    {
        var moves = Cards.List(hand.Legal());
        if (moves.Count > 1 && random.Next(100) < _careless)
            return moves[random.Next(moves.Count)];
        var mayClose = hand.CanClose;
        if (moves.Count == 1 && !mayClose)
            return moves[0];

        var (sums, closing) = (new double[moves.Count], 0.0);
        var sign = hand.Side(hand.ToMove) == 0 ? 1 : -1;
        var clock = Stopwatch.StartNew();
        var n = 0;
        for (; n < _worlds && (n < 4 || clock.ElapsedMilliseconds < milliseconds); n++)
        {
            var world = Imagine(hand, hand.ToMove);
            for (var i = 0; i < moves.Count; i++)
                sums[i] += sign * After(world, moves[i]);
            if (mayClose)
            {
                var closed = world.Imagine();
                closed.Close();
                closing += sign * Solve(closed);
            }
        }
        var best = Enumerable.Range(0, moves.Count).MaxBy(i => sums[i]);
        // Mit offenen Karten gerechnet sieht Zudrehen leichter aus, als es ist.
        return mayClose && closing / n > sums[best] / n + 0.35 && closing / n > 0.8 ? -1 : moves[best];
    }

    /// <summary>Verteilt alle Karten, die dieser Spieler nicht kennen kann, neu.</summary>
    internal SchnapsenHand Imagine(SchnapsenHand hand, int viewer)
    {
        var hands = new int[hand.Players];
        var need = new int[hand.Players];
        var talon = (int[])hand.Talon.Clone();
        var unknown = Cards.All & ~hand.Played & ~hand.Hands[viewer];
        for (var p = 0; p < hand.Players; p++)
        {
            hands[p] = p == viewer ? hand.Hands[p] : hand.Known[p] & hand.Hands[p];
            unknown &= ~hands[p];
            need[p] = Cards.Count(hand.Hands[p]) - Cards.Count(hands[p]);
        }
        if (viewer == hand.Declarer)
            unknown &= ~hand.Discarded;
        if (hand.TalonLeft > 0)
            unknown &= ~(1 << talon[^1]);

        var cards = Cards.List(unknown).ToArray();
        for (var attempt = 0; ; attempt++)
        {
            random.Shuffle(cards);
            var rest = new List<int>(cards);
            var trial = (int[])hands.Clone();
            var fits = true;
            // Wer am meisten ausgeschlossen hat, bekommt zuerst.
            foreach (var p in Enumerable.Range(0, hand.Players).OrderByDescending(p => Cards.Count(hand.Excluded[p])))
                for (var k = 0; k < need[p] && fits; k++)
                {
                    var i = attempt > 60 ? 0 : rest.FindIndex(c => (hand.Excluded[p] & (1 << c)) == 0);
                    fits = i >= 0;
                    if (!fits)
                        break;
                    trial[p] |= 1 << rest[i];
                    rest.RemoveAt(i);
                }
            if (!fits)
                continue;
            // Was übrig ist, liegt im Talon oder wurde weggelegt.
            for (var i = hand.Drawn; i < talon.Length - 1; i++)
                talon[i] = rest[i - hand.Drawn];
            return hand.Imagine(trial, talon);
        }
    }

    // ---- Durchrechnen mit offenen Karten ----

    private static double After(SchnapsenHand hand, int card)
    {
        var next = hand.Imagine();
        next.Play(card);
        return Solve(next);
    }

    /// <summary>Bestes Ergebnis für den Ansager, wenn alle fehlerlos spielen.</summary>
    internal static double Solve(SchnapsenHand hand)
    {
        var left = 0;
        for (var p = 0; p < hand.Players; p++)
            if (p != hand.SitsOut)
                left += Cards.Count(hand.Hands[p]);
        var depth = !hand.Strict ? 3 : left <= 12 ? 99 : hand.Contract != Contract.Normal ? 9 : 6;
        return Search(hand, double.MinValue, double.MaxValue, depth);
    }

    private static double Search(SchnapsenHand hand, double alpha, double beta, int depth)
    {
        if (hand.Over)
            return Result(hand);
        if (depth == 0)
            return Quick(hand);
        var maximize = hand.Side(hand.ToMove) == 0;
        var best = maximize ? double.MinValue : double.MaxValue;
        foreach (var card in Order(hand))
        {
            var next = hand.Imagine();
            next.Play(card);
            var value = Search(next, alpha, beta, depth - 1);
            if (maximize)
            {
                best = Math.Max(best, value);
                alpha = Math.Max(alpha, best);
            }
            else
            {
                best = Math.Min(best, value);
                beta = Math.Min(beta, best);
            }
            if (alpha >= beta)
                break;
        }
        return best;
    }

    // Bei gleichem Ausgang lieber mehr Augen, sonst spielte der Computer in verlorener Lage planlos.
    private static double Result(SchnapsenHand hand) => hand.Value + (hand.Points[0] - hand.Points[1]) * 0.001;

    /// <summary>Vielversprechendes zuerst, das spart Rechenzeit.</summary>
    private static List<int> Order(SchnapsenHand hand)
    {
        var moves = Cards.List(hand.Legal());
        if (moves.Count > 1)
        {
            var first = Greedy(hand, moves);
            moves.Remove(first);
            moves.Insert(0, first);
        }
        return moves;
    }

    /// <summary>Spielt mit einfachen Faustregeln zu Ende.</summary>
    private static double Quick(SchnapsenHand hand)
    {
        var h = hand.Imagine();
        while (!h.Over)
            h.Play(Greedy(h, Cards.List(h.Legal())));
        return Result(h);
    }

    private static int Greedy(SchnapsenHand hand, List<int> moves)
    {
        if (moves.Count == 1)
            return moves[0];
        var winner = hand.Winning();
        if (hand.Contract == Contract.Bettler)
            return hand.ToMove == hand.Declarer && winner >= 0 ? moves.MaxBy(Cards.Points) : moves.MinBy(Cards.Points);
        if (winner < 0)
        {
            var meld = moves.MaxBy(hand.Meld);
            if (hand.Meld(meld) > 0)
                return meld;
            // Mit Stichzwang hohe Karten ausspielen, vorher kleine.
            return hand.Strict ? moves.MaxBy(c => Cards.Points(c) + (Cards.Suit(c) == hand.Trump ? 3 : 0))
                : moves.MinBy(c => Cards.Points(c) + (Cards.Suit(c) == hand.Trump ? 20 : 0));
        }
        var best = hand.Trick[winner];
        bool Wins(int c) => Cards.Suit(c) == Cards.Suit(best) ? Cards.Points(c) > Cards.Points(best) : Cards.Suit(c) == hand.Trump;
        if (hand.Side(winner) == hand.Side(hand.ToMove))
            return moves.MaxBy(c => Wins(c) ? -1 : Cards.Points(c));
        var stake = Cards.Points(best);
        return moves.MaxBy(c => Wins(c)
            ? 100 + (Cards.Suit(c) == hand.Trump ? stake >= 10 || hand.Strict ? -Cards.Points(c) : -200 : Cards.Points(c))
            : -Cards.Points(c) - (Cards.Suit(c) == hand.Trump ? 10 : 0));
    }

    // ---- Ansagen ----

    /// <summary>Trumpf nach den ersten drei Karten.</summary>
    /// <returns>Die Farbe oder 4 = aufschlagen.</returns>
    public int ChooseTrump(int cards)
    {
        double Worth(int suit)
        {
            var own = cards & Cards.SuitMask(suit);
            var pair = 3 << (suit * 5 + 1);
            return Cards.Count(own) * 6 + Cards.List(own).Sum(Cards.Points) * 0.5 + ((own & pair) == pair ? 12 : 0);
        }
        var best = Enumerable.Range(0, Cards.Suits).MaxBy(Worth);
        return Worth(best) < 8 ? 4 : best;
    }

    /// <summary>Wie oft der Ansager gewinnt, aus der Sicht eines Spielers geschätzt.</summary>
    /// <param name="start">Baut das Spiel aus den gedachten Karten auf.</param>
    public double Chance(int viewer, int[] sizes, int own, int[] fixedCards, Func<int[], int[], SchnapsenHand> start)
    {
        var won = 0;
        var total = Math.Max(8, _worlds);
        var clock = Stopwatch.StartNew();
        var n = 0;
        for (; n < total && (n < 5 || clock.ElapsedMilliseconds < milliseconds / 2); n++)
        {
            var known = own;
            foreach (var f in fixedCards)
                known |= f;
            var cards = Cards.List(Cards.All & ~known).ToArray();
            random.Shuffle(cards);
            var hands = new int[sizes.Length];
            var next = 0;
            for (var p = 0; p < sizes.Length; p++)
            {
                hands[p] = p == viewer ? own : fixedCards[p];
                while (Cards.Count(hands[p]) < sizes[p])
                    hands[p] |= 1 << cards[next++];
            }
            var hand = start(hands, cards[next..]);
            if (hand.Over ? hand.Value > 0 : Solve(hand.Imagine()) > 0.5)
                won++;
        }
        return (double)won / n;
    }

    /// <summary>Zu dritt: welche zwei der acht Karten weggelegt werden.</summary>
    public static int ChooseDiscard(int cards, Contract contract, int trump)
    {
        double Keep(int c)
        {
            var pair = 3 << (Cards.Suit(c) * 5 + 1);
            var isTrump = Cards.Suit(c) == trump;
            return contract switch
            {
                Contract.Bettler => -Cards.Rank(c) - (Cards.Count(cards & Cards.SuitMask(Cards.Suit(c))) == 1 ? 0.5 : 0),
                Contract.Zehnergang => (Cards.Rank(c) + 1) % 5 * 3 + Cards.Count(cards & Cards.SuitMask(Cards.Suit(c))) * 2,
                Contract.Gang => Cards.Rank(c) * 3 + Cards.Count(cards & Cards.SuitMask(Cards.Suit(c))) * 2,
                _ => Cards.Points(c) + (isTrump ? 15 : 0) + ((cards & pair) == pair && (pair & (1 << c)) != 0 ? 14 : 0)
                    + (Cards.Rank(c) == Cards.Ten && (cards & (1 << (c + 1))) == 0 ? -2 : 0),
            };
        }
        return Cards.List(cards).OrderBy(Keep).Take(2).Sum(c => 1 << c);
    }
}
