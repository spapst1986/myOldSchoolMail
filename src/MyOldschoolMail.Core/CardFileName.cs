using System.Text.RegularExpressions;

namespace MyOldschoolMail.Core;

/// <summary>Erkennt am Dateinamen, welche Karte ein Bild zeigt, zum Beispiel „Herz König.jpg“ oder „10_of_hearts.png“.</summary>
public static partial class CardFileName
{
    private static readonly string[] German = ["eichel|acorn", "laub|blatt|leaf|leaves", "herz|heart", "schell|bell"];
    private static readonly string[] French = ["kreuz|treff|club", "pik|spade", "herz|heart", "karo|diamond"];

    /// <summary>In der Reihenfolge von Cards.Unter bis Cards.Ace.</summary>
    private static readonly string[][] Ranks =
    [
        ["unter", "bube", "jack", "u", "b", "j"],
        ["ober", "dame", "queen", "o", "d", "q"],
        ["koenig", "king", "k"],
        ["10", "zehn", "zehner", "ten"],
        ["ass", "as", "ace", "sau", "daus", "a"],
    ];

    /// <returns>Nichts, wenn Farbe oder Wert fehlen oder nicht eindeutig sind.</returns>
    public static int? Parse(string file, bool german)
    {
        var name = Path.GetFileNameWithoutExtension(file).Normalize().ToLowerInvariant().Replace("ö", "oe");
        var suits = (german ? German : French).Select((words, suit) => (Suit: suit, Match: Regex.Match(name, $"({words})(en|n|s)?")))
            .Where(s => s.Match.Success).ToList();
        if (suits.Count != 1)
            return null;
        var words = Word().Matches(name.Remove(suits[0].Match.Index, suits[0].Match.Length).Insert(suits[0].Match.Index, " ")).Select(m => m.Value).ToHashSet();
        var ranks = Enumerable.Range(0, Ranks.Length).Where(r => Ranks[r].Any(words.Contains)).ToList();
        return ranks.Count == 1 ? Cards.Of(suits[0].Suit, ranks[0]) : null;
    }

    /// <summary>Zu welchem Blatt die Dateien gehören. Herz gibt es in beiden, die anderen Farben entscheiden.</summary>
    /// <param name="preferred">Gilt, wenn beide gleich gut passen.</param>
    public static bool IsGerman(IReadOnlyCollection<string> files, bool preferred)
    {
        int Count(bool german) => files.Select(f => Parse(f, german)).OfType<int>().Distinct().Count();
        return (Count(true) - Count(false)) switch { > 0 => true, < 0 => false, _ => preferred };
    }

    [GeneratedRegex(@"\d+|\p{L}+")]
    private static partial Regex Word();
}
