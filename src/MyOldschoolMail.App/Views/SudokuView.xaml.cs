using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

public partial class SudokuView : UserControl
{
    private readonly MainWindow _shell;
    private readonly RadioButton[] _levels;
    private readonly Button[] _digits;
    private SudokuGame? _game;
    private SudokuHint? _hint;
    private bool _explained;

    private AppState State => _shell.State;

    public SudokuView(MainWindow shell)
    {
        _shell = shell;
        InitializeComponent();
        _levels = [.. Enum.GetValues<SudokuLevel>().Select(l => new RadioButton { Content = LevelName(l), GroupName = "Level" })];
        foreach (var level in _levels)
            Levels.Children.Add(level);
        _digits = [.. Enumerable.Range(1, 9).Select(d => new Button { Content = d.ToString(), FontSize = 28, FontWeight = FontWeights.SemiBold, Padding = new(0), MinHeight = 56, Margin = new(3) })];
        for (var i = 0; i < 9; i++)
        {
            var digit = i + 1;
            _digits[i].Click += (_, _) => Enter(digit);
            Pad.Children.Add(_digits[i]);
        }
        Board.SelectionChanged += () => { if (_hint == null) ShowHelp(); };
        _game = State.Store.LoadSudoku();
        if (_game != null)
            ShowGame();
        else
            ShowStart();
    }

    private static string LevelName(SudokuLevel level) => level switch
    {
        SudokuLevel.Easy => Texts.Get("Sudoku_Level0"),
        SudokuLevel.Medium => Texts.Get("Sudoku_Level1"),
        SudokuLevel.Hard => Texts.Get("Sudoku_Level2"),
        _ => Texts.Get("Sudoku_Level3"),
    };

    private void ShowPanel(UIElement panel)
    {
        foreach (var p in new UIElement[] { GamePanel, StartPanel, StatisticsPanel })
            p.Show(p == panel);
        var playing = panel == GamePanel;
        HintButton.IsEnabled = CheckButton.IsEnabled = PrintButton.IsEnabled = playing;
        UndoButton.IsEnabled = playing && _game!.CanUndo;
    }

    // ---- Neues Spiel ----

    private void ShowStart()
    {
        _levels[(int)State.SudokuLevel].IsChecked = true;
        (State.SudokuCheckAtOnce ? AtOnceBox : AtEndBox).IsChecked = true;
        ReplaceText.Show(_game != null);
        ContinueButton.Show(_game != null);
        ShowPanel(StartPanel);
    }

    private void OnNew(object sender, RoutedEventArgs e) => ShowStart();

    private void OnContinue(object sender, RoutedEventArgs e) => ShowGame();

    private async void OnStart(object sender, RoutedEventArgs e)
    {
        var level = (SudokuLevel)Array.FindIndex(_levels, l => l.IsChecked == true);
        var atOnce = AtOnceBox.IsChecked == true;
        (State.SudokuLevel, State.SudokuCheckAtOnce) = (level, atOnce);
        StartButtons.IsEnabled = false;
        var puzzle = await Task.Run(() => SudokuGenerator.Create(level, Random.Shared));
        StartButtons.IsEnabled = true;
        _game = new SudokuGame(puzzle, atOnce);
        State.Store.SaveSudoku(_game);
        ShowGame();
    }

    // ---- Spielen ----

    private void ShowGame()
    {
        ClearHint();
        Board.Game = _game;
        Board.Selected = -1;
        NotesBox.IsChecked = false;
        ShowPanel(GamePanel);
        Refresh();
        // Erst wenn die Seite sichtbar ist, lässt sich das Spielfeld für die Tastatur auswählen.
        Dispatcher.BeginInvoke(() => Board.Focus());
    }

    private void Refresh()
    {
        ScoreText.Text = Texts.Get("Sudoku_Score", LevelName(_game!.Puzzle.Level), _game.Points, _game.Mistakes);
        UndoButton.IsEnabled = _game.CanUndo;
        for (var i = 0; i < 9; i++)
            _digits[i].IsEnabled = _game.Values.Count(v => v == i + 1) < 9;
        Board.Refresh();
    }

    private void ShowHelp() => Say(Texts.Get(Board.Selected >= 0 && _game!.IsGiven(Board.Selected) ? "Sudoku_Given" : "Sudoku_Help"), scroll: false);

    private void Say(string text, string? next = null, bool scroll = true)
    {
        InfoText.Text = text;
        NextButton.Content = next;
        NextButton.Show(next != null);
        // Bei großer Schrift läge der Text sonst außerhalb.
        if (scroll)
            Dispatcher.BeginInvoke(() => InfoPanel.BringIntoView(), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void Enter(int digit)
    {
        var cell = Board.Selected;
        if (cell < 0 || _game!.IsGiven(cell))
        {
            ShowHelp();
            return;
        }
        ClearHint();
        if (NotesBox.IsChecked == true && digit != 0)
            _game.ToggleNote(cell, digit);
        else
            _game.Enter(cell, digit);
        AfterMove();
    }

    private void AfterMove()
    {
        if (_game!.IsSolved)
        {
            State.Store.FinishSudoku(_game);
            var solved = _game;
            _game = null;
            ShowStatistics(solved);
            return;
        }
        if (_game.IsFull || _game.CheckAtOnce && _game.HasWrong)
            Say(Texts.Get("Sudoku_Mistakes", _game.Check()));
        else
            ShowHelp();
        State.Store.SaveSudoku(_game);
        Refresh();
    }

    private void OnErase(object sender, RoutedEventArgs e) => Enter(0);

    private void OnUndo(object sender, RoutedEventArgs e)
    {
        ClearHint();
        _game!.Undo();
        AfterMove();
    }

    private void OnCheck(object sender, RoutedEventArgs e)
    {
        ClearHint();
        var wrong = _game!.Check();
        State.Store.SaveSudoku(_game);
        Refresh();
        Say(wrong == 0 ? Texts.Get("Sudoku_NoMistakes") : Texts.Get("Sudoku_Mistakes", wrong));
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!GamePanel.IsVisible || Keyboard.Modifiers != ModifierKeys.None && Keyboard.Modifiers != ModifierKeys.Control)
            return;
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key != Key.Z || !_game!.CanUndo)
                return;
            OnUndo(sender, e);
        }
        else if (e.Key is >= Key.D1 and <= Key.D9)
            Enter(e.Key - Key.D0);
        else if (e.Key is >= Key.NumPad1 and <= Key.NumPad9)
            Enter(e.Key - Key.NumPad0);
        else if (e.Key is Key.Delete or Key.Back)
            Enter(0);
        else if (Board.IsKeyboardFocused && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var cell = Math.Max(0, Board.Selected);
            var (row, column) = (cell / 9, cell % 9);
            if (Board.Selected >= 0)
                (row, column) = e.Key switch
                {
                    Key.Left => (row, Math.Max(0, column - 1)),
                    Key.Right => (row, Math.Min(8, column + 1)),
                    Key.Up => (Math.Max(0, row - 1), column),
                    _ => (Math.Min(8, row + 1), column),
                };
            Board.Selected = row * 9 + column;
        }
        else
            return;
        e.Handled = true;
    }

    // ---- Tipp in drei Schritten: Feld, Erklärung, Zahl ----

    private void OnHint(object sender, RoutedEventArgs e)
    {
        // Noch einmal „Tipp“ führt den angefangenen weiter.
        if (_hint is { Digit: > 0 })
        {
            OnNextHint(sender, e);
            return;
        }
        var hint = _game!.Hint();
        State.Store.SaveSudoku(_game);
        if (hint == null)
            return;
        if (hint.Digit > 0)
        {
            _hint = hint;
            _explained = false;
            Board.Target = hint.Target;
        }
        Board.Selected = hint.Target;
        Refresh();
        if (hint.Digit > 0)
            Say(Texts.Get("Sudoku_HintCell"), Texts.Get("Sudoku_HintWhy"));
        else
            Say(hint.Explanation);
    }

    private void OnNextHint(object sender, RoutedEventArgs e)
    {
        if (_hint is not { } hint)
            return;
        if (!_explained)
        {
            _explained = true;
            Board.Marked = hint.Cells;
            Board.Refresh();
            Say(hint.Explanation, Texts.Get("Sudoku_HintDigit"));
            return;
        }
        ClearHint();
        _game!.Apply(hint);
        Board.Selected = hint.Target;
        AfterMove();
        if (_game != null)
            Say(Texts.Get("Sudoku_HintDone", hint.Digit));
    }

    private void ClearHint()
    {
        _hint = null;
        Board.Target = -1;
        Board.Marked = [];
    }

    // ---- Drucken ----

    private void OnPrint(object sender, RoutedEventArgs e)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
            return;
        try
        {
            var page = PrintPage(_game!, new(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight));
            dialog.PrintVisual(page, Texts.Get("Nav_Sudoku"));
        }
        catch (Exception ex)
        {
            _shell.ShowProblem(ex);
        }
    }

    private static DockPanel PrintPage(SudokuGame game, Size size)
    {
        var margin = 56.0; // rund 1,5 cm
        var page = new DockPanel { Margin = new(margin), Width = Math.Max(100, size.Width - 2 * margin), Height = Math.Max(100, size.Height - 2 * margin) };
        var title = new TextBlock { Text = Texts.Get("Nav_Sudoku") + " · " + LevelName(game.Puzzle.Level), FontFamily = new("Segoe UI"), FontSize = 28, FontWeight = FontWeights.Bold, Margin = new(0, 0, 0, 20) };
        DockPanel.SetDock(title, Dock.Top);
        page.Children.Add(title);
        page.Children.Add(new SudokuBoard { ForPrint = true, Game = game, VerticalAlignment = VerticalAlignment.Top });
        page.Measure(size);
        page.Arrange(new(size));
        page.UpdateLayout();
        return page;
    }

    // ---- Statistik ----

    private void OnStatistics(object sender, RoutedEventArgs e) => ShowStatistics(null);

    private void ShowStatistics(SudokuGame? solved)
    {
        SolvedCard.Show(solved != null);
        if (solved != null)
            SolvedText.Text = solved.Mistakes == 0 ? Texts.Get("Sudoku_SolvedPerfect") : Texts.Get("Sudoku_SolvedText", solved.Points, solved.Mistakes);
        BackButton.Show(_game != null);

        Table.Children.Clear();
        Table.RowDefinitions.Clear();
        Table.ColumnDefinitions.Clear();
        var all = State.Store.GetSudokuStatistics();
        Row(true, Texts.Get("Sudoku_ColLevel"), Texts.Get("Sudoku_ColSolved"), Texts.Get("Sudoku_ColPerfect"), Texts.Get("Sudoku_ColPoints"), Texts.Get("Sudoku_ColAverage"), Texts.Get("Sudoku_ColHints"));
        foreach (var s in all)
            StatisticsRow(LevelName(s.Level), s, false);
        StatisticsRow(Texts.Get("Sudoku_Total"), new(default, all.Sum(s => s.Solved), all.Sum(s => s.Perfect), all.Sum(s => s.Points), all.Sum(s => s.Hints)), true);
        ShowPanel(StatisticsPanel);

        void StatisticsRow(string name, SudokuStatistics s, bool bold) =>
            Row(bold, name, s.Solved.ToString(), s.Perfect.ToString(), s.Points.ToString("N0", Texts.Culture), s.Solved == 0 ? "–" : s.Average.ToString("0.#", Texts.Culture), s.Hints.ToString());

        void Row(bool bold, params string[] cells)
        {
            var row = Table.RowDefinitions.Count;
            Table.RowDefinitions.Add(new());
            for (var i = 0; i < cells.Length; i++)
            {
                if (row == 0)
                    Table.ColumnDefinitions.Add(new() { Width = i == 0 ? new(1.3, GridUnitType.Star) : new(1, GridUnitType.Star) });
                var cell = new Border
                {
                    BorderBrush = (Brush)FindResource("Border"),
                    BorderThickness = new(0, 0, 0, 1),
                    Padding = new(4, 9, 4, 9),
                    Child = new TextBlock { Text = cells[i], FontSize = 18, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right },
                };
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, i);
                Table.Children.Add(cell);
            }
        }
    }
}
