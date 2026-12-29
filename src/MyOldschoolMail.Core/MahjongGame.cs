using System.Text.Json;

namespace MyOldschoolMail.Core;

/// <summary>Zwei Plätze mit gleichen Steinen.</summary>
public readonly record struct MahjongPair(int A, int B);

public sealed record MahjongStatistics(MahjongLevel Level, int Solved, int Alone, int Hints, int Shuffles);

/// <summary>Ein laufendes Spiel. Es ist beim Austeilen und nach jedem Mischen sicher lösbar.</summary>
public sealed class MahjongGame
{
    private sealed record Saved(MahjongLevel Level, int[] Tiles, MahjongPair[]? Plan, int Hints, int Shuffles, MahjongPattern Pattern = MahjongPattern.Turtle);

    private readonly Stack<(int[] Tiles, MahjongPair[]? Plan)> _undo = new();

    // Ein Weg bis zum Ende, oder null, wenn gerade keiner bekannt ist.
    private MahjongPair[]? _plan;
    private MahjongPair? _hinted;

    public MahjongLevel Level { get; }
    public MahjongLayout Layout { get; }

    /// <summary>Bild je Platz des Aufbaus, −1 = abgeräumt.</summary>
    public int[] Tiles { get; private set; }
    public int Hints { get; private set; }
    public int Shuffles { get; private set; }

    public int Left => Tiles.Count(t => t >= 0);
    public bool IsSolved => Left == 0;
    public bool CanUndo => _undo.Count > 0;

    /// <summary>Wie viele Paare man jetzt nehmen könnte.</summary>
    public int PossiblePairs => Layout.Free(Tiles).GroupBy(p => Tiles[p]).Sum(g => g.Count() / 2);

    public bool IsFree(int place) => Layout.IsFree(Tiles, place);
    public bool IsCovered(int place) => Layout.IsCovered(Tiles, place);

    public MahjongGame(MahjongLevel level, Random random) : this(level, MahjongLayout.All(level)[0], random) { }

    public MahjongGame(MahjongLevel level, MahjongLayout layout, Random random)
    {
        (Level, Layout) = (level, layout);
        // Vier von jedem Bild.
        var kinds = MahjongTiles.For(level).SelectMany(k => new[] { k, k }).ToArray();
        (Tiles, _plan) = Deal([.. Enumerable.Range(0, Layout.Places.Count)], kinds, random);
    }

    private MahjongGame(Saved s, MahjongLayout layout)
    {
        (Level, Layout, Tiles, Hints, Shuffles) = (s.Level, layout, s.Tiles, s.Hints, s.Shuffles);
        _plan = s.Plan != null && Works(s.Plan) ? s.Plan : null;
    }

    public string Save() => JsonSerializer.Serialize(new Saved(Level, Tiles, _plan, Hints, Shuffles, Layout.Pattern));

    public static MahjongGame? Load(string? json)
    {
        try
        {
            if (string.IsNullOrEmpty(json) || JsonSerializer.Deserialize<Saved>(json) is not { Tiles: { } tiles } s || !Enum.IsDefined(s.Level)
                || MahjongLayout.All(s.Level).FirstOrDefault(l => l.Pattern == s.Pattern) is not { } layout
                || tiles.Length != layout.Places.Count || tiles.Any(t => t is < -1 or >= MahjongTiles.Count)
                || tiles.All(t => t < 0) || tiles.Where(t => t >= 0).GroupBy(t => t).Any(g => g.Count() % 2 != 0))
                return null;
            return new(s, layout);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ---- Züge ----

    /// <returns>false, wenn die beiden nicht zusammenpassen oder nicht frei sind.</returns>
    public bool Take(int a, int b)
    {
        if (a == b || !IsFree(a) || !IsFree(b) || Tiles[a] != Tiles[b])
            return false;
        Remember();
        var plan = _plan == null ? null : Without(_plan, a, b);
        Tiles = (int[])Tiles.Clone();
        Tiles[a] = Tiles[b] = -1;
        _plan = plan != null && Works(plan) ? plan : null;
        return true;
    }

    public void Undo()
    {
        if (_undo.TryPop(out var last))
            (Tiles, _plan, _hinted) = (last.Tiles, last.Plan, null);
    }

    /// <summary>Verteilt die übrigen Steine neu.</summary>
    public void Shuffle(Random random)
    {
        if (IsSolved)
            return;
        Remember();
        var places = Enumerable.Range(0, Tiles.Length).Where(i => Tiles[i] >= 0).ToArray();
        var kinds = Tiles.Where(t => t >= 0).Order().Where((_, i) => i % 2 == 0).ToArray();
        (Tiles, _plan) = Deal(places, kinds, random);
        Shuffles++;
    }

    private void Remember()
    {
        _undo.Push((Tiles, _plan));
        _hinted = null;
    }

    /// <summary>Tipps führen, wenn es geht, bis zum Ende. Derselbe Tipp zählt nur einmal.</summary>
    /// <returns>null, wenn kein Paar mehr geht.</returns>
    public MahjongPair? Hint(Random random)
    {
        if (_hinted != null)
            return _hinted;
        _plan ??= FindPlan(random);
        _hinted = _plan is [var first, ..] ? first : AnyPair();
        if (_hinted != null)
            Hints++;
        return _hinted;
    }

    private MahjongPair? AnyPair()
    {
        var pair = Layout.Free(Tiles).GroupBy(p => Tiles[p]).FirstOrDefault(g => g.Count() > 1)?.Take(2).ToArray();
        return pair == null ? null : new(pair[0], pair[1]);
    }

    // ---- Der Weg zum Ende ----

    /// <summary>Leert die Plätze paarweise und gibt jedem Paar dasselbe Bild. Rückwärts gelesen ist das ein lösbares Spiel.</summary>
    private (int[] Tiles, MahjongPair[] Plan) Deal(int[] places, int[] kinds, Random random)
    {
        kinds = (int[])kinds.Clone();
        for (var attempt = 1; ; attempt++)
        {
            // Zwei Steine übereinander gehen nie auf. Dann rücken die Steine nach unten, dort liegt jede Zeile offen.
            if (attempt == 200)
                places = [.. Enumerable.Range(0, places.Length)];
            random.Shuffle(kinds);
            var rest = new int[Layout.Places.Count];
            Array.Fill(rest, -1);
            foreach (var p in places)
                rest[p] = 0;
            var tiles = new int[rest.Length];
            Array.Fill(tiles, -1);
            var plan = new MahjongPair[kinds.Length];
            var done = 0;
            for (; done < kinds.Length; done++)
            {
                var free = Layout.Free(rest);
                if (free.Count < 2)
                    break;
                var a = free[random.Next(free.Count)];
                free.Remove(a);
                var b = free[random.Next(free.Count)];
                rest[a] = rest[b] = -1;
                tiles[a] = tiles[b] = kinds[done];
                plan[done] = new(a, b);
            }
            if (done == kinds.Length)
                return (tiles, plan);
        }
    }

    /// <summary>Der Plan nach dem Abräumen von a und b. Gehörten sie zu verschiedenen Paaren, bilden deren Partner ein neues.</summary>
    private static MahjongPair[] Without(MahjongPair[] plan, int a, int b)
    {
        bool Has(MahjongPair p, int x) => p.A == x || p.B == x;
        var (first, last) = (Array.FindIndex(plan, p => Has(p, a) || Has(p, b)), Array.FindLastIndex(plan, p => Has(p, a) || Has(p, b)));
        var list = plan.ToList();
        if (first != last)
        {
            int Partner(MahjongPair p) => p.A == a || p.A == b ? p.B : p.A;
            list[last] = new(Partner(plan[first]), Partner(plan[last]));
        }
        list.RemoveAt(first);
        return [.. list];
    }

    private bool Works(MahjongPair[] plan)
    {
        var tiles = (int[])Tiles.Clone();
        foreach (var (a, b) in plan)
        {
            if (a == b || a < 0 || b < 0 || a >= tiles.Length || b >= tiles.Length || tiles[a] != tiles[b] || !Layout.IsFree(tiles, a) || !Layout.IsFree(tiles, b))
                return false;
            tiles[a] = tiles[b] = -1;
        }
        return tiles.All(t => t < 0);
    }

    /// <summary>Spielt das Spiel oft zufällig zu Ende. Nicht jeder vorhandene Weg wird so gefunden.</summary>
    private MahjongPair[]? FindPlan(Random random)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            var tiles = (int[])Tiles.Clone();
            var plan = new List<MahjongPair>();
            while (true)
            {
                var groups = Layout.Free(tiles).GroupBy(p => tiles[p]).Where(g => g.Count() > 1).Select(g => g.ToArray()).ToArray();
                if (groups.Length == 0)
                    break;
                // Liegen alle Steine eines Bildes frei, kann man sie ohne Nachteil sofort nehmen.
                var group = groups.FirstOrDefault(g => g.Length == tiles.Count(t => t == tiles[g[0]])) ?? groups[random.Next(groups.Length)];
                random.Shuffle(group);
                plan.Add(new(group[0], group[1]));
                tiles[group[0]] = tiles[group[1]] = -1;
            }
            if (tiles.All(t => t < 0))
                return [.. plan];
        }
        return null;
    }
}
