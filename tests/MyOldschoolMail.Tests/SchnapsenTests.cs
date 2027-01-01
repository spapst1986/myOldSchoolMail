using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

public sealed class SchnapsenTests : IDisposable
{
    private const int Eichel = 0, Laub = 1, Herz = 2, Schellen = 3;
    private readonly TempStore _t = new();

    public void Dispose() => _t.Dispose();

    private static int C(int suit, int rank) => Cards.Of(suit, rank);
    private static int Hand(params int[] cards) => cards.Sum(c => 1 << c);

    private static void Play(SchnapsenHand h, params int[] cards)
    {
        foreach (var c in cards)
        {
            Assert.True((h.Legal() & (1 << c)) != 0, $"Karte {c} nicht erlaubt");
            h.Play(c);
        }
    }

    private static SchnapsenAi Ai(int seed, SchnapsenLevel level = SchnapsenLevel.Medium) => new(new Random(seed), level, 60_000);

    // ---- Kartenregeln ----

    [Fact]
    public void Suit_must_be_followed_higher_then_trumped()
    {
        var all = new[] { Hand(C(Herz, Cards.King), C(Eichel, Cards.Ace)), Hand(C(Herz, Cards.Unter), C(Herz, Cards.Ten), C(Laub, Cards.Ace)),
            Hand(C(Schellen, Cards.Ace), C(Laub, Cards.Unter)), Hand(C(Herz, Cards.Ober), C(Laub, Cards.King)) };
        var h = new SchnapsenHand(4, Contract.Normal, 0, Laub, 0, all);
        h.Play(C(Herz, Cards.King));
        // Höher bedienen
        Assert.Equal(Hand(C(Herz, Cards.Ten)), h.Legal());
        h.Play(C(Herz, Cards.Ten));
        // Keine Farbe: stechen
        Assert.Equal(Hand(C(Laub, Cards.Unter)), h.Legal());
        h.Play(C(Laub, Cards.Unter));
        // Farbe bedienen, auch wenn schon gestochen ist
        Assert.Equal(Hand(C(Herz, Cards.Ober)), h.Legal());
        h.Play(C(Herz, Cards.Ober));
        Assert.Equal((2, 2), (h.LastWinner, h.ToMove));
        Assert.Equal(4 + 10 + 2 + 3, h.Points[0]);
    }

    [Fact]
    public void Forty_counts_only_with_a_trick_and_ends_the_game_at_66()
    {
        // Ansage vor dem ersten Stich, der dann verloren geht: zählt nicht.
        var h = new SchnapsenHand(2, Contract.Normal, 0, Herz, 0,
            [Hand(C(Herz, Cards.King), C(Herz, Cards.Ober), C(Eichel, Cards.Ace)), Hand(C(Herz, Cards.Ace), C(Eichel, Cards.Ten), C(Laub, Cards.Ace))]);
        Play(h, C(Herz, Cards.Ober));
        Assert.Equal(40, h.LastMeld);
        Assert.False(h.Over);
        Play(h, C(Herz, Cards.Ace));
        Assert.Equal((1, 14), (h.LastWinner, h.Points[1]));

        // Mit einem Stich beendet die Ansage das Spiel sofort.
        h = new SchnapsenHand(2, Contract.Normal, 0, Herz, 0,
            [Hand(C(Laub, Cards.Ace), C(Laub, Cards.Ten), C(Herz, Cards.King), C(Herz, Cards.Ober)), Hand(C(Laub, Cards.Unter), C(Laub, Cards.King), C(Eichel, Cards.Ten), C(Eichel, Cards.Unter))]);
        Play(h, C(Laub, Cards.Ace), C(Laub, Cards.King), C(Laub, Cards.Ten), C(Laub, Cards.Unter), C(Herz, Cards.King));
        Assert.True(h.Over);
        Assert.Equal(3, h.Value); // Gegner ohne Stich
    }

    [Theory]
    [InlineData("Herz König.jpg", true, 2, Cards.King)]
    [InlineData("herzass.png", true, 2, Cards.Ace)]
    [InlineData("Karte-Schellen-10.JPG", true, 3, Cards.Ten)]
    [InlineData("eichel_o.png", true, 0, Cards.Ober)]
    [InlineData("10_of_hearts.png", false, 2, Cards.Ten)]
    [InlineData("queen_of_spades2.png", false, 1, Cards.Ober)]
    [InlineData("KaroBube.gif", false, 3, Cards.Unter)]
    public void Card_is_recognised_by_file_name(string file, bool german, int suit, int rank) =>
        Assert.Equal(Cards.Of(suit, rank), CardFileName.Parse(file, german));

    [Theory]
    [InlineData("Herz.png", true, 2)]
    [InlineData("Farbe-Laub.jpg", true, 1)]
    [InlineData("schellen_symbol.png", true, 3)]
    [InlineData("Karo.gif", false, 3)]
    public void Suit_symbol_is_recognised_by_file_name(string file, bool german, int suit) =>
        Assert.Equal(CardFileName.Suits + suit, CardFileName.Parse(file, german));

    [Theory]
    [InlineData("Herz 7.jpg")]
    [InlineData("Herz Rückseite.jpg")]
    [InlineData("Rückseite.jpg")]
    [InlineData("Herz und Laub Ass.jpg")]
    [InlineData("Urlaub 2020.jpg")]
    public void Other_files_are_no_cards(string file) => Assert.Null(CardFileName.Parse(file, true));

    [Theory]
    [InlineData(true, "Herz König.jpg", "Laub Dame.jpg")]
    [InlineData(false, "Herz König.jpg", "Pik Dame.jpg")]
    public void The_deck_is_recognised_by_file_names(bool german, params string[] files) =>
        Assert.Equal(german, CardFileName.IsGerman(files, !german));

    [Fact]
    public void Own_suit_names_are_recognised_and_keep_the_chosen_deck()
    {
        string[] own = ["Kreuz", "Pik", "Herz", "Karo"], usual = ["Treff", "Pik", "Herz", "Karo"], files = ["Kreuz König.jpg", "Pik Dame.jpg", "Karo Ass.jpg"];
        IReadOnlyList<string> Names(bool german) => german ? own : usual;
        Assert.Equal(C(Eichel, Cards.King), CardFileName.Parse(files[0], true, own));
        Assert.Equal(CardFileName.Suits + Laub, CardFileName.Parse("Grün.png", true, ["Eichel", "Grün", "Herz", "Schellen"]));
        Assert.Null(CardFileName.Parse(files[0], true));
        Assert.True(CardFileName.IsGerman(files, true, Names));
        Assert.False(CardFileName.IsGerman(files, false, Names));
        // Ohne eigene Namen sind es französische Karten.
        Assert.False(CardFileName.IsGerman(files, true));
        Assert.True(CardFileName.IsGerman(["Laub König.jpg", "Schellen Dame.jpg"], false, Names));
    }

    [Fact]
    public void Hearts_alone_leave_the_chosen_deck() => Assert.False(CardFileName.IsGerman(["Herz König.jpg"], false));

    [Fact]
    public void A_meld_opens_one_card_in_the_tricks_of_the_side_that_made_it()
    {
        var h = new SchnapsenHand(2, Contract.Normal, 0, Herz, 0,
            [Hand(C(Laub, Cards.King), C(Laub, Cards.Ober), C(Schellen, Cards.King), C(Schellen, Cards.Ober)),
             Hand(C(Laub, Cards.Unter), C(Eichel, Cards.Unter), C(Schellen, Cards.Unter), C(Eichel, Cards.Ober))]);
        // Noch kein Stich: erst wenn die angesagte Karte sticht, wird sie im Stapel aufgedeckt.
        Play(h, C(Laub, Cards.King));
        Assert.Equal((20, 0), (h.LastMeld, h.Open[0].Count));
        // Vorausdenken ändert am Tisch nichts.
        Play(h.Imagine(), C(Laub, Cards.Unter));
        Assert.Equal((0, 0), (h.Open[0].Count, h.Won.Count));
        Play(h, C(Laub, Cards.Unter));
        Assert.Equal([C(Laub, Cards.King)], h.Open[0]);
        Assert.Equal([C(Laub, Cards.King), C(Laub, Cards.Unter)], Assert.Single(h.Won).Cards);
        // Mit Stich: sofort, und jede Ansage bekommt ihre eigene Karte.
        Play(h, C(Schellen, Cards.King));
        Assert.Equal([C(Laub, Cards.King), C(Laub, Cards.Unter)], h.Open[0]);
        Assert.Empty(h.Open[1]);
    }

    [Fact]
    public void A_meld_that_loses_its_trick_opens_a_card_of_the_next_one_won()
    {
        var h = new SchnapsenHand(2, Contract.Normal, 0, Herz, 0,
            [Hand(C(Laub, Cards.King), C(Laub, Cards.Ober), C(Eichel, Cards.Ace)), Hand(C(Laub, Cards.Ace), C(Eichel, Cards.Unter), C(Schellen, Cards.Unter))]);
        Play(h, C(Laub, Cards.King), C(Laub, Cards.Ace));
        Assert.Equal((0, 0), (h.Open[0].Count, h.Open[1].Count));
        Play(h, C(Eichel, Cards.Unter), C(Eichel, Cards.Ace));
        Assert.Equal([C(Eichel, Cards.Ace)], h.Open[0]);
        Assert.Empty(h.Open[1]);
    }

    [Fact]
    public void Failing_after_closing_the_stock_costs_points()
    {
        int[] talon = [C(Laub, Cards.Unter), C(Laub, Cards.Ober), C(Laub, Cards.King), C(Herz, Cards.Ober)];
        var h = new SchnapsenHand(2, Contract.Normal, 0, Herz, 0, [Hand(C(Eichel, Cards.Unter), C(Herz, Cards.Unter)), Hand(C(Eichel, Cards.Ace), C(Laub, Cards.Ace))], talon);
        Assert.False(h.Strict);
        Assert.True(h.CanExchange);
        h.Exchange();
        Assert.Equal(Hand(C(Eichel, Cards.Unter), C(Herz, Cards.Ober)), h.Hands[0]);
        Assert.Equal(C(Herz, Cards.Unter), h.Talon[^1]);
        h.Close();
        Assert.True(h.Strict);
        Play(h, C(Eichel, Cards.Unter), C(Eichel, Cards.Ace), C(Laub, Cards.Ace), C(Herz, Cards.Ober));
        Assert.True(h.Over);
        Assert.Equal(-3, h.Value); // Der Gegner hatte beim Zudrehen noch keinen Stich.
    }

    [Fact]
    public void The_stock_is_drawn_by_the_winner_first()
    {
        int[] talon = [C(Laub, Cards.Unter), C(Herz, Cards.King)];
        var h = new SchnapsenHand(2, Contract.Normal, 0, Herz, 0, [Hand(C(Eichel, Cards.Unter), C(Eichel, Cards.King)), Hand(C(Eichel, Cards.Ace), C(Laub, Cards.Ace))], talon);
        Assert.False(h.CanClose); // Bei nur noch zwei Karten nicht mehr
        Play(h, C(Eichel, Cards.Unter), C(Eichel, Cards.Ace));
        Assert.Equal(Hand(C(Laub, Cards.Ace), C(Laub, Cards.Unter)), h.Hands[1]);
        Assert.Equal(Hand(C(Eichel, Cards.King), C(Herz, Cards.King)), h.Hands[0]);
        Assert.True(h.Strict);
    }

    [Fact]
    public void As_a_house_rule_the_stock_can_be_closed_down_to_the_last_card()
    {
        int[] talon = [C(Laub, Cards.Unter), C(Herz, Cards.King)];
        var h = new SchnapsenHand(2, Contract.Normal, 0, Herz, 0, [Hand(C(Eichel, Cards.Unter), C(Herz, Cards.Unter)), Hand(C(Eichel, Cards.Ace), C(Laub, Cards.Ace))], talon, closeLate: true);
        Assert.True(h.CanClose);
        Assert.False(h.CanExchange); // Tauschen geht weiterhin nur bis drei Karten.
        Assert.True(h.Imagine().CanClose);
        h.Close();
        Play(h, C(Eichel, Cards.Unter), C(Eichel, Cards.Ace));
        Assert.Equal((Hand(C(Laub, Cards.Ace)), 2), (h.Hands[1], h.TalonLeft));
    }

    [Fact]
    public void Player_names_are_saved_and_missing_in_older_settings()
    {
        Assert.Equal(["Mimi", "", "Karl"], SchnapsenOptions.Load(new SchnapsenOptions { Names = ["Mimi", "", "Karl"] }.Save()).Names);
        Assert.Equal(["", "", ""], SchnapsenOptions.Load("{\"Level\":2}").Names);
        Assert.Equal(["", "", ""], SchnapsenOptions.Load("{\"Names\":[\"Mimi\"]}").Names);

        // Einstellungen aus älteren Versionen kennen weder Bilder noch Tische.
        var old = SchnapsenOptions.Load("""{"Level":2,"Names":["Mimi","",""]}""");
        Assert.Equal(("Mimi", SchnapsenLevel.Hard, SchnapsenTable.Felt, true, true), (old.Names[0], old.Level, old.Table, old.Animate, old.DrawByHand));
        Assert.Equal(new SchnapsenOptions().Faces, old.Faces);
        var chosen = new SchnapsenOptions { Faces = [SchnapsenOptions.OwnFace, "m2", "w4", "n"], Table = SchnapsenTable.DarkMarble, Animate = false, DrawByHand = false };
        Assert.Equivalent(chosen, SchnapsenOptions.Load(chosen.Save()), strict: true);
        Assert.Equal(4, SchnapsenOptions.Load("""{"Faces":["n"]}""").Faces.Length);
    }

    [Fact]
    public void Closing_late_survives_saving()
    {
        var rules = new SchnapsenRules { Players = 2, CloseLate = true };
        Assert.True(SchnapsenGame.Load(new SchnapsenGame(rules, 1).Save())!.Rules.CloseLate);
        Assert.True(SchnapsenOptions.Load(new SchnapsenOptions { Rules = rules }.Save()).Rules.CloseLate);
    }

    [Fact]
    public void Bettler_is_lost_with_the_first_trick_and_the_partner_sits_out()
    {
        int[] hands = [Hand(C(Eichel, Cards.Unter), C(Laub, Cards.King)), Hand(C(Eichel, Cards.Ace), C(Laub, Cards.Ober)), Hand(C(Herz, Cards.Ace), C(Herz, Cards.Ten)),
            Hand(C(Eichel, Cards.Ten), C(Laub, Cards.Unter))];
        var h = new SchnapsenHand(4, Contract.Bettler, 0, -1, 0, hands, sitsOut: 2, stake: 4);
        Play(h, C(Eichel, Cards.Unter), C(Eichel, Cards.Ace), C(Eichel, Cards.Ten));
        Assert.False(h.Over);
        Play(h, C(Laub, Cards.Ober), C(Laub, Cards.Unter), C(Laub, Cards.King));
        Assert.Equal((true, -4), (h.Over, h.Value));
    }

    [Fact]
    public void In_Zehnergang_the_ten_beats_the_ace()
    {
        var h = new SchnapsenHand(3, Contract.Zehnergang, 0, -1, 0, [Hand(C(Herz, Cards.Ten)), Hand(C(Herz, Cards.Ace)), Hand(C(Herz, Cards.King))], stake: 10);
        Play(h, C(Herz, Cards.Ten), C(Herz, Cards.Ace), C(Herz, Cards.King));
        Assert.Equal((true, 10), (h.Over, h.Value));
    }

    [Fact]
    public void A_Schnapser_must_be_won_by_the_declarer_alone()
    {
        int[] hands = [Hand(C(Herz, Cards.Ten), C(Laub, Cards.Ace)), Hand(C(Laub, Cards.Unter), C(Laub, Cards.Ober)), Hand(C(Herz, Cards.Ace), C(Laub, Cards.Ten)),
            Hand(C(Schellen, Cards.Unter), C(Schellen, Cards.Ober))];
        var h = new SchnapsenHand(4, Contract.Schnapser, 0, Herz, 0, hands, stake: 6);
        Play(h, C(Herz, Cards.Ten), C(Laub, Cards.Unter), C(Herz, Cards.Ace), C(Schellen, Cards.Unter));
        Assert.Equal((true, -6), (h.Over, h.Value));
    }

    // ---- Ganze Partien ----

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Computer_players_finish_whole_games_by_the_rules(int players)
    {
        for (var seed = 0; seed < 2; seed++)
        {
            var game = new SchnapsenGame(new SchnapsenRules { Players = players, BettlerWithTalon = seed % 2 == 0, PartnerSitsOut = seed % 2 == 0 }, seed);
            var ai = Ai(seed);
            for (var moves = 0; game.Phase != SchnapsenPhase.GameOver; moves++)
            {
                Assert.True(moves < 5000);
                if (game.Phase == SchnapsenPhase.HandOver)
                {
                    var side = game.LastValue > 0;
                    Assert.InRange(Math.Abs(game.LastValue), 1, 96);
                    Assert.Contains(Enumerable.Range(0, players), p => game.Party(p) == game.Party(game.Declarer) == side && game.Scores[game.Party(p)] > 0);
                    game.Apply(new(SchnapsenMove.NextHand));
                    continue;
                }
                var before = game.Save();
                var action = game.Think(ai);
                Assert.Equal(before, game.Save());
                game.Apply(action);
                // Keine Karte doppelt oder verloren
                var hands = Enumerable.Range(0, players).Select(game.CardsOf).ToArray();
                Assert.Equal(hands.Sum(Cards.Count), Cards.Count(hands.Aggregate(0, (a, b) => a | b)));
            }
            Assert.True(game.Scores.Max() >= game.Rules.Target);
            Assert.Contains(Enumerable.Range(0, game.Scores.Length), p => game.BummerlOf(p) > 0);
            Assert.Equal(game.Scores, SchnapsenGame.Load(game.Save())!.Scores);
        }
    }

    /// <summary>Der Computer darf nicht in die Karten schauen: Andere verdeckte Karten ändern seinen Zug nicht.</summary>
    [Fact]
    public void Computer_players_do_not_look_at_hidden_cards()
    {
        var compared = 0;
        for (var seed = 0; seed < 10; seed++)
        {
            var deck = Enumerable.Range(0, 20).ToArray();
            new Random(seed).Shuffle(deck);
            int Mask(int from) => deck[from..(from + 5)].Sum(c => 1 << c);
            var own = Mask(0);
            var one = new SchnapsenHand(4, Contract.Normal, 0, Herz, 0, [own, Mask(5), Mask(10), Mask(15)]);
            var other = new SchnapsenHand(4, Contract.Normal, 0, Herz, 0, [own, Mask(15), Mask(5), Mask(10)]);
            foreach (var level in Enum.GetValues<SchnapsenLevel>())
                Assert.Equal(Ai(seed, level).ChooseCard(one), Ai(seed, level).ChooseCard(other));

            int[] talon = [.. deck[10..]];
            var two = new SchnapsenHand(2, Contract.Normal, 0, Cards.Suit(deck[19]), 0, [own, Mask(5)], talon);
            var twoOther = new SchnapsenHand(2, Contract.Normal, 0, Cards.Suit(deck[19]), 0, [own, deck[10..15].Sum(c => 1 << c)], [.. deck[5..10], .. deck[15..]]);
            Assert.Equal(Ai(seed).ChooseCard(two), Ai(seed).ChooseCard(twoOther));
            compared++;
        }
        Assert.Equal(10, compared);
    }

    [Fact]
    public void The_imagined_cards_respect_what_everyone_has_seen()
    {
        // Spieler 1 bedient Herz nicht und sticht nicht: Er hat weder Herz noch Trumpf.
        int[] hands = [Hand(C(Herz, Cards.Ace), C(Herz, Cards.Ten), C(Eichel, Cards.Ten)), Hand(C(Schellen, Cards.Unter), C(Schellen, Cards.Ober), C(Eichel, Cards.Ace)),
            Hand(C(Herz, Cards.King), C(Laub, Cards.Ace), C(Laub, Cards.Ten))];
        var h = new SchnapsenHand(3, Contract.Normal, 0, Laub, 0, hands);
        Play(h, C(Herz, Cards.Ace), C(Schellen, Cards.Unter), C(Herz, Cards.King));
        for (var i = 0; i < 50; i++)
        {
            var world = Ai(i).Imagine(h, 0);
            Assert.Equal(h.Hands[0], world.Hands[0]);
            Assert.Equal(0, world.Hands[1] & (Cards.SuitMask(Herz) | Cards.SuitMask(Laub)));
            Assert.Equal(h.Hands.Select(Cards.Count), world.Hands.Select(Cards.Count));
        }
    }

    [Fact]
    public void Harder_opponents_win_more_often()
    {
        // Jede Partie zweimal mit vertauschten Plätzen, damit die Karten nichts ausmachen.
        int Wins(SchnapsenLevel better, SchnapsenLevel weaker)
        {
            var wins = 0;
            for (var g = 0; g < 20; g++)
            {
                var game = new SchnapsenGame(new SchnapsenRules { Players = 2 }, g / 2);
                SchnapsenAi[] ai = [Ai(g, g % 2 == 0 ? better : weaker), Ai(g + 1000, g % 2 == 0 ? weaker : better)];
                while (game.Phase != SchnapsenPhase.GameOver)
                    game.Apply(game.Phase == SchnapsenPhase.HandOver ? new(SchnapsenMove.NextHand) : game.Think(ai[game.ToAct]));
                if (game.HumanWon == (g % 2 == 0))
                    wins++;
            }
            return wins;
        }
        Assert.InRange(Wins(SchnapsenLevel.Medium, SchnapsenLevel.Easy), 12, 20);
        Assert.InRange(Wins(SchnapsenLevel.Hard, SchnapsenLevel.Easy), 14, 20);
    }

    // ---- Hausregeln und Speichern ----

    [Fact]
    public void House_rules_decide_what_can_be_announced()
    {
        IReadOnlyList<Contract> Bids(SchnapsenRules rules)
        {
            var game = new SchnapsenGame(rules, 7);
            game.Apply(new(SchnapsenMove.Trump, Herz));
            return game.Bids();
        }
        Assert.Equal([Contract.Bettler, Contract.Schnapser, Contract.Gang, Contract.Zehnergang, Contract.Bauernschnapser], Bids(new() { Rings = false }));
        Assert.Equal([Contract.Schnapser, Contract.Gang, Contract.Bauernschnapser], Bids(new() { Bettler = false, Zehnergang = false, Rings = false }));
        SchnapsenRules none = new() { Bettler = false, Schnapser = false, Gang = false, Zehnergang = false, Bauernschnapser = false, Against = false, Rings = false };
        Assert.Empty(Bids(none));
        Assert.Equal([Contract.Gang], Bids(none with { Gang = true }));
        Assert.Equal(5, new SchnapsenRules { BettlerPoints = 5 }.Points(Contract.Bettler));
    }

    [Fact]
    public void Opponents_announce_their_own_games_only_if_allowed()
    {
        IReadOnlyList<Contract> Bids(bool against)
        {
            var game = new SchnapsenGame(new() { Bettler = false, Gang = false, Zehnergang = false, Rings = false, Against = against }, 7);
            game.Apply(new(SchnapsenMove.Trump, Herz));
            game.Apply(new(SchnapsenMove.Bid));
            return game.Bids();
        }
        Assert.Equal([Contract.Kontraschnapser, Contract.Kontrabauernschnapser], Bids(true));
        Assert.Empty(Bids(false));
    }

    [Fact]
    public void Kontra_and_Rekontra_multiply_the_points()
    {
        var game = new SchnapsenGame(new SchnapsenRules { Players = 4, Rings = false }, 3);
        game.Apply(new(SchnapsenMove.Trump, 4));
        while (game.Phase == SchnapsenPhase.Bid)
            game.Apply(new(SchnapsenMove.Bid));
        Assert.NotEqual(game.Party(game.Declarer), game.Party(game.ToAct));
        game.Apply(new(SchnapsenMove.Kontra, 1));
        Assert.Equal(game.Party(game.Declarer), game.Party(game.ToAct));
        game.Apply(new(SchnapsenMove.Kontra, 1));
        Assert.Equal((SchnapsenPhase.Play, 4, game.Forehand), (game.Phase, game.Factor, game.ToAct));
        while (game.Phase == SchnapsenPhase.Play)
            game.Apply(new(SchnapsenMove.Play, Cards.List(game.Hand!.Legal())[0]));
        Assert.Equal(game.Hand!.Value * 4, game.LastValue);
    }

    [Fact]
    public void A_game_continues_after_a_restart_and_counts_once_when_finished()
    {
        var game = new SchnapsenGame(new SchnapsenRules { Players = 2, Schneider = false }, 5);
        var ai = Ai(5);
        for (var i = 0; i < 6; i++)
            game.Apply(game.Think(ai));
        _t.Store.SaveSchnapsen(game);
        var loaded = _t.Store.LoadSchnapsen()!;
        Assert.Equal(game.Save(), loaded.Save());
        Assert.Equal(game.CardsOf(0), loaded.CardsOf(0));

        while (loaded.Phase != SchnapsenPhase.GameOver)
            loaded.Apply(loaded.Phase == SchnapsenPhase.HandOver ? new(SchnapsenMove.NextHand) : loaded.Think(ai));
        _t.Store.FinishSchnapsen(loaded);
        Assert.Null(_t.Store.LoadSchnapsen());
        var won = loaded.HumanWon;
        Assert.Equal([new(2, 1, won ? 1 : 0, won ? 0 : 1), new(3, 0, 0, 0), new(4, 0, 0, 0)], _t.Store.GetSchnapsenStatistics());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("kein json")]
    [InlineData("{}")]
    [InlineData("""{"Rules":{"Players":4},"Seed":1,"Actions":[83886099]}""")]
    public void A_damaged_game_is_ignored(string? json) => Assert.Null(SchnapsenGame.Load(json));

    [Fact]
    public void Options_survive_and_damaged_ones_fall_back()
    {
        var options = new SchnapsenOptions { GermanCards = false, WaitAfterTrick = true, Level = SchnapsenLevel.Hard, Rules = new() { Players = 3, BettlerPoints = 5 } };
        Assert.Equivalent(options, SchnapsenOptions.Load(options.Save()), strict: true);
        Assert.Equal(CardDeck.French, options.Deck);
        Assert.Equal(CardDeck.German, SchnapsenOptions.Load("""{"Rules":{"Players":2},"GermanCards":true}""").Deck);
        Assert.Equal(CardDeck.GermanOberUnter, SchnapsenOptions.Load(new SchnapsenOptions { OberAndUnter = true }.Save()).Deck);
        Assert.Equivalent(new SchnapsenOptions(), SchnapsenOptions.Load("{\"Rules\":{\"Players\":9}}"), strict: true);
        Assert.Equivalent(new SchnapsenOptions(), SchnapsenOptions.Load("x"), strict: true);
    }
}
