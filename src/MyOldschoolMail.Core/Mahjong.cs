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

public enum MahjongPattern { Turtle, Pyramid, Fortress, Butterfly, Crown, Heart, Cat, Dragon }

/// <summary>Ein Legemuster. Die Plätze sind von unten nach oben sortiert.</summary>
public sealed class MahjongLayout
{
    /// <summary>
    /// Die Muster jeder Stufe, das erste ist die Voreinstellung. Außer der Schildkröte steht jede Ziffer für einen Platz und dafür,
    /// wie viele Steine dort übereinander liegen. Alle Ziffern zusammen ergeben 72, 108 oder 144.
    /// </summary>
    private static readonly MahjongLayout[] Easy =
    [
        new(MahjongPattern.Turtle, 10, 6, Centered(10, [[6, 8, 10, 10, 8, 6], [0, 4, 6, 6, 4], [0, 0, 2, 2]])),
        new(MahjongPattern.Pyramid,
            "1111111111",
            "1122222211",
            "1123333211",
            "1122222211",
            "1111111111"),
        new(MahjongPattern.Fortress,
            "4222222224",
            "2000000002",
            "2001111002",
            "2001111002",
            "2000000002",
            "4222222224"),
        new(MahjongPattern.Butterfly,
            "22100000122",
            "22210101222",
            "12221212221",
            "01211211210",
            "12110101121",
            "12000000021"),
    ];

    private static readonly MahjongLayout[] Medium =
    [
        new(MahjongPattern.Turtle, 12, 7, Centered(12, [[8, 10, 12, 12, 12, 10, 8], [0, 4, 6, 6, 6, 4], [0, 0, 2, 4, 2], [0, 0, 0, 2]])),
        new(MahjongPattern.Pyramid,
            "1111111111",
            "1222222221",
            "1233443321",
            "1233443321",
            "1222222221",
            "1111111111"),
        new(MahjongPattern.Crown,
            "2000003000002",
            "2100023200012",
            "2210123210122",
            "2221222221222",
            "1222222222221",
            "1212123212121"),
        new(MahjongPattern.Heart,
            "0012100012100",
            "0122210122210",
            "1224221224221",
            "0122323232210",
            "0012232322100",
            "0001222221000",
            "0000012100000"),
    ];

    private static readonly MahjongLayout[] Hard =
    [
        // Die klassische Form mit den drei Steinen an den Seiten und einem ganz oben.
        new(MahjongPattern.Turtle, 15, 8,
            [.. Centered(14, [[12, 8, 10, 12, 12, 10, 8, 12], [0, 6, 6, 6, 6, 6, 6], [0, 0, 4, 4, 4, 4], [0, 0, 0, 2, 2]]),
                new(0, 7, 0), new(26, 7, 0), new(28, 7, 0), new(13, 7, 4)]),
        new(MahjongPattern.Fortress,
            "42222222222224",
            "20000000000002",
            "20002222220002",
            "20002333320002",
            "20002333320002",
            "20002222220002",
            "20000000000002",
            "42222222222224"),
        new(MahjongPattern.Cat,
            "2100000000012",
            "2210000000122",
            "2222222222222",
            "2200222220022",
            "2211233321122",
            "1222234322221",
            "0122111112210",
            "0012222222100"),
        new(MahjongPattern.Dragon,
            "02200000210000",
            "33320002222000",
            "03330001222100",
            "00333022222000",
            "00033333333002",
            "00003333333302",
            "00003300330222",
            "00022000220220"),
    ];

    public static IReadOnlyList<MahjongLayout> All(MahjongLevel level) => level switch
    {
        MahjongLevel.Easy => Easy,
        MahjongLevel.Medium => Medium,
        _ => Hard,
    };

    public MahjongPattern Pattern { get; }

    public IReadOnlyList<MahjongPlace> Places { get; }

    /// <summary>Breite und Höhe in Steinen.</summary>
    public int Columns { get; }
    public int Rows { get; }

    // Für jeden Platz: was auf ihm liegt und was links und rechts anstößt.
    private readonly int[][] _above, _left, _right;

    private MahjongLayout(MahjongPattern pattern, params string[] heights) : this(pattern, heights[0].Length, heights.Length,
        heights.SelectMany((line, row) => line.SelectMany((n, column) => Enumerable.Range(0, n - '0').Select(z => new MahjongPlace(2 * column, 2 * row, z))))) { }

    private MahjongLayout(MahjongPattern pattern, int columns, int rows, IEnumerable<MahjongPlace> places)
    {
        (Pattern, Columns, Rows) = (pattern, columns, rows);
        Places = [.. places.OrderBy(p => p.Z).ThenBy(p => p.Y).ThenBy(p => p.X)];
        _above = Near((p, q) => q.Z == p.Z + 1 && Math.Abs(q.X - p.X) < 2 && Math.Abs(q.Y - p.Y) < 2);
        _left = Near((p, q) => q.Z == p.Z && q.X == p.X - 2 && Math.Abs(q.Y - p.Y) < 2);
        _right = Near((p, q) => q.Z == p.Z && q.X == p.X + 2 && Math.Abs(q.Y - p.Y) < 2);
    }

    /// <param name="layers">Je Ebene und Zeile die Zahl der Steine, waagrecht zur Mitte ausgerichtet.</param>
    private static IEnumerable<MahjongPlace> Centered(int columns, int[][] layers) => layers.SelectMany((counts, z) =>
        counts.SelectMany((n, row) => Enumerable.Range(0, n).Select(i => new MahjongPlace(columns - n + 2 * i, 2 * row, z))));

    public static string Name(MahjongPattern pattern) => pattern switch
    {
        MahjongPattern.Turtle => Texts.Get("Mahjong_Turtle"),
        MahjongPattern.Pyramid => Texts.Get("Mahjong_Pyramid"),
        MahjongPattern.Fortress => Texts.Get("Mahjong_Fortress"),
        MahjongPattern.Butterfly => Texts.Get("Mahjong_Butterfly"),
        MahjongPattern.Crown => Texts.Get("Mahjong_Crown"),
        MahjongPattern.Heart => Texts.Get("Mahjong_Heart"),
        MahjongPattern.Cat => Texts.Get("Mahjong_Cat"),
        _ => Texts.Get("Mahjong_Dragon"),
    };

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
