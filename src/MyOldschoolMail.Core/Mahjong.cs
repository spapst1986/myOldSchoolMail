namespace MyOldschoolMail.Core;

public enum MahjongLevel { Easy, Medium, Hard }

/// <summary>Die Bilder auf den Steinen. Jedes kommt gleich oft vor, und nur gleiche passen zusammen.</summary>
public static class MahjongTiles
{
    /// <summary>Je neun Kreise, Bambus und Schriftzeichen, vier Winde, drei Drachen, Blume, Schmetterling.</summary>
    public const int Count = 36;
    public const int Dot = 0, Bamboo = 9, Character = 18, Wind = 27, Dragon = 31, Flower = 34, Butterfly = 35;

    /// <summary>Die leichteren Stufen lassen weg, was sich am schwersten unterscheiden lässt.</summary>
    public static IEnumerable<int> For(MahjongLevel level) => Enumerable.Range(0, Count).Where(k => level switch
    {
        MahjongLevel.Easy => k is < Bamboo or >= Wind,
        MahjongLevel.Medium => k is < Character or >= Wind,
        _ => true,
    });

    public static string Name(int kind) => kind switch
    {
        < Bamboo => Texts.Get("Mahjong_Dot", kind + 1),
        < Character => Texts.Get("Mahjong_Bamboo", kind - Bamboo + 1),
        < Wind => Texts.Get("Mahjong_Character", kind - Character + 1),
        Wind => Texts.Get("Mahjong_East"),
        Wind + 1 => Texts.Get("Mahjong_South"),
        Wind + 2 => Texts.Get("Mahjong_West"),
        Wind + 3 => Texts.Get("Mahjong_North"),
        Dragon => Texts.Get("Mahjong_DragonRed"),
        Dragon + 1 => Texts.Get("Mahjong_DragonGreen"),
        Dragon + 2 => Texts.Get("Mahjong_DragonWhite"),
        Flower => Texts.Get("Mahjong_Flower"),
        _ => Texts.Get("Mahjong_Butterfly"),
    };
}

/// <summary>Ein Platz in halben Steinbreiten und -höhen, ein Stein ist also 2 × 2 groß. Z ist die Ebene, 0 = unten.</summary>
public readonly record struct MahjongPlace(int X, int Y, int Z);

/// <summary>Der Aufbau einer Stufe. Von unten nach oben sortiert.</summary>
public sealed class MahjongLayout
{
    public static readonly MahjongLayout Easy = new(10, 6, [[6, 8, 10, 10, 8, 6], [0, 4, 6, 6, 4], [0, 0, 2, 2]]);
    public static readonly MahjongLayout Medium = new(12, 7, [[8, 10, 12, 12, 12, 10, 8], [0, 4, 6, 6, 6, 4], [0, 0, 2, 4, 2], [0, 0, 0, 2]]);

    /// <summary>Die klassische „Schildkröte“.</summary>
    public static readonly MahjongLayout Hard = new(15, 8,
        [[12, 8, 10, 12, 12, 10, 8, 12], [0, 6, 6, 6, 6, 6, 6], [0, 0, 4, 4, 4, 4], [0, 0, 0, 2, 2]],
        new(0, 7, 0), new(26, 7, 0), new(28, 7, 0), new(13, 7, 4));

    public static MahjongLayout For(MahjongLevel level) => level switch
    {
        MahjongLevel.Easy => Easy,
        MahjongLevel.Medium => Medium,
        _ => Hard,
    };

    public IReadOnlyList<MahjongPlace> Places { get; }

    /// <summary>Breite und Höhe in Steinen.</summary>
    public int Columns { get; }
    public int Rows { get; }

    // Für jeden Platz: was auf ihm liegt und was links und rechts anstößt.
    private readonly int[][] _above, _left, _right;

    /// <param name="layers">Je Ebene und Zeile die Zahl der Steine, waagrecht zur Mitte ausgerichtet.</param>
    private MahjongLayout(int columns, int rows, int[][] layers, params MahjongPlace[] extra)
    {
        (Columns, Rows) = (columns, rows);
        // Die Schildkröte hat rechts einen Stein mehr als links, ihre Mitte liegt daher weiter links.
        var middle = columns / 2 * 2;
        Places = [.. layers.SelectMany((counts, z) => counts.SelectMany((n, row) => Enumerable.Range(0, n).Select(i => new MahjongPlace(middle - n + 2 * i, 2 * row, z))))
            .Concat(extra).OrderBy(p => p.Z).ThenBy(p => p.Y).ThenBy(p => p.X)];
        _above = Near((p, q) => q.Z == p.Z + 1 && Math.Abs(q.X - p.X) < 2 && Math.Abs(q.Y - p.Y) < 2);
        _left = Near((p, q) => q.Z == p.Z && q.X == p.X - 2 && Math.Abs(q.Y - p.Y) < 2);
        _right = Near((p, q) => q.Z == p.Z && q.X == p.X + 2 && Math.Abs(q.Y - p.Y) < 2);
    }

    private int[][] Near(Func<MahjongPlace, MahjongPlace, bool> test) =>
        [.. Places.Select(p => Enumerable.Range(0, Places.Count).Where(i => test(p, Places[i])).ToArray())];

    /// <param name="tiles">Bild je Platz, −1 = leer.</param>
    public bool IsCovered(int[] tiles, int place) => Any(tiles, _above[place]);

    public bool IsFree(int[] tiles, int place) =>
        tiles[place] >= 0 && !IsCovered(tiles, place) && !(Any(tiles, _left[place]) && Any(tiles, _right[place]));

    public List<int> Free(int[] tiles)
    {
        var free = new List<int>();
        for (var i = 0; i < tiles.Length; i++)
            if (IsFree(tiles, i))
                free.Add(i);
        return free;
    }

    private static bool Any(int[] tiles, int[] places)
    {
        foreach (var p in places)
            if (tiles[p] >= 0)
                return true;
        return false;
    }
}
