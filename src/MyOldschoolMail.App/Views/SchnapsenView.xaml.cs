using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

public partial class SchnapsenView : UserControl
{
    private readonly MainWindow _shell;
    private readonly string[] _said = new string[4];
    private SchnapsenOptions _options;
    private SchnapsenGame? _game;
    private SchnapsenAi _ai = null!;

    /// <summary>Welcher Ablauf gerade läuft; ältere beenden sich nach ihrer Pause von selbst.</summary>
    private int _run;
    private int[]? _shownTrick;
    private TaskCompletionSource? _click;
    private int _discard;

    /// <summary>Solange jemand Stiche ansieht, wartet das Spiel.</summary>
    private TaskCompletionSource? _viewing;
    private bool _waiting;

    private AppState State => _shell.State;
    private bool German => _options.GermanCards;
    private CardDeck Deck => _options.Deck;

    public SchnapsenView(MainWindow shell)
    {
        _shell = shell;
        _options = shell.State.Schnapsen;
        InitializeComponent();
        CardPictures.Load(State.Store);
        PlayerPictures.Load(State.Store);
        ShowTables();
        ShowSamples();
        ShowOptions();
        _game = State.Store.LoadSchnapsen();
        // Beim Verlassen der Seite darf im Hintergrund nichts weiterspielen.
        Unloaded += (_, _) => { _run++; CloseTricks(); };
        if (_game != null)
            Continue();
        else
            ShowSetup();
    }

    private void ShowSamples()
    {
        GermanBox.Content = Sample(CardDeck.German, Texts.Get("Schnapsen_CardsGerman"));
        OberBox.Content = Sample(CardDeck.GermanOberUnter, Texts.Get("Schnapsen_CardsOber"));
        FrenchBox.Content = Sample(CardDeck.French, Texts.Get("Schnapsen_CardsFrench"));
    }

    private void OnPictures(object sender, RoutedEventArgs e)
    {
        var window = new CardPicturesWindow(_shell, Deck);
        window.ShowDialog();
        if (window.Deck != Deck)
        {
            (window.Deck == CardDeck.French ? FrenchBox : GermanBox).IsChecked = true;
            OnOption(sender, e);
        }
        ShowSamples();
    }

    private static StackPanel Sample(CardDeck deck, string name)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var rank in new[] { Cards.Ace, Cards.King, Cards.Ober, Cards.Unter })
            panel.Children.Add(new CardFace(62) { Card = Cards.Of(rank % Cards.Suits, rank), Deck = deck, Margin = new(0, 0, 5, 0) });
        panel.Children.Insert(0, new TextBlock { Text = name, Width = 175, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 10, 0) });
        return panel;
    }

    private void ShowPanel(UIElement panel)
    {
        _run++;
        CloseTricks();
        foreach (var p in new UIElement[] { TablePanel, SetupPanel, StatisticsPanel })
            p.Show(p == panel);
        CloseButton.IsEnabled = ExchangeButton.IsEnabled = false;
        var pair = (_game?.Players ?? _options.Rules.Players) == 2;
        CloseButton.Show(pair);
        ExchangeButton.Show(pair);
    }

    // ---- Einrichten ----

    private void ShowSetup()
    {
        ForgetFinished();
        ShowOptions();
        ContinueButton.Show(_game != null);
        ReplaceText.Show(_game != null);
        ShowPanel(SetupPanel);
    }

    private void ShowOptions()
    {
        var r = _options.Rules;
        (r.Players switch { 2 => Players2, 3 => Players3, _ => Players4 }).IsChecked = true;
        (Deck switch { CardDeck.German => GermanBox, CardDeck.GermanOberUnter => OberBox, _ => FrenchBox }).IsChecked = true;
        (_options.Level switch { SchnapsenLevel.Easy => EasyBox, SchnapsenLevel.Medium => MediumBox, _ => HardBox }).IsChecked = true;
        DrawBox.IsChecked = _options.DrawByHand;
        DrawBox.Show(r.Players == 2);
        AnimateBox.IsChecked = _options.Animate;
        WaitBox.IsChecked = _options.WaitAfterTrick;
        FirstTrickBox.IsChecked = _options.SeeFirstTrick;
        BettlerBox.IsChecked = r.Bettler;
        (r.BettlerPoints == 5 ? Bettler5 : Bettler4).IsChecked = true;
        PartnerBox.IsChecked = r.PartnerSitsOut;
        TalonBox.IsChecked = r.BettlerWithTalon;
        SchnapserBox.IsChecked = r.Schnapser;
        GangBox.IsChecked = r.Gang;
        ZehnerBox.IsChecked = r.Zehnergang;
        BauernBox.IsChecked = r.Bauernschnapser;
        AgainstBox.IsChecked = r.Against;
        RingsBox.IsChecked = r.Rings;
        KontraBox.IsChecked = r.Kontra;
        SchneiderBox.IsChecked = r.Schneider;
        CloseLateBox.IsChecked = r.CloseLate;
        BidRules.Show(r.Players > 2);
        KontraRules.Show(r.Players > 2);
        BettlerRules.Show(r.Bettler);
        PartnerBox.Show(r.Players == 4);
        TalonBox.Show(r.Players == 3);
        CloseRules.Show(r.Players == 2);
        RingRules.Show(r.Players == 4);
        HelpBids.Show(r.Players > 2);
        HelpText.Text = r.Players switch { 2 => Texts.Get("Schnapsen_Help2", CardFace.RankName(Cards.Ober, Deck)), 3 => Texts.Get("Schnapsen_Help3"), _ => Texts.Get("Schnapsen_Help4") };
        _ai = new SchnapsenAi(new Random(), _options.Level);
        for (var i = 0; i < NameBoxes.Length; i++)
        {
            PlayerPanels[i].Show(i < r.Players - 1);
            if (!NameBoxes[i].IsKeyboardFocused)
                NameBoxes[i].Text = NameOf(i + 1);
        }
        for (var i = 0; i < FaceButtons.Length; i++)
        {
            FaceViews[i].Content = new PlayerFace(i, _options.Faces[i], 104) { Edge = (Brush)FindResource("Border"), Margin = new(0, 0, 12, 10) };
            AutomationProperties.SetName(FaceButtons[i], Texts.Get("Face_Title", NameOf(i)));
        }
    }

    private void ShowTables()
    {
        foreach (var table in Enum.GetValues<SchnapsenTable>())
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Width = 238 };
            content.Children.Add(new Border { Width = 78, Height = 50, CornerRadius = new(6), BorderThickness = new(1), BorderBrush = (Brush)FindResource("FieldBorder"), Background = TableStyle.Surface(table, small: true), Margin = new(0, 0, 10, 0) });
            content.Children.Add(new TextBlock { Text = TableStyle.Name(table), VerticalAlignment = VerticalAlignment.Center });
            var button = new RadioButton { GroupName = "Table", Content = content, IsChecked = table == _options.Table };
            AutomationProperties.SetName(button, TableStyle.Name(table));
            button.Click += (_, _) => State.Schnapsen = _options = _options with { Table = table };
            TableList.Children.Add(button);
        }
    }

    private void OnFace(object sender, RoutedEventArgs e)
    {
        var player = Array.IndexOf(FaceButtons, sender);
        var window = new FaceWindow(_shell, player, NameOf(player), _options.Faces[player]);
        if (window.ShowDialog() != true)
            return;
        var faces = (string[])_options.Faces.Clone();
        faces[player] = window.Face;
        State.Schnapsen = _options = _options with { Faces = faces };
        ShowOptions();
    }

    private StackPanel[] PlayerPanels => [Player1, Player2, Player3];

    private ContentControl[] FaceViews => [Face0, Face1, Face2, Face3];

    private Button[] FaceButtons => [Face0Button, Face1Button, Face2Button, Face3Button];

    private TextBox[] NameBoxes => [Name1Box, Name2Box, Name3Box];

    private void OnName(object sender, TextChangedEventArgs e)
    {
        // Beim Füllen der Seite ist noch nichts geändert.
        var index = Array.IndexOf(NameBoxes, sender);
        var name = ((TextBox)sender).Text.Trim();
        if (index < 0 || name == NameOf(index + 1))
            return;
        var names = (string[])_options.Names.Clone();
        names[index] = name == UsualNameOf(index + 1) ? "" : name;
        State.Schnapsen = _options = _options with { Names = names };
    }

    private void OnOption(object sender, RoutedEventArgs e)
    {
        static bool On(System.Windows.Controls.Primitives.ToggleButton b) => b.IsChecked == true;
        _options = _options with
        {
            GermanCards = !On(FrenchBox),
            // Bei französischen Karten bleibt die Wahl für später erhalten.
            OberAndUnter = On(OberBox) || (On(FrenchBox) && _options.OberAndUnter),
            Level = On(EasyBox) ? SchnapsenLevel.Easy : On(MediumBox) ? SchnapsenLevel.Medium : SchnapsenLevel.Hard,
            WaitAfterTrick = On(WaitBox),
            SeeFirstTrick = On(FirstTrickBox),
            DrawByHand = On(DrawBox),
            Animate = On(AnimateBox),
            Rules = new()
            {
                Players = On(Players2) ? 2 : On(Players3) ? 3 : 4,
                Bettler = On(BettlerBox),
                BettlerPoints = On(Bettler5) ? 5 : 4,
                PartnerSitsOut = On(PartnerBox),
                BettlerWithTalon = On(TalonBox),
                Schnapser = On(SchnapserBox),
                Gang = On(GangBox),
                Zehnergang = On(ZehnerBox),
                Bauernschnapser = On(BauernBox),
                Against = On(AgainstBox),
                Rings = On(RingsBox),
                Kontra = On(KontraBox),
                Schneider = On(SchneiderBox),
                CloseLate = On(CloseLateBox),
            },
        };
        State.Schnapsen = _options;
        ShowOptions();
    }

    private void OnNew(object sender, RoutedEventArgs e) => ShowSetup();

    private void OnSetup(object sender, RoutedEventArgs e) => ShowSetup();

    private void OnStart(object sender, RoutedEventArgs e)
    {
        _game = new SchnapsenGame(_options.Rules, Random.Shared.Next());
        State.Store.SaveSchnapsen(_game);
        Continue(deal: true);
    }

    private void OnContinue(object sender, RoutedEventArgs e) => Continue();

    // ---- Ablauf ----

    private void Continue(bool deal = false)
    {
        ForgetTable();
        _deal = deal;
        Array.Fill(_said, "");
        (_shownTrick, _discard, _waiting) = (null, 0, false);
        ShowPanel(TablePanel);
        _ = RunAsync(_run);
    }

    /// <summary>Lässt die Computerspieler ziehen, bis der Mensch an der Reihe ist.</summary>
    private async Task RunAsync(int run)
    {
        while (run == _run && _game is { } game)
        {
            var dealt = _deal && Moving;
            Refresh();
            if (game.ToAct == 0)
                return;
            // Eigene Pause, damit man auch bei schnellen Zügen mitkommt.
            var pause = Task.Delay(game.Phase == SchnapsenPhase.Play ? dealt ? 1500 : 700 : 1100);
            var ai = _ai;
            var action = await Task.Run(() => game.Think(ai));
            await pause;
            await TricksClosedAsync();
            if (run != _run)
                return;
            await ApplyAsync(action, run);
        }
    }

    private async void Act(SchnapsenAction action)
    {
        if (_game == null || _game.ToAct != 0 || _waiting || !_game.IsLegal(action))
            return;
        var run = _run;
        await ApplyAsync(action, run);
        if (run == _run)
            await RunAsync(run);
    }

    private async Task ApplyAsync(SchnapsenAction action, int run)
    {
        var game = _game!;
        var (player, hand, tricks, drawn) = (game.ToAct, game.Hand, game.Hand?.TricksDone ?? 0, game.Hand?.Drawn ?? 0);
        // Eine neue Runde oder ein neuer Stich räumt die alten Sprechblasen weg.
        if (action.Move == SchnapsenMove.NextHand || action.Move == SchnapsenMove.Play && hand!.Winning() < 0)
            Array.Fill(_said, "");
        var rekontra = game.Factor == 2;
        game.Apply(action);
        _said[player] = action.Move switch
        {
            SchnapsenMove.Trump when action.Value == 4 => Texts.Get("Schnapsen_SayTurned", CardFace.CardName(game.Turned, Deck)),
            SchnapsenMove.Trump => Texts.Get("Schnapsen_SayTrump", CardFace.SuitName(game.Trump, German)),
            SchnapsenMove.Bid => action.Value == 0 ? player == game.Forehand && game.Contract == Contract.Normal ? ContractName(Contract.Normal) : Texts.Get("Schnapsen_Pass") : ContractName((Contract)action.Value),
            SchnapsenMove.Discard => Texts.Get("Schnapsen_SayDiscarded"),
            SchnapsenMove.Kontra when action.Value == 1 => Texts.Get(rekontra ? "Schnapsen_Rekontra" : "Schnapsen_Kontra"),
            SchnapsenMove.Play when hand!.LastMeld > 0 => Texts.Get("Schnapsen_SayMeld", hand.LastMeld),
            SchnapsenMove.Close => Texts.Get("Schnapsen_SayClosed"),
            SchnapsenMove.Exchange => Texts.Get("Schnapsen_SayExchanged"),
            _ => _said[player],
        };
        _discard = 0;
        _deal = action.Move == SchnapsenMove.NextHand;
        if (action.Move == SchnapsenMove.Play && hand!.LastMeld > 0)
            Celebrate(hand.LastMeld);
        if (game.Phase == SchnapsenPhase.GameOver)
            State.Store.FinishSchnapsen(game);
        else
            State.Store.SaveSchnapsen(game);

        // Der volle Stich bleibt liegen, bevor ihn der Gewinner nimmt.
        if (hand != null && hand.TricksDone > tricks)
        {
            _shownTrick = hand.LastTrick;
            _waiting = true;
            _undrawn = hand.Drawn > drawn;
            _drawing = _undrawn && _options.DrawByHand;
            Refresh();
            InfoText.Text = Texts.Get("Schnapsen_ToTrick", NameOf(hand.LastWinner));
            if (_drawing || _options.WaitAfterTrick)
            {
                if (_drawing)
                    InfoText.Text += "\n" + Texts.Get("Schnapsen_PleaseDraw");
                _click = new TaskCompletionSource();
                Ask("", "", (Texts.Get(_drawing ? "Schnapsen_Draw" : "Schnapsen_Continue"), _drawing ? "layers" : "chevron-right", true, () => _click.TrySetResult()));
                // Neben dem Stich, nicht darüber.
                AskPanel.HorizontalAlignment = HorizontalAlignment.Right;
                await _click.Task;
                AskPanel.Show(false);
            }
            else
                await Task.Delay(1800);
            await TricksClosedAsync();
            if (run != _run)
                return;
            await SweepAsync(hand);
            if (run != _run)
                return;
            (_shownTrick, _waiting, _undrawn, _drawing) = (null, false, false, false);
        }
        if (game.Phase == SchnapsenPhase.GameOver && game.HumanWon)
            RainCards();
    }

    // ---- Anzeige ----

    private string NameOf(int player) => player > 0 && _options.Names[player - 1] is { Length: > 0 } own ? own : UsualNameOf(player);

    private static string UsualNameOf(int player) => player switch
    {
        1 => Texts.Get("Schnapsen_Name1"),
        2 => Texts.Get("Schnapsen_Name2"),
        3 => Texts.Get("Schnapsen_Name3"),
        _ => Texts.Get("Schnapsen_You"),
    };

    private static string ContractName(Contract c) => c switch
    {
        Contract.Bettler => Texts.Get("Schnapsen_Contract1"),
        Contract.Schnapser => Texts.Get("Schnapsen_Contract2"),
        Contract.Gang => Texts.Get("Schnapsen_Contract3"),
        Contract.Zehnergang => Texts.Get("Schnapsen_Contract4"),
        Contract.Kontraschnapser => Texts.Get("Schnapsen_Contract5"),
        Contract.Bauernschnapser => Texts.Get("Schnapsen_Contract6"),
        Contract.Farbenring => Texts.Get("Schnapsen_Contract7"),
        Contract.Kontrabauernschnapser => Texts.Get("Schnapsen_Contract8"),
        Contract.Herrenschnapser => Texts.Get("Schnapsen_Contract9"),
        _ => Texts.Get("Schnapsen_Contract0"),
    };

    private string PartyName(int party) => _game!.Players == 4
        ? party == 0 ? Texts.Get("Schnapsen_ScoreTeam", NameOf(2)) : Texts.Get("Schnapsen_ScoreOthers", NameOf(1), NameOf(3))
        : party == 0 ? Texts.Get("Schnapsen_ScoreYou") : NameOf(party);

    private void Refresh()
    {
        var game = _game!;
        var hand = game.Hand;
        ScorePanel.Children.Clear();
        ScorePanel.Children.Add(new TextBlock { Text = Texts.Get("Schnapsen_Match"), FontSize = 18, Margin = new(0, 0, 10, 0) });
        for (var party = 0; party < game.Scores.Length; party++)
            ScorePanel.Children.Add(new TextBlock { Text = Texts.Get("Schnapsen_Score", PartyName(party), game.Scores[party]), FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 18, 0) });

        ContractText.Text = game.Contract == Contract.Normal ? game.Players == 2 ? "" : ContractName(Contract.Normal)
            : Texts.Get("Schnapsen_Of", ContractName(game.Contract), NameOf(game.Declarer));
        ContractText.Show(ContractText.Text != "");
        // Beim Ansagen muss man den Trumpf noch sehen.
        var noTrump = game.Phase > SchnapsenPhase.Bid && game.Contract is Contract.Bettler or Contract.Gang or Contract.Zehnergang or Contract.Farbenring;
        TrumpText.Text = game.Trump < 0 ? "" : Texts.Get(noTrump ? "Schnapsen_NoTrump" : "Schnapsen_Trump");
        TrumpImage.Show(game.Trump >= 0 && !noTrump);
        TrumpName.Show(game.Trump >= 0 && !noTrump);
        if (game.Trump >= 0)
        {
            TrumpImage.Source = CardFace.SuitImage(game.Trump, German);
            TrumpName.Text = CardFace.SuitName(game.Trump, German);
        }
        var counts = game.Contract is Contract.Normal or Contract.Schnapser or Contract.Kontraschnapser;
        EyesText.Text = hand != null && counts ? Texts.Get("Schnapsen_Eyes", hand.Points[hand.Side(0)]) : "";

        var mine = game.ToAct == 0 && !_waiting && game.Phase == SchnapsenPhase.Play;
        CloseButton.IsEnabled = mine && hand!.CanClose;
        ExchangeButton.IsEnabled = mine && hand!.CanExchange;
        _next = [];
        ShowTable(mine);
        ShowHand(mine);
        ShowQuestion(mine);
        (_spots, _deal) = (_next, false);
    }

    // ---- Gewonnene Stiche ----

    /// <summary>Partner legen ihre Stiche zusammen: ein Stapel für Ihre Seite, einer für die andere.</summary>
    private void ShowPiles(SchnapsenHand hand)
    {
        // Der Stich, der noch offen liegt, kommt erst danach auf den Stapel.
        var done = _shownTrick != null ? hand.Won.SkipLast(1) : hand.Won;
        List<int> Open(int side) => [.. hand.Open[side].Where(c => done.Any(t => t.Cards.Contains(c)))];
        var own = done.Where(t => hand.Side(t.Winner) == hand.Side(0)).ToList();
        var other = done.Where(t => hand.Side(t.Winner) != hand.Side(0)).ToList();
        if (own.Count > 0)
            Put(Pile(own.Count, Open(hand.Side(0)), () => ShowTricks(Texts.Get("Schnapsen_MyTricks"), own)), 832, 406);
        if (other.Count == 0)
            return;
        var (x, y) = (OtherPile(hand).X, OtherPile(hand).Y);
        Put(Pile(other.Count, Open(1 - hand.Side(0)), _options.SeeFirstTrick ? () => ShowTricks(Texts.Get("Schnapsen_FirstTrick"), [other[0]]) : null), x, y);
    }

    private static Point OtherPile(SchnapsenHand hand) => hand.Players == 2 ? new(800, 20) : hand.Side(1) != hand.Side(0) ? new(110, 190) : new(790, 190);

    /// <param name="open">Diese Karten liegen als Merker für eine Ansage offen auf dem Stapel.</param>
    /// <param name="look">null = darf man nicht ansehen.</param>
    private StackPanel Pile(int count, List<int> open, Action? look)
    {
        const double step = 4, openStep = 50;
        var closed = 46 + (count - 1) * step;
        var block = new Canvas { Width = closed + open.Count * openStep, Height = 46 * 1.56, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < count; i++)
        {
            var back = new CardFace(46);
            Canvas.SetLeft(back, i * step);
            block.Children.Add(back);
        }
        for (var i = 0; i < open.Count; i++)
        {
            var card = new CardFace(46) { Card = open[i], Deck = Deck, ToolTip = CardFace.CardName(open[i], Deck) };
            AutomationProperties.SetName(card, CardFace.CardName(open[i], Deck));
            Canvas.SetLeft(card, closed + 4 + i * openStep);
            block.Children.Add(card);
        }
        var panel = new StackPanel();
        panel.Children.Add(block);
        panel.Children.Add(new TextBlock { Text = Texts.Get("Schnapsen_Tricks", count), FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = _ink, TextAlignment = TextAlignment.Center, Margin = new(0, 1, 0, 2) });
        if (look != null)
        {
            var button = new Button { Content = Texts.Get("Schnapsen_Look"), MinHeight = 42, Padding = new(8, 3, 10, 3), FontSize = 17 };
            Ui.SetIcon(button, "eye");
            button.Click += (_, _) => look();
            panel.Children.Add(button);
        }
        return panel;
    }

    private void ShowTricks(string title, IReadOnlyList<WonTrick> tricks)
    {
        TricksTitle.Text = title;
        TricksList.Children.Clear();
        foreach (var trick in tricks)
        {
            var cards = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(9, 4, 9, 8) };
            for (var p = 0; p < trick.Cards.Length; p++)
                if (trick.Cards[p] >= 0)
                {
                    var card = new CardFace(60) { Card = trick.Cards[p], Deck = Deck, Margin = new(0, 0, 2, 0) };
                    AutomationProperties.SetName(card, NameOf(p) + ": " + CardFace.CardName(trick.Cards[p], Deck));
                    cards.Children.Add(card);
                }
            TricksList.Children.Add(cards);
        }
        _viewing ??= new TaskCompletionSource();
        TricksPanel.Show(true);
        TricksBack.Focus();
    }

    private void OnTricksBack(object sender, RoutedEventArgs e) => CloseTricks();

    private void CloseTricks()
    {
        TricksPanel.Show(false);
        var viewing = _viewing;
        _viewing = null;
        viewing?.TrySetResult();
    }

    private async Task TricksClosedAsync()
    {
        while (_viewing is { } viewing)
            await viewing.Task;
    }

    private Border Bubble(string text) => new()
    {
        Background = (Brush)FindResource("Surface"),
        CornerRadius = new(8),
        Padding = new(12, 5, 12, 6),
        HorizontalAlignment = HorizontalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 18, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 190, TextAlignment = TextAlignment.Center },
    };

    private void OnCard(int card, bool mine, bool discarding)
    {
        if (discarding)
        {
            _discard ^= 1 << card;
            // Eine dritte Karte ersetzt die erste.
            if (Cards.Count(_discard) > 2)
                _discard &= ~(1 << Cards.List(_discard & ~(1 << card))[0]);
            Refresh();
        }
        else if (mine && !_game!.IsLegal(new(SchnapsenMove.Play, card)))
            InfoText.Text = Texts.Get("Schnapsen_NotAllowed");
        else if (mine)
            Act(new(SchnapsenMove.Play, card));
    }

    private void ShowQuestion(bool mine)
    {
        var game = _game!;
        AskPanel.Show(false);
        AskPanel.HorizontalAlignment = HorizontalAlignment.Center;
        InfoText.Text = "";
        if (_waiting)
            return;
        if (game.ToAct != 0)
        {
            InfoText.Text = Texts.Get("Schnapsen_Thinking", NameOf(game.ToAct));
            return;
        }
        switch (game.Phase)
        {
            case SchnapsenPhase.Play:
                InfoText.Text = Texts.Get(game.Hand!.Winning() < 0 ? "Schnapsen_YourLead" : "Schnapsen_YourTurn");
                break;
            case SchnapsenPhase.Trump:
                Ask("", Texts.Get("Schnapsen_AskTrump"), [.. Enumerable.Range(0, 4).Select(s => (CardFace.SuitName(s, German), "", false, (Action)(() => Act(new(SchnapsenMove.Trump, s))))),
                    (Texts.Get("Schnapsen_TurnUp"), "undo-2", false, () => Act(new(SchnapsenMove.Trump, 4)))]);
                // Vor dem Namen steht das Farbzeichen.
                for (var s = 0; s < 4; s++)
                {
                    var button = (Button)AskButtons.Children[s];
                    var content = new StackPanel { Orientation = Orientation.Horizontal };
                    content.Children.Add(new Image { Source = CardFace.SuitImage(s, German), Width = 34, Height = 34, Margin = new(0, 0, 10, 0) });
                    content.Children.Add(new TextBlock { Text = CardFace.SuitName(s, German), VerticalAlignment = VerticalAlignment.Center });
                    AutomationProperties.SetName(button, CardFace.SuitName(s, German));
                    button.Content = content;
                }
                break;
            case SchnapsenPhase.Bid:
                var normal = game.Forehand == 0 && game.Contract == Contract.Normal;
                Ask("", Texts.Get("Schnapsen_AskBid"), [(normal ? ContractName(Contract.Normal) : Texts.Get("Schnapsen_Pass"), "chevron-right", true, () => Act(new(SchnapsenMove.Bid))),
                    .. game.Bids().Select(b => (Texts.Get("Schnapsen_WithPoints", ContractName(b), game.Rules.Points(b)), "", false, (Action)(() => Act(new(SchnapsenMove.Bid, (int)b)))))]);
                break;
            case SchnapsenPhase.Discard:
                Ask("", Texts.Get("Schnapsen_AskDiscard"), (Texts.Get("Schnapsen_DiscardNow"), "check", true, () => Act(new(SchnapsenMove.Discard, _discard))));
                AskButtons.Children[0].IsEnabled = Cards.Count(_discard) == 2;
                break;
            case SchnapsenPhase.Kontra:
                Ask("", Texts.Get("Schnapsen_AskKontra"), (Texts.Get("Schnapsen_Pass"), "chevron-right", true, () => Act(new(SchnapsenMove.Kontra))),
                    (Texts.Get(game.Factor == 2 ? "Schnapsen_Rekontra" : "Schnapsen_Kontra"), "", false, () => Act(new(SchnapsenMove.Kontra, 1))));
                break;
            default:
                ShowResult();
                break;
        }
    }

    private void ShowResult()
    {
        var game = _game!;
        var won = game.Party(game.Declarer) == 0 == game.LastValue > 0;
        var winners = Enumerable.Range(0, game.Players).Where(p => game.Party(p) == game.Party(game.Declarer) == game.LastValue > 0).Select(NameOf).ToArray();
        var names = winners.Length == 1 ? winners[0] : Texts.Get("Schnapsen_And", winners[0], winners[1]);
        var points = Math.Abs(game.LastValue);
        var text = points == 1 ? Texts.Get("Schnapsen_HandPoint", names) : Texts.Get("Schnapsen_HandPoints", points, names);
        if (game is { Contract: Contract.Normal, Hand: { } hand })
            text += "\n" + Texts.Get("Schnapsen_HandEyes", hand.Points[hand.Side(0)], hand.Points[1 - hand.Side(0)]);
        if (game.Phase == SchnapsenPhase.HandOver)
        {
            Ask(Texts.Get(won ? "Schnapsen_HandWon" : "Schnapsen_HandLost"), text, (Texts.Get("Schnapsen_NextHand"), "chevron-right", true, () => Act(new(SchnapsenMove.NextHand))));
            return;
        }
        for (var party = 0; party < game.Scores.Length; party++)
            if (game.BummerlOf(party) is > 0 and var bummerl)
                text += "\n" + Texts.Get("Schnapsen_GameBummerl", PartyName(party), bummerl);
        Ask(Texts.Get(game.HumanWon ? "Schnapsen_GameWon" : "Schnapsen_GameLost"), text, (Texts.Get("Schnapsen_New"), "plus", true, () => OnStart(this, new())),
            (Texts.Get("Sudoku_Statistics"), "trophy", false, () => OnStatistics(this, new())));
    }

    private void Ask(string title, string text, params (string Text, string Icon, bool Main, Action Click)[] buttons)
    {
        (AskTitle.Text, AskText.Text) = (title, text);
        AskTitle.Show(title != "");
        AskText.Show(text != "");
        AskButtons.Children.Clear();
        foreach (var (label, icon, main, click) in buttons)
        {
            var button = new Button { Content = label, Margin = new(5), FontSize = 20 };
            if (main)
                button.Style = (Style)FindResource("Filled");
            Ui.SetIcon(button, icon);
            button.Click += (_, _) => click();
            AskButtons.Children.Add(button);
        }
        AskPanel.Show(true);
    }

    /// <summary>Eine fertige Partie ist schon eingetragen und lässt sich nicht fortsetzen.</summary>
    private void ForgetFinished()
    {
        if (_game is { Phase: SchnapsenPhase.GameOver })
            _game = null;
    }

    // ---- Nur zu zweit ----

    private void OnClose(object sender, RoutedEventArgs e) => Act(new(SchnapsenMove.Close));

    private void OnExchange(object sender, RoutedEventArgs e) => Act(new(SchnapsenMove.Exchange));

    // ---- Statistik ----

    private void OnStatistics(object sender, RoutedEventArgs e)
    {
        ForgetFinished();
        BackButton.Show(_game != null);
        Statistics.Show([
            [Texts.Get("Schnapsen_ColGame"), Texts.Get("Schnapsen_ColPlayed"), Texts.Get("Schnapsen_ColWon"), Texts.Get("Schnapsen_ColBummerl")],
            .. State.Store.GetSchnapsenStatistics().Select(s => new[]
            {
                s.Players switch { 2 => Texts.Get("Schnapsen_Players2"), 3 => Texts.Get("Schnapsen_Players3"), _ => Texts.Get("Schnapsen_Players4") },
                s.Played.ToString(), s.Won.ToString(), s.Bummerl.ToString(),
            }),
        ], total: false);
        ShowPanel(StatisticsPanel);
    }
}
