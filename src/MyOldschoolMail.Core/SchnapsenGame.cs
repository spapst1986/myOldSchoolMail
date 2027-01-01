using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyOldschoolMail.Core;

/// <summary>Die Hausregeln von der Einrichtungsseite.</summary>
public sealed record SchnapsenRules
{
    /// <summary>2 = Schnapsen, 3 = Dreierschnapsen, 4 = Bauernschnapsen.</summary>
    public int Players { get; init; } = 4;
    public bool Bettler { get; init; } = true;
    public int BettlerPoints { get; init; } = 4;

    /// <summary>Zu viert spielt der Partner beim Bettler nicht mit.</summary>
    public bool PartnerSitsOut { get; init; } = true;

    /// <summary>Zu dritt darf man die zwei Karten auch beim Bettler tauschen.</summary>
    public bool BettlerWithTalon { get; init; }
    public bool Schnapser { get; init; } = true;
    public bool Gang { get; init; } = true;
    public bool Zehnergang { get; init; } = true;
    public bool Bauernschnapser { get; init; } = true;

    /// <summary>Kontraschnapser und Kontrabauernschnapser der Gegner.</summary>
    public bool Against { get; init; } = true;

    /// <summary>Farbenring und Herrenschnapser: fünf Karten einer Farbe gewinnen ohne Spiel.</summary>
    public bool Rings { get; init; } = true;
    public bool Kontra { get; init; } = true;

    /// <summary>Zu zweit darf man auch noch zudrehen, wenn nur eine verdeckte Karte und der Trumpf da sind.</summary>
    public bool CloseLate { get; init; }

    /// <summary>Wer ohne Punkt verliert, bekommt zwei Bummerl.</summary>
    public bool Schneider { get; init; } = true;

    public int Target => Players == 2 ? 7 : 24;

    public int Points(Contract contract) => contract switch
    {
        Contract.Bettler => BettlerPoints,
        Contract.Schnapser => 6,
        Contract.Gang => 9,
        Contract.Zehnergang => 10,
        Contract.Kontraschnapser or Contract.Bauernschnapser => 12,
        Contract.Farbenring => 18,
        Contract.Kontrabauernschnapser or Contract.Herrenschnapser => 24,
        _ => 0,
    };
}

/// <summary>Das Kartenbild. Die beiden doppeldeutschen haben dieselben Zeichnungen und unterscheiden sich nur in D und B oder O und U.</summary>
public enum CardDeck { German, GermanOberUnter, French }

/// <summary>Worauf gespielt wird.</summary>
public enum SchnapsenTable { Felt, Wood, LightMarble, DarkMarble, Green, Blue, Red, Violet, Brown, Gray }

/// <summary>Alles von der Einrichtungsseite. Karten, Spielstärke und Pause wirken sofort, die Regeln ab der nächsten Partie.</summary>
public sealed record SchnapsenOptions
{
    public SchnapsenRules Rules { get; init; } = new();

    /// <summary>Doppeldeutsche statt französischer Karten.</summary>
    public bool GermanCards { get; init; } = true;

    /// <summary>Auf den doppeldeutschen Karten Ober und Unter statt Dame und Bube.</summary>
    public bool OberAndUnter { get; init; }

    [JsonIgnore]
    public CardDeck Deck => !GermanCards ? CardDeck.French : OberAndUnter ? CardDeck.GermanOberUnter : CardDeck.German;

    public SchnapsenLevel Level { get; init; } = SchnapsenLevel.Medium;

    /// <summary>Nach jedem Stich auf einen Klick warten.</summary>
    public bool WaitAfterTrick { get; init; }

    /// <summary>Den ersten Stich der Gegenseite darf man ansehen, die eigenen immer.</summary>
    public bool SeeFirstTrick { get; init; }

    /// <summary>Eigene Namen der drei Mitspieler, leer = der übliche.</summary>
    public string[] Names { get; init; } = ["", "", ""];

    /// <summary>Das eigene Bild des Benutzers statt eines mitgelieferten.</summary>
    public const string OwnFace = "own";

    /// <summary>Je Spieler das Bild über dem Namen: „avatar-…“ aus Cards.xaml ohne den Anfang oder <see cref="OwnFace"/>.</summary>
    public string[] Faces { get; init; } = ["n", "w1", "m1", "w3"];

    public SchnapsenTable Table { get; init; }

    /// <summary>Karten fliegen sichtbar von Platz zu Platz.</summary>
    public bool Animate { get; init; } = true;

    /// <summary>Zu zweit wartet das Spiel nach dem Stich, bis man selbst vom Stapel abhebt.</summary>
    public bool DrawByHand { get; init; } = true;

    public string Save() => JsonSerializer.Serialize(this);

    public static SchnapsenOptions Load(string? json)
    {
        try
        {
            return string.IsNullOrEmpty(json) ? new() : JsonSerializer.Deserialize<SchnapsenOptions>(json) is { Rules.Players: >= 2 and <= 4, Names: [not null, not null, not null], Faces: [not null, not null, not null, not null] } o ? o : new();
        }
        catch (JsonException)
        {
            return new();
        }
    }
}

public enum SchnapsenPhase { Trump, Bid, Discard, Kontra, Play, HandOver, GameOver }

/// <summary>Trump: Farbe oder 4 = aufschlagen. Bid: Spielart, 0 = weiter. Discard: Karten als Bits. Kontra: 1 = ja.</summary>
public enum SchnapsenMove { Trump, Bid, Discard, Kontra, Play, Close, Exchange, NextHand }

public readonly record struct SchnapsenAction(SchnapsenMove Move, int Value = 0);

/// <summary>
/// Eine Partie bis zum Bummerl. Gespeichert werden nur Startzahl und Züge; beim Laden wird alles noch einmal nachgespielt.
/// Spieler 0 ist der Mensch, die anderen sitzen der Reihe nach daneben; zu viert ist 2 sein Partner.
/// </summary>
public sealed class SchnapsenGame
{
    private sealed record Saved(SchnapsenRules Rules, int Seed, int[] Actions);

    private readonly int _seed;
    private readonly List<int> _actions = [];
    private readonly Random _random;
    private int[] _deck = [];
    private int[] _hands = [];
    private int[] _talon = [];
    private int _passed;
    private int _asked;

    public SchnapsenRules Rules { get; }
    public int Players => Rules.Players;
    public SchnapsenPhase Phase { get; private set; }

    /// <summary>Wer etwas tun muss.</summary>
    public int ToAct { get; private set; }
    public int Dealer { get; private set; }

    /// <summary>Sagt den Trumpf an und spielt meistens aus.</summary>
    public int Forehand => (Dealer + 1) % Players;

    /// <summary>−1 = noch nicht bestimmt.</summary>
    public int Trump { get; private set; } = -1;

    /// <summary>Beim Aufschlagen die gezeigte Karte, sonst −1.</summary>
    public int Turned { get; private set; } = -1;
    public Contract Contract { get; private set; }
    public int Declarer { get; private set; }

    /// <summary>1, mit Kontra 2, mit Rekontra 4.</summary>
    public int Factor { get; private set; } = 1;
    public SchnapsenHand? Hand { get; private set; }

    /// <summary>Punkte je Partei: zu viert 0 = Sie und Ihr Partner, sonst je Spieler.</summary>
    public int[] Scores { get; }

    /// <summary>Wie das letzte Spiel für den Ansager ausging.</summary>
    public int LastValue { get; private set; }

    public SchnapsenGame(SchnapsenRules rules, int seed)
    {
        (Rules, _seed, _random) = (rules, seed, new Random(seed));
        Scores = new int[rules.Players == 4 ? 2 : rules.Players];
        Dealer = _random.Next(Players);
        Deal();
    }

    public int Party(int player) => Players == 4 ? player % 2 : player;

    // ---- Speichern ----

    public string Save() => JsonSerializer.Serialize(new Saved(Rules, _seed, [.. _actions]));

    public static SchnapsenGame? Load(string? json)
    {
        try
        {
            if (string.IsNullOrEmpty(json) || JsonSerializer.Deserialize<Saved>(json) is not { Rules: { Players: >= 2 and <= 4 } rules, Actions: { } actions } s)
                return null;
            var game = new SchnapsenGame(rules, s.Seed);
            foreach (var a in actions)
                game.Apply(new((SchnapsenMove)(a >> 24), a & 0xFFFFFF));
            return game;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    // ---- Geben ----

    private int Take(int count)
    {
        var mask = _deck[..count].Sum(c => 1 << c);
        _deck = _deck[count..];
        return mask;
    }

    private void Deal()
    {
        _deck = [.. Enumerable.Range(0, 20)];
        _random.Shuffle(_deck);
        (Hand, Trump, Turned, Contract, Factor, _passed, _talon) = (null, -1, -1, Contract.Normal, 1, 0, []);
        Declarer = ToAct = Forehand;
        // Zuerst bekommt jeder drei Karten.
        _hands = [.. Enumerable.Range(0, Players).Select(_ => Take(3))];
        if (Players > 2)
        {
            Phase = SchnapsenPhase.Trump;
            return;
        }
        Trump = Cards.Suit(_deck[0]);
        var open = _deck[0];
        _deck = _deck[1..];
        for (var p = 0; p < 2; p++)
            _hands[p] |= Take(2);
        _talon = [.. _deck, open];
        StartPlay();
    }

    private void DealRest()
    {
        if (Players == 3)
        {
            _talon = _deck[^2..];
            _deck = _deck[..^2];
        }
        for (var p = 0; p < Players; p++)
            _hands[p] |= Take(Players == 3 ? 3 : 2);
    }

    /// <summary>Was ein Spieler gerade auf der Hand hat.</summary>
    public int CardsOf(int player) => Hand?.Hands[player] ?? _hands[player];

    // ---- Ansagen ----

    /// <summary>Ob diese Spielart für den Spieler grundsätzlich in Frage kommt.</summary>
    private bool MayPlay(int player, Contract c)
    {
        var withForehand = Party(player) == Party(Forehand);
        return c switch
        {
            Contract.Normal => false,
            Contract.Bettler => Rules.Bettler,
            Contract.Schnapser => Rules.Schnapser && withForehand,
            Contract.Bauernschnapser => Rules.Bauernschnapser && withForehand,
            Contract.Kontraschnapser or Contract.Kontrabauernschnapser => Rules.Against && !withForehand,
            Contract.Gang => Rules.Gang,
            Contract.Zehnergang => Rules.Zehnergang,
            Contract.Farbenring => Rules.Rings && Players == 4 && Enumerable.Range(0, 4).Any(s => s != Trump && _hands[player] == Cards.SuitMask(s)),
            Contract.Herrenschnapser => Rules.Rings && Players == 4 && player == Forehand && _hands[player] == Cards.SuitMask(Trump),
            _ => false,
        };
    }

    /// <summary>Womit der Spieler am Zug noch überbieten kann.</summary>
    public IReadOnlyList<Contract> Bids()
    {
        if (Phase != SchnapsenPhase.Bid)
            return [];
        var now = Rules.Points(Contract);
        // Bei gleichem Wert gilt, wer näher bei der Vorhand sitzt.
        int Seat(int p) => (p - Forehand + Players) % Players;
        return [.. Enum.GetValues<Contract>().Where(c => MayPlay(ToAct, c)
            && (Rules.Points(c) > now || Rules.Points(c) == now && Contract != Contract.Normal && Seat(ToAct) < Seat(Declarer)))];
    }

    private static bool HasTrump(Contract c) => c is not (Contract.Bettler or Contract.Gang or Contract.Zehnergang or Contract.Farbenring);

    private bool TakesTalon(Contract c) => Players == 3 && (c != Contract.Bettler || Rules.BettlerWithTalon);

    /// <summary>Zu dritt die Karten des Ansagers mit den zwei vom Talon.</summary>
    public int CardsWithTalon => _hands[Declarer] | _talon.Sum(c => 1 << c);

    private int SitsOut(Contract c, int declarer) => Players == 4 && c == Contract.Bettler && Rules.PartnerSitsOut ? declarer ^ 2 : -1;

    // ---- Züge ----

    public void Apply(SchnapsenAction action)
    {
        if (!IsLegal(action))
            throw new InvalidOperationException($"{action} in {Phase}");
        _actions.Add((int)action.Move << 24 | action.Value);
        switch (action.Move)
        {
            case SchnapsenMove.Trump:
                Trump = action.Value;
                if (Trump == 4)
                {
                    // Aufgedeckt wird die erste Karte, die die Vorhand noch bekommt.
                    Turned = _deck[Forehand * (Players == 3 ? 3 : 2)];
                    Trump = Cards.Suit(Turned);
                }
                DealRest();
                Phase = SchnapsenPhase.Bid;
                break;
            case SchnapsenMove.Bid:
                if (action.Value == 0)
                    _passed |= 1 << ToAct;
                else
                    (Contract, Declarer) = ((Contract)action.Value, ToAct);
                NextBidder();
                break;
            case SchnapsenMove.Discard:
                _hands[Declarer] = CardsWithTalon & ~action.Value;
                _talon = [.. Cards.List(action.Value)];
                StartKontra();
                break;
            case SchnapsenMove.Kontra:
                if (action.Value == 1)
                {
                    Factor *= 2;
                    _asked = 0;
                }
                NextKontra();
                break;
            case SchnapsenMove.Play:
                Hand!.Play(action.Value);
                AfterPlay();
                break;
            case SchnapsenMove.Close:
                Hand!.Close();
                break;
            case SchnapsenMove.Exchange:
                Hand!.Exchange();
                break;
            case SchnapsenMove.NextHand:
                Dealer = Forehand;
                Deal();
                break;
        }
    }

    public bool IsLegal(SchnapsenAction a) => a.Move switch
    {
        SchnapsenMove.Trump => Phase == SchnapsenPhase.Trump && a.Value is >= 0 and <= 4,
        SchnapsenMove.Bid => Phase == SchnapsenPhase.Bid && (a.Value == 0 || Bids().Contains((Contract)a.Value)),
        SchnapsenMove.Discard => Phase == SchnapsenPhase.Discard && Cards.Count(a.Value) == 2 && (a.Value & ~CardsWithTalon) == 0,
        SchnapsenMove.Kontra => Phase == SchnapsenPhase.Kontra && a.Value is 0 or 1,
        SchnapsenMove.Play => Phase == SchnapsenPhase.Play && a.Value is >= 0 and < 20 && (Hand!.Legal() & (1 << a.Value)) != 0,
        SchnapsenMove.Close => Phase == SchnapsenPhase.Play && Hand!.CanClose,
        SchnapsenMove.Exchange => Phase == SchnapsenPhase.Play && Hand!.CanExchange,
        SchnapsenMove.NextHand => Phase == SchnapsenPhase.HandOver,
        _ => false,
    };

    private void NextBidder()
    {
        for (var i = 1; i < Players; i++)
        {
            var p = (ToAct + i) % Players;
            if ((_passed & (1 << p)) != 0 || p == Declarer && Contract != Contract.Normal)
                continue;
            ToAct = p;
            return;
        }
        if (Contract is Contract.Farbenring or Contract.Herrenschnapser)
        {
            Score(Rules.Points(Contract));
            return;
        }
        if (TakesTalon(Contract))
            (Phase, ToAct) = (SchnapsenPhase.Discard, Declarer);
        else
            StartKontra();
    }

    private void StartKontra()
    {
        (Phase, _asked) = (SchnapsenPhase.Kontra, 0);
        NextKontra();
    }

    /// <summary>Fragt zuerst die Gegner des Ansagers, nach einem Kontra ihn und seinen Partner.</summary>
    private void NextKontra()
    {
        if (Rules.Kontra && Factor < 4)
            for (var i = 0; i < Players; i++)
            {
                var p = (Forehand + i) % Players;
                if ((_asked & (1 << p)) != 0 || p == SitsOut(Contract, Declarer) || Friends(p, Declarer) != (Factor == 2))
                    continue;
                _asked |= 1 << p;
                ToAct = p;
                return;
            }
        StartPlay();
    }

    private bool Friends(int a, int b) => a == b || Players == 4 && Party(a) == Party(b);

    private SchnapsenHand NewHand(Contract c, int declarer, int[] hands, int[]? talon = null, int discarded = 0) => new(Players, c, declarer,
        HasTrump(c) ? Trump : -1, HasTrump(c) ? Forehand : declarer, hands, talon, discarded, SitsOut(c, declarer), Rules.Points(c), Rules.CloseLate);

    private void StartPlay()
    {
        Hand = Players == 3 ? NewHand(Contract, Declarer, _hands, null, TakesTalon(Contract) ? _talon.Sum(c => 1 << c) : 0)
            : NewHand(Contract, Declarer, _hands, _talon);
        Phase = SchnapsenPhase.Play;
        ToAct = Hand.ToMove;
    }

    private void AfterPlay()
    {
        if (Hand!.Over)
            Score(Hand.Value);
        else
            ToAct = Hand.ToMove;
    }

    private void Score(int value)
    {
        LastValue = value * Factor;
        // Zu dritt bekommen beide Gegner die Punkte, wenn der Ansager verliert.
        for (var party = 0; party < Scores.Length; party++)
            if (party == Party(Declarer) == LastValue > 0)
                Scores[party] += Math.Abs(LastValue);
        ToAct = 0;
        Phase = Scores.Max() >= Rules.Target ? SchnapsenPhase.GameOver : SchnapsenPhase.HandOver;
    }

    // ---- Ergebnis ----

    public bool HumanWon => Scores[0] >= Rules.Target;

    /// <summary>Bummerl für den Verlierer; zu dritt trifft es den mit den wenigsten Punkten.</summary>
    public int BummerlOf(int party) => Phase != SchnapsenPhase.GameOver || Scores[party] >= Rules.Target || Scores[party] > Scores.Min() ? 0
        : Rules.Schneider && Scores[party] == 0 ? 2 : 1;

    // ---- Computerspieler ----

    /// <summary>Was der Computer am Zug tun würde. Verändert nichts und darf im Hintergrund laufen.</summary>
    public SchnapsenAction Think(SchnapsenAi ai)
    {
        switch (Phase)
        {
            case SchnapsenPhase.Trump:
                return new(SchnapsenMove.Trump, ai.ChooseTrump(_hands[ToAct]));
            case SchnapsenPhase.Bid:
                return new(SchnapsenMove.Bid, (int)ThinkBid(ai));
            case SchnapsenPhase.Discard:
                return new(SchnapsenMove.Discard, SchnapsenAi.ChooseDiscard(CardsWithTalon, Contract, HasTrump(Contract) ? Trump : -1));
            case SchnapsenPhase.Kontra:
                return new(SchnapsenMove.Kontra, ThinkKontra(ai) ? 1 : 0);
            case SchnapsenPhase.Play:
                if (Hand!.CanExchange)
                    return new(SchnapsenMove.Exchange);
                var card = ai.ChooseCard(Hand);
                return card < 0 ? new(SchnapsenMove.Close) : new(SchnapsenMove.Play, card);
            default:
                throw new InvalidOperationException(Phase.ToString());
        }
    }

    private bool ThinkKontra(SchnapsenAi ai)
    {
        if (Friends(ToAct, Declarer))
            return Chance(ai, ToAct, Contract, Declarer) > 0.85;
        if (Contract == Contract.Normal)
            return Chance(ai, ToAct, Contract, Declarer) < 0.15;
        // Wer mehr ansagt, hat gute Karten; zufällig gedachte Karten wären dafür kein Maßstab.
        var trumps = _hands[ToAct] & Cards.SuitMask(Trump);
        return HasTrump(Contract) && Cards.Count(trumps) >= 3 && (trumps & (1 << Cards.Of(Trump, Cards.Ace))) != 0;
    }

    private Contract ThinkBid(SchnapsenAi ai)
    {
        var bids = Bids();
        if (bids.FirstOrDefault(b => b is Contract.Herrenschnapser or Contract.Farbenring) is var ring && ring != Contract.Normal)
            return ring;
        // Den eigenen Partner überbietet man nur mit einem fast sicheren Spiel.
        var least = Contract != Contract.Normal && Friends(ToAct, Declarer) ? 0.95 : 0.8;
        return bids.Where(b => WorthALook(_hands[ToAct], b)).Select(b => (Bid: b, Chance: Chance(ai, ToAct, b, ToAct)))
            .Where(b => b.Chance >= least).OrderByDescending(b => Rules.Points(b.Bid) * (2 * b.Chance - 1)).Select(b => b.Bid).FirstOrDefault();
    }

    /// <summary>Aussichtsloses nicht erst durchrechnen.</summary>
    private bool WorthALook(int hand, Contract c)
    {
        var high = Cards.List(hand).Count(k => Cards.Rank(k) >= Cards.Ten);
        var trumps = Cards.Count(hand & Cards.SuitMask(Trump));
        return c switch
        {
            Contract.Bettler => high <= 1,
            Contract.Gang or Contract.Zehnergang => high >= 2,
            _ => trumps >= 2,
        };
    }

    private double Chance(SchnapsenAi ai, int viewer, Contract contract, int declarer)
    {
        var known = new int[Players];
        if (Turned >= 0 && viewer != Forehand)
            known[Forehand] = 1 << Turned;
        var takes = Phase == SchnapsenPhase.Bid && TakesTalon(contract);
        return ai.Chance(viewer, [.. _hands.Select(Cards.Count)], _hands[viewer], known, (hands, rest) =>
        {
            if (!takes)
                return NewHand(contract, declarer, hands);
            var all = hands[declarer] | rest.Sum(c => 1 << c);
            var away = SchnapsenAi.ChooseDiscard(all, contract, HasTrump(contract) ? Trump : -1);
            hands[declarer] = all & ~away;
            return NewHand(contract, declarer, hands, null, away);
        });
    }
}

/// <param name="Bummerl">Wie viele Bummerl man selbst bekommen hat.</param>
public sealed record SchnapsenStatistics(int Players, int Played, int Won, int Bummerl);
