using System.Text.Json;

namespace MyOldschoolMail.Core;

/// <param name="Cells">Hervorzuhebende Felder.</param>
/// <param name="Target">Das Feld, um das es geht.</param>
/// <param name="Digit">Was dort hingehört; 0 = dort steht ein Fehler.</param>
public sealed record SudokuHint(int Target, int Digit, string Explanation, IReadOnlyList<int> Cells);

/// <summary>Ein laufendes Spiel. Ein Fehler kostet einen Punkt, sobald er angezeigt wird, und derselbe Fehler nur einmal.</summary>
public sealed class SudokuGame
{
    private sealed record Saved(SudokuPuzzle Puzzle, bool CheckAtOnce, int[] Values, int[] Notes, int[] Mistakes, int[] Wrong, int Hints);

    private readonly HashSet<int> _mistakes;
    private readonly HashSet<int> _wrong;
    private readonly Stack<(int[] Values, int[] Notes)> _undo = new();
    private int _hintedCell = -1;

    public SudokuPuzzle Puzzle { get; }

    /// <summary>Fehler sofort zeigen statt erst am Ende.</summary>
    public bool CheckAtOnce { get; }
    public int[] Values { get; private set; }

    /// <summary>Notizen je Feld als Bits, Bit 0 = 1.</summary>
    public int[] Notes { get; private set; }
    public int Hints { get; private set; }

    public int Mistakes => _mistakes.Count;
    public int Points => Math.Max(0, 100 - Mistakes);
    public bool IsFull => !Values.Contains(0);
    public bool IsSolved => Values.SequenceEqual(Puzzle.Solution);
    public bool CanUndo => _undo.Count > 0;

    public bool IsGiven(int cell) => Puzzle.Givens[cell] != 0;

    public bool HasWrong => _wrong.Count > 0;

    /// <summary>Als falsch angezeigt.</summary>
    public bool IsWrong(int cell) => _wrong.Contains(cell);

    public SudokuGame(SudokuPuzzle puzzle, bool checkAtOnce)
        : this(new Saved(puzzle, checkAtOnce, (int[])puzzle.Givens.Clone(), new int[81], [], [], 0)) { }

    private SudokuGame(Saved s)
    {
        (Puzzle, CheckAtOnce, Values, Notes, Hints) = (s.Puzzle, s.CheckAtOnce, s.Values, s.Notes, s.Hints);
        _mistakes = [.. s.Mistakes];
        _wrong = [.. s.Wrong];
    }

    public string Save() => JsonSerializer.Serialize(new Saved(Puzzle, CheckAtOnce, Values, Notes, [.. _mistakes], [.. _wrong], Hints));

    public static SudokuGame? Load(string? json)
    {
        try
        {
            return string.IsNullOrEmpty(json) || JsonSerializer.Deserialize<Saved>(json) is not { Puzzle: { Givens.Length: 81, Solution.Length: 81 }, Values.Length: 81, Notes.Length: 81 } s
                ? null : new(s);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <param name="digit">0 = leeren.</param>
    public void Enter(int cell, int digit)
    {
        if (IsGiven(cell) || IsSolved)
            return;
        // Ein versehentlicher Doppelklick darf nichts ändern.
        if (digit == Values[cell] && (digit != 0 || Notes[cell] == 0))
            return;
        Remember();
        Put(cell, digit);
    }

    private void Put(int cell, int digit)
    {
        Values[cell] = digit;
        Notes[cell] = 0;
        _wrong.Remove(cell);
        if (digit == 0)
            return;
        // Auch bei einer falschen Zahl, sonst verrieten die Notizen den Fehler. „Rückgängig“ bringt sie zurück.
        foreach (var p in SudokuLogic.Peers[cell])
            Notes[p] &= ~(1 << (digit - 1));
        if (CheckAtOnce && digit != Puzzle.Solution[cell])
            Mark(cell);
    }

    public void ToggleNote(int cell, int digit)
    {
        if (IsGiven(cell) || Values[cell] != 0)
            return;
        Remember();
        Notes[cell] ^= 1 << (digit - 1);
    }

    private void Remember() => _undo.Push(((int[])Values.Clone(), (int[])Notes.Clone()));

    /// <summary>Nimmt die Eingabe zurück, nicht aber einen schon gezählten Fehler.</summary>
    public void Undo()
    {
        if (!_undo.TryPop(out var last))
            return;
        for (var c = 0; c < 81; c++)
            if (last.Values[c] != Values[c])
                _wrong.Remove(c);
        (Values, Notes) = last;
        if (CheckAtOnce)
            Check();
    }

    /// <summary>Markiert alle falschen Zahlen.</summary>
    /// <returns>Wie viele falsch sind.</returns>
    public int Check()
    {
        for (var c = 0; c < 81; c++)
            if (Values[c] != 0 && Values[c] != Puzzle.Solution[c])
                Mark(c);
        return _wrong.Count;
    }

    private void Mark(int cell)
    {
        _wrong.Add(cell);
        _mistakes.Add(cell * 10 + Values[cell]);
    }

    // ---- Tipps ----

    /// <summary>Tipps kosten keine Punkte, gezählt werden sie für die Statistik. Derselbe Tipp zählt nur einmal.</summary>
    public SudokuHint? Hint()
    {
        if (IsSolved)
            return null;
        SudokuHint hint;
        if (Check() > 0)
            hint = new(_wrong.Min(), 0, Texts.Get("Sudoku_HintWrong"), [.. _wrong]);
        else if (SudokuLogic.NextPlacement(Values) is { } steps)
        {
            var last = steps[^1];
            hint = new(last.Cells[0], SudokuLogic.Digits(last.Digits).Single(), string.Join("\n\n", steps.Select(s => Explain(s, steps.Count > 1))),
                [.. steps.SelectMany(s => s.Technique switch
                {
                    SudokuTechnique.HiddenSingle => SudokuLogic.Units[s.Units[0]],
                    SudokuTechnique.NakedSingle => [],
                    _ => s.Cells,
                }).Distinct()]);
        }
        else
        {
            var cell = Array.IndexOf(Values, 0);
            hint = new(cell, Puzzle.Solution[cell], Texts.Get("Sudoku_HintPlain"), []);
        }
        if (hint.Target != _hintedCell)
            Hints++;
        _hintedCell = hint.Target;
        return hint;
    }

    public void Apply(SudokuHint hint)
    {
        if (Values[hint.Target] == hint.Digit)
            return;
        Remember();
        Put(hint.Target, hint.Digit);
    }

    private static string Explain(SudokuStep s, bool combined)
    {
        var digits = string.Join(", ", SudokuLogic.Digits(s.Digits));
        var units = s.Units.Select(UnitName).ToArray();
        var cells = string.Join("; ", s.Cells.Select(CellName));
        return s.Technique switch
        {
            // Die gesuchte Zahl selbst nennt erst der dritte Schritt des Tipps.
            SudokuTechnique.HiddenSingle => Texts.Get(combined ? "Sudoku_WhyHiddenSingleAfter" : "Sudoku_WhyHiddenSingle", units[0]),
            SudokuTechnique.NakedSingle => Texts.Get(combined ? "Sudoku_WhyNakedSingleAfter" : "Sudoku_WhyNakedSingle"),
            SudokuTechnique.Pointing => Texts.Get("Sudoku_WhyPointing", digits, units[0], units[1]),
            SudokuTechnique.NakedSet => Texts.Get("Sudoku_WhyNakedSet", digits, units[0], cells),
            SudokuTechnique.HiddenSet => Texts.Get("Sudoku_WhyHiddenSet", digits, units[0], cells),
            SudokuTechnique.XWing => Texts.Get("Sudoku_WhyXWing", digits, units[0], units[1], units[2], units[3]),
            _ => Texts.Get("Sudoku_WhyXYWing", digits, CellName(s.Cells[0]), CellName(s.Cells[1]), CellName(s.Cells[2])),
        };
    }

    private static string UnitName(int unit) => Texts.Get(unit < 9 ? "Sudoku_Row" : unit < 18 ? "Sudoku_Column" : "Sudoku_Block", unit % 9 + 1);

    public static string CellName(int cell) => Texts.Get("Sudoku_Cell", cell / 9 + 1, cell % 9 + 1);
}

public sealed record SudokuStatistics(SudokuLevel Level, int Solved, int Perfect, int Points, int Hints)
{
    public double Average => Solved == 0 ? 0 : (double)Points / Solved;
}
