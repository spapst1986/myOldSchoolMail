namespace MyOldschoolMail.Core;

/// <summary>Was in einem Link der Form „mailto:adresse?subject=…“ steht.</summary>
public sealed record MailtoLink(string To, string Cc, string Subject, string Body)
{
    private const string Scheme = "mailto:";
    private const int MaxLength = 30_000;

    /// <summary>
    /// Der Link kommt von fremden Seiten: Übernommen wird nur, was der Benutzer vor dem Senden sieht. Anhänge („attach“) und
    /// Blindkopien bleiben weg.
    /// </summary>
    /// <returns>Nichts, wenn es kein solcher Link ist.</returns>
    public static MailtoLink? Parse(string? link)
    {
        if (link == null || link.Length > MaxLength || !link.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
            return null;
        var parts = link[Scheme.Length..].Split('#')[0].Split('?', 2);
        var (to, cc, subject, body) = (new List<string> { Addresses(parts[0]) }, new List<string>(), "", "");
        foreach (var field in parts.Length < 2 ? [] : parts[1].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var (name, value) = field.Split('=', 2) is [var n, var v] ? (n, v) : (field, "");
            switch (name.ToLowerInvariant())
            {
                case "to":
                    to.Add(Addresses(value));
                    break;
                case "cc":
                    cc.Add(Addresses(value));
                    break;
                case "subject":
                    subject = MessageText.OneLine(Uri.UnescapeDataString(value));
                    break;
                case "body":
                    body = Uri.UnescapeDataString(value).Replace("\r\n", "\n").Replace('\r', '\n');
                    break;
            }
        }
        return new(Join(to), Join(cc), subject, body);
    }

    // Ein Beistrich trennt Adressen; gehört er zu einem Namen, steht er im Link als %2C.
    private static string Addresses(string text) => Join(text.Split(',').Select(a => MessageText.OneLine(Uri.UnescapeDataString(a)).Trim()));

    private static string Join(IEnumerable<string> parts) => string.Join("; ", parts.Where(p => p != ""));
}
