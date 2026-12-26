using System.Globalization;
using System.Text.RegularExpressions;

namespace MyOldschoolMail.Core;

public enum DomainProblem { None, Invalid, FreeMail, TooWide }

/// <summary>Eine Domain, die der Benutzer als sicher eingetragen hat. Sie gilt samt allem, was davor steht, z. B. news.volksbank.at.</summary>
/// <param name="Domain">Klein und in ASCII-Schreibweise.</param>
public sealed partial record SafeDomain(string Domain, string Name, bool IsBank)
{
    public bool Covers(string domain) => Covers(Domain, domain);

    /// <summary>Was die Sprachausgabe vorliest.</summary>
    public override string ToString() => Name == Domain ? Domain : $"{Name}, {Domain}";

    public static bool Covers(string safe, string domain) => domain == safe || domain.EndsWith("." + safe, StringComparison.Ordinal);

    /// <summary>Versteht volksbank.at, @volksbank.at, *@volksbank.at, eine ganze E-Mail-Adresse und eine Internetadresse.</summary>
    public static DomainProblem Parse(string input, out string domain)
    {
        var s = Scheme().Replace(input.Trim(), "");
        s = s[(s.LastIndexOf('@') + 1)..].Split('/', '?', '#')[0].Trim().TrimEnd('.');
        if (s.StartsWith("*."))
            s = s[2..];
        if (s.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
            s = s[4..];
        domain = ToAscii(s);
        if (!Valid().IsMatch(domain))
            return TopLevel().IsMatch(domain) ? DomainProblem.TooWide : DomainProblem.Invalid;
        if (Shared().IsMatch(domain))
            return DomainProblem.TooWide;
        return SenderCheck.IsFreeMail(domain) || Providers.FindKnown(domain) != null || OtherFreeMail.Contains(domain) ? DomainProblem.FreeMail : DomainProblem.None;
    }

    public static string ToAscii(string domain)
    {
        try
        {
            return new IdnMapping().GetAscii(domain).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return domain.ToLowerInvariant();
        }
    }

    private static readonly string[] OtherFreeMail =
    [
        "chello.at", "drei.at", "inode.at", "kabsi.at", "liwest.at", "utanet.at", "tele2.at", "arcor.de", "freenet.de", "posteo.de", "mailbox.org", "vodafone.de",
        "bluewin.ch", "hispeed.ch", "tuta.com", "tutanota.com", "zoho.com", "yandex.com", "qq.com",
    ];

    [GeneratedRegex(@"^(mailto:|https?://)", RegexOptions.IgnoreCase)] private static partial Regex Scheme();
    [GeneratedRegex(@"^([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z][a-z0-9-]*[a-z0-9]$")] private static partial Regex Valid();
    [GeneratedRegex(@"^\.?[a-z]{2,}$")] private static partial Regex TopLevel();
    [GeneratedRegex(@"^(co|or|ac|gv|com|net|org|gov|edu)\.[a-z]{2}$")] private static partial Regex Shared();
}
