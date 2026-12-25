using System.Numerics;

namespace MyOldschoolMail.Core;

public enum SudokuLevel { Easy = 0, Medium = 1, Hard = 2, VeryHard = 3 }

public sealed record SudokuPuzzle(SudokuLevel Level, int[] Givens, int[] Solution);

public enum SudokuTechnique { HiddenSingle, NakedSingle, Pointing, NakedSet, HiddenSet, XWing, XYWing }

/// <summary>Ein Denkschritt. Felder zählen von 0 bis 80, Einheiten 0–8 Zeilen, 9–17 Spalten, 18–26 Blöcke.</summary>
/// <param name="Cells">Die Felder, auf die es ankommt; bei einer Zahl nur deren Feld.</param>
/// <param name="Digits">Die Zahlen als Bits, Bit 0 = 1.</param>
/// <param name="Removes">Feld und Zahl, die dadurch ausscheiden.</param>
/// <param name="Needs">Feld und Zahl, die dafür schon ausgeschieden sein müssen.</param>
public sealed record SudokuStep(SudokuTechnique Technique, int[] Cells, int Digits, int[] Units,
    IReadOnlyList<(int Cell, int Digit)> Removes, IReadOnlyList<(int Cell, int Digit)> Needs)
{
    public bool IsPlacement => Technique is SudokuTechnique.HiddenSingle or SudokuTechnique.NakedSingle;
}

/// <summary>Löst wie ein Mensch, Schritt für Schritt und ohne Raten. Davon leben die Einstufung und die Tipps.</summary>
public static class SudokuLogic
{
    private const int All = 0x1FF;
    public static readonly int[][] Units = [.. Enumerable.Range(0, 27).Select(u => Enumerable.Range(0, 9).Select(i => u < 9 ? u * 9 + i
        : u < 18 ? i * 9 + u - 9 : (u - 18) / 3 * 27 + (u - 18) % 3 * 3 + i / 3 * 9 + i % 3).ToArray())];
    public static readonly int[][] Peers = [.. Enumerable.Range(0, 81).Select(c => Units.Where(u => u.Contains(c)).SelectMany(u => u).Distinct().Where(p => p != c).ToArray())];

    private static int Bit(int digit) => 1 << (digit - 1);
    public static IEnumerable<int> Digits(int mask) => Enumerable.Range(1, 9).Where(d => (mask & Bit(d)) != 0);

    /// <summary>Mögliche Zahlen je Feld als Bits; ausgefüllte Felder haben 0.</summary>
    public static int[] Candidates(IReadOnlyList<int> values)
    {
        var result = new int[81];
        for (var c = 0; c < 81; c++)
            if (values[c] == 0)
            {
                result[c] = All;
                foreach (var p in Peers[c])
                    if (values[p] != 0)
                        result[c] &= ~Bit(values[p]);
            }
        return result;
    }

    /// <summary>Die nächste sicher bestimmbare Zahl mit den Überlegungen, die wirklich dafür nötig sind. Der letzte Schritt ist die Zahl.</summary>
    public static IReadOnlyList<SudokuStep>? NextPlacement(IReadOnlyList<int> values)
    {
        var start = Candidates(values);
        var now = (int[])start.Clone();
        var steps = new List<SudokuStep>();
        while (Next(now) is { } step)
        {
            steps.Add(step);
            if (step.IsPlacement)
                return OnlyNeeded(steps, start);
            foreach (var (cell, digit) in step.Removes)
                now[cell] &= ~Bit(digit);
        }
        return null;
    }

    private static List<SudokuStep> OnlyNeeded(List<SudokuStep> steps, int[] start)
    {
        var needed = new HashSet<(int, int)>();
        var result = new List<SudokuStep>();
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            if (i < steps.Count - 1 && !steps[i].Removes.Any(needed.Contains))
                continue;
            result.Insert(0, steps[i]);
            needed.ExceptWith(steps[i].Removes);
            needed.UnionWith(steps[i].Needs.Where(n => (start[n.Cell] & Bit(n.Digit)) != 0));
        }
        return result;
    }

    /// <summary>Wie schwer ein Rätsel ist; null, wenn es sich mit diesen Überlegungen nicht lösen lässt.</summary>
    public static SudokuTechnique? Hardest(IReadOnlyList<int> givens)
    {
        var values = givens.ToArray();
        var now = Candidates(values);
        var hardest = SudokuTechnique.HiddenSingle;
        while (values.Contains(0))
        {
            if (Next(now) is not { } step)
                return null;
            if (step.Technique > hardest)
                hardest = step.Technique;
            if (step.IsPlacement)
            {
                var cell = step.Cells[0];
                values[cell] = BitOperations.Log2((uint)step.Digits) + 1;
                now[cell] = 0;
                foreach (var p in Peers[cell])
                    now[p] &= ~step.Digits;
            }
            else
                foreach (var (cell, digit) in step.Removes)
                    now[cell] &= ~Bit(digit);
        }
        return hardest;
    }

    /// <summary>Der leichteste mögliche Schritt.</summary>
    private static SudokuStep? Next(int[] now) =>
        HiddenSingle(now) ?? NakedSingle(now) ?? Pointing(now) ?? NakedSet(now, 2) ?? HiddenSet(now, 2) ?? NakedSet(now, 3) ?? HiddenSet(now, 3) ?? XWing(now) ?? XYWing(now);

    private static SudokuStep? HiddenSingle(int[] now)
    {
        // Blöcke zuerst, das sieht man am leichtesten.
        for (var i = 26; i >= 0; i--)
        {
            var unit = Units[i];
            int once = 0, twice = 0;
            foreach (var c in unit)
            {
                twice |= once & now[c];
                once |= now[c];
            }
            once &= ~twice;
            if (once == 0)
                continue;
            var bit = once & -once;
            var cell = unit.First(c => (now[c] & bit) != 0);
            return new(SudokuTechnique.HiddenSingle, [cell], bit, [i], [], Absent(unit.Where(c => c != cell), bit));
        }
        return null;
    }

    private static SudokuStep? NakedSingle(int[] now)
    {
        for (var c = 0; c < 81; c++)
            if (BitOperations.PopCount((uint)now[c]) == 1)
                return new(SudokuTechnique.NakedSingle, [c], now[c], [], [], Absent([c], All & ~now[c]));
        return null;
    }

    /// <summary>Eine Zahl liegt in einem Block nur auf einer Linie oder auf einer Linie nur in einem Block.</summary>
    private static SudokuStep? Pointing(int[] now)
    {
        for (var from = 26; from >= 0; from--)
            foreach (var digit in Digits(All))
            {
                var bit = Bit(digit);
                var cells = Units[from].Where(c => (now[c] & bit) != 0).ToArray();
                if (cells.Length is < 2 or > 3)
                    continue;
                for (var to = from < 18 ? 18 : 0; to < (from < 18 ? 27 : 18); to++)
                {
                    if (!cells.All(Units[to].Contains))
                        continue;
                    var removes = Present(now, Units[to].Except(cells), bit);
                    if (removes.Count > 0)
                        return new(SudokuTechnique.Pointing, cells, bit, [from, to], removes, Absent(Units[from].Except(cells), bit));
                }
            }
        return null;
    }

    private static SudokuStep? NakedSet(int[] now, int size)
    {
        for (var u = 0; u < 27; u++)
            foreach (var cells in Choose([.. Units[u].Where(c => now[c] != 0 && BitOperations.PopCount((uint)now[c]) <= size)], size))
            {
                var digits = cells.Aggregate(0, (m, c) => m | now[c]);
                if (BitOperations.PopCount((uint)digits) != size)
                    continue;
                var removes = Present(now, Units[u].Except(cells), digits);
                if (removes.Count > 0)
                    return new(SudokuTechnique.NakedSet, cells, digits, [u], removes, Absent(cells, All & ~digits));
            }
        return null;
    }

    private static SudokuStep? HiddenSet(int[] now, int size)
    {
        for (var u = 0; u < 27; u++)
        {
            var open = Units[u].Where(c => now[c] != 0).ToArray();
            var possible = Digits(open.Aggregate(0, (m, c) => m | now[c])).Where(d => open.Count(c => (now[c] & Bit(d)) != 0) <= size).ToArray();
            foreach (var set in Choose(possible, size))
            {
                var digits = set.Aggregate(0, (m, d) => m | Bit(d));
                var cells = open.Where(c => (now[c] & digits) != 0).ToArray();
                if (cells.Length != size)
                    continue;
                var removes = Present(now, cells, All & ~digits);
                if (removes.Count > 0)
                    return new(SudokuTechnique.HiddenSet, cells, digits, [u], removes, Absent(Units[u].Except(cells), digits));
            }
        }
        return null;
    }

    private static SudokuStep? XWing(int[] now)
    {
        foreach (var digit in Digits(All))
            foreach (var first in new[] { 0, 9 })
            {
                var bit = Bit(digit);
                var lines = Enumerable.Range(first, 9).Where(u => Units[u].Count(c => (now[c] & bit) != 0) == 2).ToArray();
                foreach (var pair in Choose(lines, 2))
                {
                    var cells = pair.SelectMany(u => Units[u]).Where(c => (now[c] & bit) != 0).ToArray();
                    var cross = Enumerable.Range(9 - first, 9).Where(u => Units[u].Intersect(cells).Any()).ToArray();
                    if (cross.Length != 2)
                        continue;
                    var removes = Present(now, cross.SelectMany(u => Units[u]).Except(cells), bit);
                    if (removes.Count > 0)
                        return new(SudokuTechnique.XWing, cells, bit, [.. pair, .. cross], removes, Absent(pair.SelectMany(u => Units[u]).Except(cells), bit));
                }
            }
        return null;
    }

    private static SudokuStep? XYWing(int[] now)
    {
        bool Two(int c) => BitOperations.PopCount((uint)now[c]) == 2;
        for (var pivot = 0; pivot < 81; pivot++)
        {
            if (!Two(pivot))
                continue;
            foreach (var wings in Choose([.. Peers[pivot].Where(p => Two(p) && BitOperations.PopCount((uint)(now[p] & now[pivot])) == 1)], 2))
            {
                var shared = now[wings[0]] & now[wings[1]];
                if (BitOperations.PopCount((uint)shared) != 1 || (shared & now[pivot]) != 0)
                    continue;
                var removes = Present(now, Peers[wings[0]].Intersect(Peers[wings[1]]), shared);
                if (removes.Count > 0)
                    return new(SudokuTechnique.XYWing, [pivot, .. wings], shared, [], removes,
                        [.. new[] { pivot, wings[0], wings[1] }.SelectMany(c => Absent([c], All & ~now[c]))]);
            }
        }
        return null;
    }

    private static List<(int, int)> Present(int[] now, IEnumerable<int> cells, int digits) =>
        [.. cells.SelectMany(c => Digits(now[c] & digits).Select(d => (c, d)))];

    private static List<(int, int)> Absent(IEnumerable<int> cells, int digits) => [.. cells.SelectMany(c => Digits(digits).Select(d => (c, d)))];

    private static IEnumerable<int[]> Choose(int[] items, int count)
    {
        for (var i = 0; i < items.Length; i++)
            for (var j = i + 1; j < items.Length; j++)
                if (count == 2)
                    yield return [items[i], items[j]];
                else
                    for (var k = j + 1; k < items.Length; k++)
                        yield return [items[i], items[j], items[k]];
    }
}

/// <summary>Erfindet neue Rätsel mit genau einer Lösung, die immer ohne Raten zu finden ist.</summary>
public static class SudokuGenerator
{
    public static SudokuPuzzle Create(SudokuLevel level, Random random, CancellationToken ct = default)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var solution = new int[81];
            Fill(solution, random);
            var givens = Dig(solution, level switch { SudokuLevel.Easy => 40, SudokuLevel.Medium => 32, _ => 22 }, random);
            if (SudokuLogic.Hardest(givens) is { } hardest && LevelOf(hardest, givens.Count(v => v != 0)) == level)
                return new(level, givens, solution);
        }
    }

    public static SudokuLevel LevelOf(SudokuTechnique hardest, int givens) => hardest switch
    {
        SudokuTechnique.HiddenSingle or SudokuTechnique.NakedSingle => givens >= 38 ? SudokuLevel.Easy : SudokuLevel.Medium,
        SudokuTechnique.Pointing or SudokuTechnique.NakedSet => SudokuLevel.Hard,
        _ => SudokuLevel.VeryHard,
    };

    private static int[] Dig(int[] solution, int target, Random random)
    {
        var puzzle = (int[])solution.Clone();
        var left = 81;
        var order = Enumerable.Range(0, 41).ToArray();
        random.Shuffle(order);
        // Immer zwei gegenüberliegende Felder, wie in der Zeitung.
        foreach (var cell in order)
        {
            var other = 80 - cell;
            var count = cell == other ? 1 : 2;
            if (left - count < target)
                continue;
            puzzle[cell] = puzzle[other] = 0;
            if (CountSolutions(puzzle, 2) == 1)
                left -= count;
            else
                (puzzle[cell], puzzle[other]) = (solution[cell], solution[other]);
        }
        return puzzle;
    }

    private static bool Fill(int[] grid, Random random)
    {
        var (cell, options) = Tightest(grid);
        if (cell < 0)
            return true;
        var digits = SudokuLogic.Digits(options).ToArray();
        random.Shuffle(digits);
        foreach (var d in digits)
        {
            grid[cell] = d;
            if (Fill(grid, random))
                return true;
        }
        grid[cell] = 0;
        return false;
    }

    /// <summary>Zählt Lösungen, höchstens bis <paramref name="limit"/>.</summary>
    public static int CountSolutions(int[] grid, int limit)
    {
        var (cell, options) = Tightest(grid);
        if (cell < 0)
            return 1;
        var count = 0;
        for (var d = 1; d <= 9 && count < limit; d++)
            if ((options & (1 << (d - 1))) != 0)
            {
                grid[cell] = d;
                count += CountSolutions(grid, limit - count);
            }
        grid[cell] = 0;
        return count;
    }

    /// <summary>Das leere Feld mit den wenigsten Möglichkeiten, −1 = alles ausgefüllt.</summary>
    private static (int Cell, int Options) Tightest(int[] grid)
    {
        Span<int> used = stackalloc int[27];
        for (var c = 0; c < 81; c++)
            if (grid[c] != 0)
            {
                var bit = 1 << (grid[c] - 1);
                used[c / 9] |= bit;
                used[9 + c % 9] |= bit;
                used[18 + c / 27 * 3 + c % 9 / 3] |= bit;
            }
        var (best, options, fewest) = (-1, 0, 10);
        for (var c = 0; c < 81; c++)
            if (grid[c] == 0)
            {
                var free = 0x1FF & ~(used[c / 9] | used[9 + c % 9] | used[18 + c / 27 * 3 + c % 9 / 3]);
                var n = BitOperations.PopCount((uint)free);
                if (n < fewest)
                    (best, options, fewest) = (c, free, n);
            }
        return (best, options);
    }
}
