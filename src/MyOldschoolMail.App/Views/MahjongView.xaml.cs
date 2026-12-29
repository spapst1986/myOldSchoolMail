using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

public partial class MahjongView : UserControl
{
    private readonly MainWindow _shell;
    private readonly RadioButton[] _levels;
    private MahjongGame? _game;

    private AppState State => _shell.State;

    public MahjongView(MainWindow shell)
    {
        _shell = shell;
        InitializeComponent();
        _levels = [.. Enum.GetValues<MahjongLevel>().Select(l => new RadioButton
        {
            Content = Texts.Get("Mahjong_Level", LevelName(l), MahjongLayout.All(l)[0].Places.Count), GroupName = "Level",
        })];
        foreach (var level in _levels)
        {
            level.Checked += (_, _) => ShowPatterns();
            Levels.Children.Add(level);
        }
        DimBox.IsChecked = Board.Dim = State.MahjongDim;
        Board.TileClicked += OnTile;
        _game = State.Store.LoadMahjong();
        if (_game != null)
            ShowGame();
        else
            ShowStart();
    }

    private static string LevelName(MahjongLevel level) => level switch
    {
        MahjongLevel.Easy => Texts.Get("Sudoku_Level0"),
        MahjongLevel.Medium => Texts.Get("Sudoku_Level1"),
        _ => Texts.Get("Sudoku_Level2"),
    };

    private void ShowPanel(UIElement panel)
    {
        foreach (var p in new UIElement[] { GamePanel, StartPanel, StatisticsPanel })
            p.Show(p == panel);
        var playing = panel == GamePanel;
        HintButton.IsEnabled = ShuffleButton.IsEnabled = playing;
        UndoButton.IsEnabled = playing && _game!.CanUndo;
    }

    // ---- Neues Spiel ----

    private void ShowStart()
    {
        _levels[(int)State.MahjongLevel].IsChecked = true;
        ReplaceText.Show(_game != null);
        ContinueButton.Show(_game != null);
        ShowPanel(StartPanel);
    }

    private MahjongLevel ChosenLevel => (MahjongLevel)Array.FindIndex(_levels, l => l.IsChecked == true);

    /// <summary>Die Muster der gewählten Stufe als kleine Bilder.</summary>
    private void ShowPatterns()
    {
        Patterns.Children.Clear();
        foreach (var layout in MahjongLayout.All(ChosenLevel))
        {
            var name = MahjongLayout.Name(layout.Pattern);
            var content = new StackPanel();
            content.Children.Add(new MahjongPreview(layout) { Width = 124, Height = 92 });
            content.Children.Add(new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 6, 0, 0) });
            var button = new RadioButton { Content = content, GroupName = "Pattern", Tag = layout };
            AutomationProperties.SetName(button, name);
            Patterns.Children.Add(button);
        }
        var buttons = Patterns.Children.Cast<RadioButton>();
        (buttons.FirstOrDefault(b => ((MahjongLayout)b.Tag).Pattern == State.MahjongPattern) ?? buttons.First()).IsChecked = true;
    }

    private void OnNew(object sender, RoutedEventArgs e) => ShowStart();

    private void OnContinue(object sender, RoutedEventArgs e) => ShowGame();

    private void OnStart(object sender, RoutedEventArgs e)
    {
        var layout = (MahjongLayout)Patterns.Children.Cast<RadioButton>().First(b => b.IsChecked == true).Tag;
        (State.MahjongLevel, State.MahjongPattern) = (ChosenLevel, layout.Pattern);
        _game = new MahjongGame(ChosenLevel, layout, Random.Shared);
        State.Store.SaveMahjong(_game);
        ShowGame();
    }

    // ---- Spielen ----

    private void ShowGame()
    {
        Board.Game = _game;
        ShowPanel(GamePanel);
        AfterMove();
        // Erst wenn die Seite sichtbar ist, lässt sich das Spielfeld für die Tastatur auswählen.
        Dispatcher.BeginInvoke(() => Board.Focus());
    }

    private void Say(string text) => InfoText.Text = text;

    private void OnTile(int place)
    {
        Board.Hinted = null;
        if (!_game!.IsFree(place))
            Say(Texts.Get(_game.IsCovered(place) ? "Mahjong_Covered" : "Mahjong_Wedged"));
        else if (place == Board.Selected)
        {
            Board.Selected = -1;
            Say(Texts.Get("Mahjong_Help"));
        }
        else if (Board.Selected >= 0 && _game.Take(Board.Selected, place))
        {
            AfterMove();
            return;
        }
        else
        {
            Say(Texts.Get(Board.Selected < 0 ? "Mahjong_Second" : "Mahjong_Different", MahjongTiles.Name(_game.Tiles[place])));
            Board.Selected = place;
        }
        Board.Refresh();
    }

    /// <summary>Nach jeder Änderung der Steine.</summary>
    private void AfterMove(string? message = null)
    {
        (Board.Selected, Board.Hinted) = (-1, null);
        if (_game!.IsSolved)
        {
            State.Store.FinishMahjong(_game);
            var solved = _game;
            _game = null;
            ShowStatistics(solved);
            return;
        }
        State.Store.SaveMahjong(_game);
        var pairs = _game.PossiblePairs;
        StatusText.Text = Texts.Get("Mahjong_Status", _game.Left, pairs);
        InfoBox.Background = (Brush)FindResource(pairs == 0 ? "AmberTint" : "Surface");
        Say(pairs == 0 ? Texts.Get("Mahjong_Stuck") : message ?? Texts.Get("Mahjong_Help"));
        HintButton.IsEnabled = pairs > 0;
        UndoButton.IsEnabled = _game.CanUndo;
        Board.Refresh();
    }

    private void OnUndo(object sender, RoutedEventArgs e)
    {
        _game!.Undo();
        AfterMove();
    }

    private void OnHint(object sender, RoutedEventArgs e)
    {
        if (_game!.Hint(Random.Shared) is not { } hint)
            return;
        State.Store.SaveMahjong(_game);
        (Board.Selected, Board.Hinted) = (-1, hint);
        Board.Refresh();
        Say(Texts.Get("Mahjong_HintText", MahjongTiles.Name(_game.Tiles[hint.A])));
    }

    private void OnShuffle(object sender, RoutedEventArgs e)
    {
        _game!.Shuffle(Random.Shared);
        AfterMove(Texts.Get("Mahjong_Shuffled"));
    }

    private void OnDim(object sender, RoutedEventArgs e)
    {
        State.MahjongDim = Board.Dim = DimBox.IsChecked == true;
        Board.Refresh();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!GamePanel.IsVisible || Keyboard.Modifiers != ModifierKeys.Control || e.Key != Key.Z || !_game!.CanUndo)
            return;
        OnUndo(sender, e);
        e.Handled = true;
    }

    // ---- Statistik ----

    private void OnStatistics(object sender, RoutedEventArgs e) => ShowStatistics(null);

    private void ShowStatistics(MahjongGame? solved)
    {
        SolvedCard.Show(solved != null);
        if (solved != null)
            SolvedText.Text = solved is { Hints: 0, Shuffles: 0 } ? Texts.Get("Mahjong_SolvedAlone") : Texts.Get("Mahjong_SolvedText", solved.Hints, solved.Shuffles);
        BackButton.Show(_game != null);

        var all = State.Store.GetMahjongStatistics();
        Table.Show([
            [Texts.Get("Sudoku_ColLevel"), Texts.Get("Sudoku_ColSolved"), Texts.Get("Mahjong_ColAlone"), Texts.Get("Sudoku_ColHints"), Texts.Get("Mahjong_ColShuffles")],
            .. all.Select(s => Row(LevelName(s.Level), s)),
            Row(Texts.Get("Sudoku_Total"), new(default, all.Sum(s => s.Solved), all.Sum(s => s.Alone), all.Sum(s => s.Hints), all.Sum(s => s.Shuffles))),
        ], total: true);
        ShowPanel(StatisticsPanel);

        static string[] Row(string name, MahjongStatistics s) => [name, s.Solved.ToString(), s.Alone.ToString(), s.Hints.ToString(), s.Shuffles.ToString()];
    }
}
