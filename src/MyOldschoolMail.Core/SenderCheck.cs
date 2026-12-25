using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MimeKit;
using MimeKit.Cryptography;

namespace MyOldschoolMail.Core;

/// <param name="CanTrust">Die Adresse selbst ist der Zweifel; kennt der Benutzer sie, darf er die Warnung abschalten.</param>
public sealed record SenderWarning(string Text, bool CanTrust);

/// <summary>
/// Erkennt typische falsche Absender, z. B. eine angebliche Bank mit fremder Adresse. Geprüft wird nur auf diesem Computer.
/// Keine Warnung heißt nicht, dass eine E-Mail echt ist.
/// </summary>
public static partial class SenderCheck
{
    /// <param name="Words">Namen in Kleinbuchstaben; ab 6 Buchstaben zählen auch Zusammensetzungen wie „Kreissparkasse“.</param>
    private sealed record Brand(string Name, string[] Words, string[] Domains);

    // Eigene Domains der Unternehmen, Dezember 2026 über ihre Nameserver geprüft. Unterdomains gelten mit.
    private static readonly Brand[] Brands =
    [
        new("Erste Bank / Sparkasse", ["erste bank", "erstebank", "sparkasse"], ["erstebank.at", "sparkasse.at", "sparkasse.de", "erstegroup.com"]),
        new("Raiffeisen", ["raiffeisen"], ["raiffeisen.at", "raiffeisenbank.at", "raiffeisen.de", "rbinternational.com", "lagerhaus.at"]),
        new("Bank Austria", ["bank austria", "bankaustria", "unicredit"], ["bankaustria.at", "unicreditgroup.at", "unicreditgroup.eu", "unicredit.eu"]),
        new("BAWAG", ["bawag"], ["bawag.at", "bawagpsk.com", "bawaggroup.com"]),
        new("easybank", ["easybank"], ["easybank.at"]),
        new("Volksbank", ["volksbank"], ["volksbank.at"]),
        new("Oberbank", ["oberbank"], ["oberbank.at"]),
        new("bank99", ["bank99"], ["bank99.at"]),
        new("Santander", ["santander"], ["santanderconsumer.at", "santander.de"]),
        new("DKB", ["dkb"], ["dkb.de"]),
        new("ING", ["ing diba", "ing-diba"], ["ing.de", "ing.at"]),
        new("Commerzbank", ["commerzbank"], ["commerzbank.de", "commerzbank.com"]),
        new("Deutsche Bank", ["deutsche bank"], ["deutsche-bank.de", "db.com"]),
        new("Postbank", ["postbank"], ["postbank.de"]),
        new("comdirect", ["comdirect"], ["comdirect.de"]),
        new("N26", ["n26"], ["n26.com"]),
        new("Revolut", ["revolut"], ["revolut.com"]),
        new("PayPal", ["paypal"], ["paypal.com", "paypal.de", "paypal.at"]),
        new("Klarna", ["klarna"], ["klarna.com", "klarna.de", "klarna.at"]),
        new("Mastercard", ["mastercard"], ["mastercard.com"]),
        new("card complete", ["card complete", "cardcomplete"], ["cardcomplete.com"]),
        new("Amazon", ["amazon"], ["amazon.com", "amazon.de", "amazon.at", "amazon.co.uk", "amazon.it", "amazon.fr"]),
        new("eBay", ["ebay"], ["ebay.com", "ebay.de", "ebay.at"]),
        new("willhaben", ["willhaben"], ["willhaben.at"]),
        new("Netflix", ["netflix"], ["netflix.com"]),
        new("Microsoft", ["microsoft"], ["microsoft.com"]),
        new("Apple", ["apple"], ["apple.com"]),
        new("Google", ["google"], ["google.com", "youtube.com"]),
        new("Facebook", ["facebook"], ["facebook.com", "facebookmail.com", "meta.com"]),
        new("WhatsApp", ["whatsapp"], ["whatsapp.com"]),
        new("Österreichische Post", ["osterreichische post", "post ag"], ["post.at"]),
        new("Deutsche Post / DHL", ["deutsche post", "dhl"], ["dhl.com", "dhl.de", "dhl.at", "deutschepost.de"]),
        new("DPD", ["dpd"], ["dpd.at", "dpd.de", "dpd.com"]),
        new("GLS", ["gls"], ["gls-group.com", "gls-group.eu", "gls-austria.at", "gls-austria.com", "gls-germany.com"]),
        new("UPS", ["ups"], ["ups.com"]),
        new("FedEx", ["fedex"], ["fedex.com"]),
        new("A1", ["a1 telekom"], ["a1.at", "a1.net", "a1telekom.at"]),
        new("Magenta", ["magenta"], ["magenta.at", "t-mobile.at", "telekom.de"]),
        new("FinanzOnline", ["finanzonline", "finanz online"], ["gv.at"]),
        new("ID Austria", ["id austria", "id-austria"], ["gv.at"]),
        new("Gesundheitskasse", ["gesundheitskasse", "ogk"], ["oegk.at", "sozialversicherung.at"]),
    ];

    /// <summary>Hier kann jeder in wenigen Minuten eine Adresse anlegen; Banken und Ämter schreiben nicht von dort.</summary>
    private static readonly string[] FreeMail =
    [
        "gmail", "googlemail", "outlook", "hotmail", "live", "msn", "yahoo", "ymail", "gmx", "web", "icloud", "me", "aol", "mail", "proton", "protonmail",
    ];

    public static SenderWarning? Check(MimeMessage message, IReadOnlyCollection<Contact> contacts, IReadOnlyCollection<string> ownAddresses, SenderRule? rule)
    {
        if ((message.From.Mailboxes.FirstOrDefault() ?? message.Sender) is not { Address.Length: > 0 } from)
            return null;
        var address = from.Address;
        if (rule != SenderRule.Trusted && !ownAddresses.Contains(address, StringComparer.OrdinalIgnoreCase)
            && CheckAddress(MessageText.OneLine(from.Name), address, contacts) is { } text)
            return new(text, true);
        return FailedAuthentication(message) ? new(Texts.Get("Sender_NotConfirmed", address), false) : null;
    }

    private static string? CheckAddress(string name, string address, IReadOnlyCollection<Contact> contacts)
    {
        var domain = Providers.Domain(address);
        var names = Readings(name);
        var domains = Readings(ToUnicode(address[(address.LastIndexOf('@') + 1)..]));
        foreach (var brand in Brands)
        {
            if (brand.Domains.Any(d => domain == d || domain.EndsWith("." + d)))
                return null;
            if (brand.Words.Any(w => names.Any(n => Mentions(n, w))))
                return Texts.Get("Sender_Brand", brand.Name, address);
        }
        if (Brands.FirstOrDefault(b => b.Words.Any(w => !w.Contains(' ') && domains.Any(d => Mentions(d, w)))) is { } imitated)
            return Texts.Get("Sender_Lookalike", address, imitated.Name);

        if (AddressInName().Match(name) is { Success: true } shown && !HtmlView.SameSite(Providers.Domain(shown.Value), domain))
            return Texts.Get("Sender_OtherAddress", shown.Value, address);

        var provider = domain.Split('.')[0];
        if (domain.Count(c => c == '.') == 1 && FreeMail.Contains(provider) && Official().IsMatch(names[0]) && !names[0].Contains(provider))
            return Texts.Get("Sender_FreeMail", name, address);

        // Nur volle Namen; „Maria“ heißen zu viele.
        if (name.Contains(' ') && !contacts.Any(c => c.Address.Equals(address, StringComparison.OrdinalIgnoreCase))
            && contacts.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } known)
            return Texts.Get("Sender_Contact", known.Name, known.Address, address);
        return null;
    }

    /// <summary>
    /// Das Prüfergebnis des eigenen Anbieters. Er setzt seine Zeile ganz nach oben (RFC 8601); weiter unten stehende kann der Absender erfunden haben.
    /// </summary>
    private static bool FailedAuthentication(MimeMessage message) =>
        message.Headers.FirstOrDefault(h => h.Id == HeaderId.AuthenticationResults) is { } header
        && AuthenticationResults.TryParse(header.RawValue, out var results)
        && results.Results.Any(r => r.Method.Equals("dmarc", StringComparison.OrdinalIgnoreCase) && r.Result.Equals("fail", StringComparison.OrdinalIgnoreCase));

    private static bool Mentions(string text, string word) => word.Length >= 6
        ? text.Contains(word)
        : Regex.IsMatch(text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(word)}(?![\p{{L}}\p{{N}}])");

    private static string ToUnicode(string domain)
    {
        try
        {
            return new IdnMapping().GetUnicode(domain);
        }
        catch (ArgumentException)
        {
            return domain;
        }
    }

    /// <summary>Klein, ohne Akzente und unsichtbare Zeichen; gleich aussehende kyrillische und griechische Buchstaben werden lateinisch.</summary>
    private static string Fold(string s)
    {
        const string foreign = "аеорсухіјѕһԁӏкмтвнοαρνικτυε";
        const string latin = "aeopcyxijshdlkmtbhoapviktue";
        var sb = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormKD).ToLowerInvariant())
        {
            if (char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format)
                continue;
            var at = foreign.IndexOf(c);
            sb.Append(at < 0 ? c : latin[at]);
        }
        return sb.ToString();
    }

    /// <summary>Der Text selbst und wie er mit Tricks wie „paypa1“, „paypaI“ (großes i) oder „arnazon“ gemeint ist.</summary>
    private static string[] Readings(string s) => [Fold(s), Untrick(Fold(s)), Untrick(Fold(s.Replace('I', 'l')))];

    private static string Untrick(string s) => s.Replace('0', 'o').Replace('1', 'l').Replace('5', 's').Replace("rn", "m").Replace("vv", "w");

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+")] private static partial Regex AddressInName();
    [GeneratedRegex(@"bank\b|\b(kundenservice|kundendienst|kundensupport|support|sicherheitsabteilung|finanzamt|polizei|bundeskriminalamt|europol|interpol|zollamt|inkasso|gericht|staatsanwaltschaft|ministerium)\b")]
    private static partial Regex Official();
}
