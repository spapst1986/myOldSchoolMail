using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

public sealed class MahjongTests : IDisposable
{
    private readonly TempStore _t = new();

    public void Dispose() => _t.Dispose();

    private static void TakeAnyPair(MahjongGame g, Random random)
    {
        var pairs = g.Layout.Free(g.Tiles).GroupBy(p => g.Tiles[p]).Where(x => x.Count() > 1).Select(x => x.ToArray()).ToArray();
        var pair = pairs[random.Next(pairs.Length)];
        random.Shuffle(pair);
        Assert.True(g.Take(pair[0], pair[1]));
    }

    private static void FollowHints(MahjongGame g)
    {
        while (!g.IsSolved)
        {
            var hint = g.Hint(new Random(1));
            Assert.NotNull(hint);
            Assert.True(g.Take(hint.Value.A, hint.Value.B));
        }
    }

    [Theory]
    [InlineData(MahjongLevel.Easy, 72)]
    [InlineData(MahjongLevel.Medium, 108)]
    [InlineData(MahjongLevel.Hard, 144)]
    public void Every_game_has_four_of_each_tile_and_can_be_finished(MahjongLevel level, int count)
    {
        Assert.Equal(4, MahjongLayout.All(level).Select(l => MahjongLayout.Name(l.Pattern)).Distinct().Count());
        foreach (var layout in MahjongLayout.All(level))
            Check(level, layout, count);
    }

    private static void Check(MahjongLevel level, MahjongLayout layout, int count)
    {
        Assert.Equal(count, layout.Places.Count);
        Assert.Equal(count, layout.Places.Distinct().Count());
        Assert.All(layout.Places, p => Assert.True(p.X >= 0 && p.Y >= 0 && p.X + 2 <= layout.Columns * 2 && p.Y + 2 <= layout.Rows * 2));
        // Nichts schwebt, und nichts steckt ineinander.
        foreach (var p in layout.Places)
        {
            Assert.True(p.Z == 0 || layout.Places.Any(q => q.Z == p.Z - 1 && Math.Abs(q.X - p.X) < 2 && Math.Abs(q.Y - p.Y) < 2));
            Assert.DoesNotContain(layout.Places, q => q != p && q.Z == p.Z && Math.Abs(q.X - p.X) < 2 && Math.Abs(q.Y - p.Y) < 2);
        }

        for (var seed = 0; seed < 10; seed++)
        {
            var game = new MahjongGame(level, layout, new Random(seed));
            Assert.DoesNotContain(-1, game.Tiles);
            Assert.All(game.Tiles.GroupBy(t => t), g => Assert.Equal(4, g.Count()));
            Assert.Equal(count, game.Left);
            FollowHints(game);
            Assert.Equal(count / 2, game.Hints);
        }
    }

    [Fact]
    public void Only_free_and_equal_tiles_can_be_taken()
    {
        var game = new MahjongGame(MahjongLevel.Hard, new Random(3));
        var top = game.Layout.Places.Count - 1;
        Assert.True(game.IsFree(top));
        var below = Enumerable.Range(0, top).Where(i => game.Layout.Places[i].Z == 3).ToArray();
        Assert.Equal(4, below.Length);
        Assert.All(below, i => Assert.True(game.IsCovered(i) && !game.IsFree(i)));

        var free = game.Layout.Free(game.Tiles);
        Assert.False(game.Take(top, top));
        Assert.False(game.Take(top, free.First(i => game.Tiles[i] != game.Tiles[top])));
        var blocked = Enumerable.Range(0, game.Tiles.Length).First(i => !game.IsFree(i) && free.Any(f => game.Tiles[f] == game.Tiles[i]));
        Assert.False(game.Take(blocked, free.First(f => game.Tiles[f] == game.Tiles[blocked])));
        Assert.Equal((144, false), (game.Left, game.CanUndo));
    }

    [Fact]
    public void When_stuck_shuffling_always_makes_the_rest_solvable()
    {
        var stuck = 0;
        for (var seed = 0; seed < 60; seed++)
        {
            var random = new Random(seed);
            var game = new MahjongGame((MahjongLevel)(seed % 3), MahjongLayout.All((MahjongLevel)(seed % 3))[seed / 3 % 4], random);
            while (!game.IsSolved && game.PossiblePairs > 0)
                TakeAnyPair(game, random);
            if (game.IsSolved)
                continue;
            stuck++;
            Assert.Null(game.Hint(random));
            Assert.Equal(0, game.Hints);
            var before = game.Tiles.Where(t => t >= 0).Order().ToArray();
            game.Shuffle(random);
            Assert.Equal(before, game.Tiles.Where(t => t >= 0).Order());
            FollowHints(game);
            Assert.Equal(1, game.Shuffles);
        }
        Assert.True(stuck > 10);
    }

    [Fact]
    public void Two_tiles_on_top_of_each_other_are_moved_when_shuffling()
    {
        var layout = MahjongLayout.All(MahjongLevel.Easy)[0];
        var tiles = Enumerable.Repeat(-1, layout.Places.Count).ToArray();
        tiles[^1] = 5;
        tiles[Enumerable.Range(0, tiles.Length).First(i => layout.Places[i] == layout.Places[^1] with { Z = 1 })] = 5;
        var game = MahjongGame.Load(System.Text.Json.JsonSerializer.Serialize(new { Level = 0, Tiles = tiles, Hints = 0, Shuffles = 0 }))!;
        Assert.Equal(0, game.PossiblePairs);
        game.Shuffle(new Random(1));
        Assert.Equal((2, 1), (game.Left, game.PossiblePairs));
    }

    [Fact]
    public void Hints_after_own_moves_never_break_and_undo_restores_everything()
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var random = new Random(seed);
            var game = new MahjongGame(MahjongLevel.Medium, random);
            var start = game.Tiles;
            for (var i = 0; i < 12 && game.PossiblePairs > 0; i++)
            {
                if (i % 3 == 2 && game.Hint(random) is { } hint)
                    Assert.True(game.Take(hint.A, hint.B));
                else
                    TakeAnyPair(game, random);
            }
            game.Shuffle(random);
            while (game.CanUndo)
                game.Undo();
            Assert.Equal(start, game.Tiles);
            FollowHints(game);
        }
    }

    [Fact]
    public void The_same_hint_counts_once()
    {
        var game = new MahjongGame(MahjongLevel.Easy, new Random(1));
        Assert.Equal(game.Hint(new Random(1)), game.Hint(new Random(2)));
        Assert.Equal(1, game.Hints);
    }

    [Fact]
    public void A_game_survives_a_restart_and_a_finished_one_is_counted_once()
    {
        var game = new MahjongGame(MahjongLevel.Medium, new Random(7));
        TakeAnyPair(game, new Random(7));
        _t.Store.SaveMahjong(game);
        var loaded = _t.Store.LoadMahjong()!;
        Assert.Equal((game.Level, 106), (loaded.Level, loaded.Left));
        Assert.Equal(game.Tiles, loaded.Tiles);
        FollowHints(loaded);
        loaded.Undo();
        loaded.Shuffle(new Random(1));
        FollowHints(loaded);
        _t.Store.FinishMahjong(loaded);
        Assert.Null(_t.Store.LoadMahjong());

        var other = new MahjongGame(MahjongLevel.Easy, new Random(1));
        _t.Store.FinishMahjong(other);
        var statistics = _t.Store.GetMahjongStatistics();
        Assert.Equal(3, statistics.Count);
        Assert.Equal(new(MahjongLevel.Easy, 1, 1, 0, 0), statistics[0]);
        Assert.Equal((1, 0, 1), (statistics[1].Solved, statistics[1].Alone, statistics[1].Shuffles));
        Assert.Equal(0, statistics[2].Solved);
    }

    [Fact]
    public void Games_from_version_1_3_without_a_pattern_can_be_continued()
    {
        var game = new MahjongGame(MahjongLevel.Hard, new Random(5));
        var old = System.Text.RegularExpressions.Regex.Replace(game.Save(), ",\"Pattern\":\\d+", "");
        Assert.DoesNotContain("Pattern", old);
        Assert.Equal((MahjongPattern.Turtle, 144), (MahjongGame.Load(old)!.Layout.Pattern, MahjongGame.Load(old)!.Left));

        var heart = new MahjongGame(MahjongLevel.Medium, MahjongLayout.All(MahjongLevel.Medium)[3], new Random(5));
        Assert.Equal(MahjongPattern.Heart, MahjongGame.Load(heart.Save())!.Layout.Pattern);
        Assert.Null(MahjongGame.Load(heart.Save().Replace("\"Pattern\":5", "\"Pattern\":6")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"Level":0,"Tiles":[1,1]}""")]
    [InlineData("""{"Level":9,"Tiles":[1,1]}""")]
    public void Damaged_games_are_dropped(string json) => Assert.Null(MahjongGame.Load(json));

    [Fact]
    public void Every_tile_has_a_name_in_both_languages()
    {
        Assert.Equal(MahjongTiles.Count, Enumerable.Range(0, MahjongTiles.Count).Select(MahjongTiles.Name).Distinct().Count());
        Assert.Equal(4, Texts.Get("Mahjong_WindLetters").Length);
    }
}
