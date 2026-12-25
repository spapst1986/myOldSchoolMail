using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

public sealed class SudokuTests : IDisposable
{
    private readonly TempStore _t = new();
    private static SudokuPuzzle Puzzle(SudokuLevel level = SudokuLevel.Easy, int seed = 1) => SudokuGenerator.Create(level, new Random(seed));

    public void Dispose() => _t.Dispose();

    private static int Empty(SudokuGame g) => Array.IndexOf(g.Values, 0);
    private static int Wrong(SudokuGame g, int cell) => g.Puzzle.Solution[cell] % 9 + 1;

    [Theory]
    [InlineData(SudokuLevel.Easy)]
    [InlineData(SudokuLevel.Medium)]
    [InlineData(SudokuLevel.Hard)]
    [InlineData(SudokuLevel.VeryHard)]
    public void Every_puzzle_has_one_solution_and_hints_lead_to_it(SudokuLevel level)
    {
        for (var seed = 0; seed < 15; seed++)
        {
            var puzzle = Puzzle(level, seed);
            Assert.All(SudokuLogic.Units, u => Assert.Equal(9, u.Select(c => puzzle.Solution[c]).Distinct().Count()));
            Assert.Equal(1, SudokuGenerator.CountSolutions((int[])puzzle.Givens.Clone(), 2));
            Assert.Equal(level, SudokuGenerator.LevelOf(SudokuLogic.Hardest(puzzle.Givens)!.Value, puzzle.Givens.Count(v => v != 0)));

            var game = new SudokuGame(puzzle, true);
            while (!game.IsSolved)
            {
                var hint = game.Hint()!;
                Assert.Equal(puzzle.Solution[hint.Target], hint.Digit);
                Assert.DoesNotContain("{", hint.Explanation);
                game.Apply(hint);
            }
            Assert.Equal((100, puzzle.Givens.Count(v => v == 0)), (game.Points, game.Hints));
        }
    }

    [Fact]
    public void A_mistake_costs_one_point_and_the_same_mistake_only_once()
    {
        var game = new SudokuGame(Puzzle(), true);
        var cell = Empty(game);
        game.Enter(cell, Wrong(game, cell));
        Assert.True(game.IsWrong(cell));
        Assert.Equal(99, game.Points);

        game.Undo();
        Assert.False(game.IsWrong(cell));
        game.Enter(cell, Wrong(game, cell));
        Assert.Equal(99, game.Points);

        game.Enter(cell, game.Puzzle.Solution[cell]);
        Assert.False(game.HasWrong);
        Assert.Equal(99, game.Points);
    }

    [Fact]
    public void Checking_at_the_end_shows_and_counts_nothing_before()
    {
        var game = new SudokuGame(Puzzle(), false);
        var cell = Empty(game);
        game.Enter(cell, Wrong(game, cell));
        Assert.False(game.IsWrong(cell));
        Assert.Equal(100, game.Points);
        Assert.Equal(1, game.Check());
        Assert.True(game.IsWrong(cell));
        Assert.Equal(99, game.Points);
    }

    [Fact]
    public void A_hint_points_to_a_mistake_first_and_counts_once()
    {
        var game = new SudokuGame(Puzzle(), true);
        var cell = Empty(game);
        game.Enter(cell, Wrong(game, cell));
        Assert.Equal((cell, 0), (game.Hint()!.Target, game.Hint()!.Digit));
        Assert.Equal(1, game.Hints);
        Assert.Equal(99, game.Points);
    }

    [Fact]
    public void Givens_stay_and_undo_brings_back_notes()
    {
        var game = new SudokuGame(Puzzle(), true);
        var given = Array.FindIndex(game.Values, v => v != 0);
        game.Enter(given, 0);
        Assert.NotEqual(0, game.Values[given]);
        Assert.False(game.CanUndo);

        var cell = Empty(game);
        game.ToggleNote(cell, 3);
        game.ToggleNote(cell, 5);
        game.Enter(cell, game.Puzzle.Solution[cell]);
        Assert.Equal(0, game.Notes[cell]);
        game.Enter(cell, game.Puzzle.Solution[cell]); // Doppelklick
        game.Undo();
        Assert.Equal(0b10100, game.Notes[cell]);
    }

    [Fact]
    public void A_game_continues_after_a_restart_and_counts_once_when_solved()
    {
        var game = new SudokuGame(Puzzle(SudokuLevel.Hard), true);
        var cell = Empty(game);
        game.Enter(cell, Wrong(game, cell));
        var second = Array.FindIndex(game.Values, cell + 1, v => v == 0);
        game.ToggleNote(second, 4);
        _t.Store.SaveSudoku(game);

        var loaded = _t.Store.LoadSudoku()!;
        Assert.Equal(game.Save(), loaded.Save());
        Assert.True(loaded.IsWrong(cell));
        for (var c = 0; c < 81; c++)
            loaded.Enter(c, loaded.Puzzle.Solution[c]);
        Assert.True(loaded.IsSolved);
        _t.Store.FinishSudoku(loaded);

        Assert.Null(_t.Store.LoadSudoku());
        var statistics = _t.Store.GetSudokuStatistics();
        Assert.Equal(4, statistics.Count);
        Assert.Equal(new SudokuStatistics(SudokuLevel.Hard, 1, 0, 99, 0), statistics[2]);
        Assert.Equal(0, statistics[0].Average);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("kein json")]
    [InlineData("{}")]
    public void A_damaged_game_is_ignored(string? json) => Assert.Null(SudokuGame.Load(json));
}
