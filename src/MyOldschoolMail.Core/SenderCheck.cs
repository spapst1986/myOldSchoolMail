using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MimeKit;
using MimeKit.Cryptography;

namespace MyOldschoolMail.Core;

public enum SenderLevel
{
    /// <summary>Eigene Bank, vom Anbieter des Benutzers bestätigt.</summary>
    Confirmed,
    /// <summary>Adresse der eigenen Bank, aber niemand hat sie geprüft.</summary>
    Unchecked,
    /// <summary>Echte Adresse einer Bank, bei der der Benutzer kein Konto eingetragen hat.</summary>
    OtherBank,
    /// <summary>Vermutlich gefälscht.</summary>
    False,
}

/// <param name="CanTrust">Die Adresse selbst ist der Zweifel; kennt der Benutzer sie, darf er die Warnung abschalten.</param>
/// <param name="Bank">Die Bank, um die es geht, sofern bekannt.</param>
public sealed record SenderNote(SenderLevel Level, string Text, bool CanTrust = false, string? Bank = null);

/// <summary>
/// Erkennt typische falsche Absender, z. B. eine angebliche Bank mit fremder Adresse. Geprüft wird nur auf diesem Computer.
/// Hat der Benutzer seine Banken eingetragen, fallen auch E-Mails aller anderen Banken auf.
/// Keine Warnung heißt nicht, dass eine E-Mail echt ist.
/// </summary>
public static partial class SenderCheck
{
    /// <param name="Words">Namen in Kleinbuchstaben; ab 6 Buchstaben zählen auch Zusammensetzungen wie „Kreissparkasse“.</param>
    private sealed record Brand(string Name, string[] Words, string[] Domains, bool IsBank = false)
    {
        public bool Owns(string domain) => Domains.Any(d => SafeDomain.Covers(d, domain));
    }

    // Eigene Domains der Unternehmen, Dezember 2026 über ihre Nameserver geprüft. Unterdomains gelten mit.
    private static readonly Brand[] Brands =
    [
        new("Erste Bank / Sparkasse", ["erste bank", "erstebank", "sparkasse"], ["erstebank.at", "sparkasse.at", "sparkasse.de", "erstegroup.com"], true),
        new("Raiffeisen", ["raiffeisen"], ["raiffeisen.at", "raiffeisenbank.at", "raiffeisen.de", "rbinternational.com", "lagerhaus.at"], true),
        new("Bank Austria", ["bank austria", "bankaustria", "unicredit"], ["bankaustria.at", "unicreditgroup.at", "unicreditgroup.eu", "unicredit.eu"], true),
        new("BAWAG", ["bawag"], ["bawag.at", "bawagpsk.com", "bawaggroup.com"], true),
        new("easybank", ["easybank"], ["easybank.at"], true),
        new("Volksbank", ["volksbank"], ["volksbank.at", "volksbankwien.at"], true),
        new("Oberbank", ["oberbank"], ["oberbank.at"], true),
        new("bank99", ["bank99"], ["bank99.at"], true),
        new("Santander", ["santander"], ["santanderconsumer.at", "santander.de"], true),
        new("DKB", ["dkb"], ["dkb.de"], true),
        new("ING", ["ing diba", "ing-diba"], ["ing.de", "ing.at"], true),
        new("Commerzbank", ["commerzbank"], ["commerzbank.de", "commerzbank.com"], true),
        new("Deutsche Bank", ["deutsche bank"], ["deutsche-bank.de", "db.com"], true),
        new("Postbank", ["postbank"], ["postbank.de"], true),
        new("comdirect", ["comdirect"], ["comdirect.de"], true),
        new("N26", ["n26"], ["n26.com"], true),
        new("Revolut", ["revolut"], ["revolut.com"], true),
        new("Hypo Tirol", ["hypo tirol"], ["hypotirol.com"], true),
        new("Hypo Vorarlberg", ["hypo vorarlberg"], ["hypovbg.at"], true),
        new("Hypo NOE", ["hypo noe"], ["hyponoe.at"], true),
        new("Hypo Oberösterreich", ["hypo oberosterreich", "hypo oo"], ["hypo.at"], true),
        new("Hypo Salzburg", ["hypo salzburg"], ["hyposalzburg.at"], true),
        new("BKS Bank", ["bks bank"], ["bks.at"], true),
        new("BTV", ["btv"], ["btv.at"], true),
        new("DADAT Bank", ["dadat"], ["dad.at"], true),
        new("Schelhammer Capital", ["schelhammer"], ["schelhammer.at"], true),
        new("Bankhaus Spängler", ["bankhaus spangler"], ["spaengler.at"], true),
        new("Dolomitenbank", ["dolomitenbank"], ["dolomitenbank.at"], true),
        new("Austrian Anadi Bank", ["anadi"], ["anadibank.com"], true),
        new("DenizBank", ["denizbank"], ["denizbank.at"], true),
        new("Sparda-Bank", ["sparda"], ["sparda.at", "sparda.de"], true),
        new("HypoVereinsbank", ["hypovereinsbank"], ["hypovereinsbank.de", "hvb.de"], true),
        new("TARGOBANK", ["targobank"], ["targobank.de"], true),
        new("Consorsbank", ["consorsbank"], ["consorsbank.de"], true),
        new("norisbank", ["norisbank"], ["norisbank.de"], true),
        new("GLS Bank", ["gls bank"], ["gls.de", "gls-bank.de"], true),
        new("apoBank", ["apobank"], ["apobank.de"], true),
        new("Trade Republic", ["trade republic", "traderepublic"], ["traderepublic.com"], true),
        new("PostFinance", ["postfinance"], ["postfinance.ch"], true),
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

    /// <summary>Banken zum Auswählen, jeweils mit ihrer wichtigsten Domain.</summary>
    public static IReadOnlyList<SafeDomain> KnownBanks { get; } =
        [.. Brands.Where(b => b.IsBank).Select(b => new SafeDomain(b.Domains[0], b.Name, true)).OrderBy(b => b.Name, StringComparer.Create(CultureInfo.GetCultureInfo("de-DE"), true))];

    public static bool IsFreeMail(string domain) => domain.Count(c => c == '.') == 1 && FreeMail.Contains(domain.Split('.')[0]);

    /// <summary>Das bekannte Unternehmen, nach dem eine Domain nur klingt; null, wenn sie echt oder unbekannt ist.</summary>
    public static string? Imitates(string domain) => Brands.Any(b => b.Owns(domain)) ? null : Imitated(domain, Brands)?.Name;

    /// <param name="mailServer">Server des Kontos, in dem die E-Mail liegt; davon hängt ab, wessen Bestätigung zählt.</param>
    public static SenderNote? Check(MimeMessage message, IReadOnlyCollection<Contact> contacts, IReadOnlyCollection<string> ownAddresses, SenderRule? rule,
        IReadOnlyCollection<SafeDomain> safe, string mailServer = "")
    {
        if ((message.From.Mailboxes.FirstOrDefault() ?? message.Sender) is not { Address.Length: > 0 } from)
            return null;
        var address = from.Address;
        var domain = SafeDomain.ToAscii(Providers.Domain(address));
        var banks = safe.Where(s => s.IsBank).ToList();
        var bank = banks.FirstOrDefault(b => b.Covers(domain))
            ?? banks.FirstOrDefault(b => Brands.Any(x => x.IsBank && x.Owns(b.Domain) && x.Owns(domain)));
        var trusted = rule == SenderRule.Trusted || ownAddresses.Contains(address, StringComparer.OrdinalIgnoreCase);

        if (!trusted && bank == null && !safe.Any(s => s.Covers(domain)) && CheckAddress(MessageText.OneLine(from.Name), address, contacts, banks) is { } doubt)
            return doubt;
        if (FailedAuthentication(message))
            return new(SenderLevel.False, Texts.Get("Sender_NotConfirmed", address));
        if (bank != null)
            return ConfirmedBy(message, domain, mailServer)
                ? new(SenderLevel.Confirmed, Texts.Get("Sender_BankConfirmed"), Bank: bank.Name)
                : new(SenderLevel.Unchecked, Texts.Get("Sender_BankUnchecked", bank.Name), Bank: bank.Name);
        if (!trusted && banks.Count > 0 && !safe.Any(s => s.Covers(domain)) && Brands.FirstOrDefault(b => b.IsBank && b.Owns(domain)) is { } other && !IsOwn(other, banks))
            return new(SenderLevel.OtherBank, Texts.Get("Sender_OtherBank", other.Name), Bank: other.Name);
        return null;
    }

    /// <summary>Auch „Sparkasse Musterstadt“ mit eigener Domain gehört zur Sparkasse.</summary>
    private static bool IsOwn(Brand brand, IEnumerable<SafeDomain> banks) =>
        banks.Any(b => brand.Owns(b.Domain) || brand.Words.Any(w => Mentions(Fold(b.Name), w)));

    private static SenderNote? CheckAddress(string name, string address, IReadOnlyCollection<Contact> contacts, IReadOnlyCollection<SafeDomain> banks)
    {
        var domain = SafeDomain.ToAscii(Providers.Domain(address));
        var names = Readings(name);
        if (banks.Count > 0 && Brands.Any(b => b.IsBank && b.Owns(domain)))
            return null;

        // Die eigenen Banken zuerst, auch solche, die das Programm sonst nicht kennt.
        Brand[] own = [.. banks.Select(b => new Brand(b.Name, OwnWords(b), [b.Domain], true))];
        SenderNote Doubt(Brand brand, string key) =>
            banks.Count == 0 || !brand.IsBank ? new(SenderLevel.False, Texts.Get(key, key == "Sender_Brand" ? [brand.Name, address] : [address, brand.Name]), true, brand.IsBank ? brand.Name : null)
            : own.Contains(brand) || IsOwn(brand, banks) ? new(SenderLevel.False, Texts.Get("Sender_NotYourBank", brand.Name, address), Bank: brand.Name)
            : new(SenderLevel.False, Texts.Get("Sender_OtherBankFalse", brand.Name, address), Bank: brand.Name);

        foreach (var brand in own.Concat(Brands))
        {
            if (brand.Owns(domain))
                return null;
            if (brand.Words.Any(w => names.Any(n => Mentions(n, w))))
                return Doubt(brand, "Sender_Brand");
        }
        if (Imitated(address[(address.LastIndexOf('@') + 1)..], own.Concat(Brands)) is { } imitated)
            return Doubt(imitated, "Sender_Lookalike");

        if (AddressInName().Match(name) is { Success: true } shown && !HtmlView.SameSite(Providers.Domain(shown.Value), domain))
            return new(SenderLevel.False, Texts.Get("Sender_OtherAddress", shown.Value, address), true);

        if (IsFreeMail(domain) && Official().IsMatch(names[0]) && !names[0].Contains(domain.Split('.')[0]))
            return new(SenderLevel.False, Texts.Get("Sender_FreeMail", name, address), true);

        // Nur volle Namen; „Maria“ heißen zu viele.
        if (name.Contains(' ') && !contacts.Any(c => c.Address.Equals(address, StringComparison.OrdinalIgnoreCase))
            && contacts.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } known)
            return new(SenderLevel.False, Texts.Get("Sender_Contact", known.Name, known.Address, address), true);
        return null;
    }

    private static string[] OwnWords(SafeDomain bank)
    {
        // „Bank“ allein steht in zu vielen Namen.
        var name = Fold(bank.Name).Trim();
        var label = bank.Domain.Split('.')[^2];
        return [.. name.Length >= 3 && name is not ("bank" or "meine bank") ? new[] { name } : [], .. label.Length >= 6 ? new[] { label } : []];
    }

    private static Brand? Imitated(string domain, IEnumerable<Brand> brands)
    {
        var readings = Readings(ToUnicode(domain));
        return brands.FirstOrDefault(b => b.Words.Any(w => !w.Contains(' ') && readings.Any(d => Mentions(d, w))));
    }

    /// <summary>
    /// Hat der Anbieter des Benutzers bestätigt, dass die E-Mail von dieser Domain kommt? Es zählt nur seine oberste Zeile. Bei Anbietern,
    /// deren Zeile wir nicht sicher erkennen, lautet die Antwort immer Nein, denn sonst könnte sich ein Betrüger selbst bestätigen.
    /// </summary>
    private static bool ConfirmedBy(MimeMessage message, string domain, string mailServer)
    {
        // Mehrere Absender: Welcher davon geprüft wurde, ist nicht eindeutig.
        if (message.From.Mailboxes.Count() != 1 || message.Headers.Count(h => h.Id == HeaderId.From) != 1
            || message.Headers.FirstOrDefault(h => h.Id == HeaderId.AuthenticationResults) is not { } header
            || !AuthenticationResults.TryParse(header.RawValue, out var results))
            return false;
        var id = results.AuthenticationServiceIdentifier?.ToLowerInvariant() ?? "";
        var byProvider = mailServer.ToLowerInvariant() switch
        {
            "imap.gmail.com" or "pop.gmail.com" => id == "mx.google.com",
            "imap.mail.yahoo.com" or "pop.mail.yahoo.com" => id.EndsWith(".yahoo.com"),
            // Microsoft nennt sich in der Zeile nicht.
            "outlook.office365.com" => id == "",
            _ => false,
        };
        return byProvider && results.Results.Where(r => r.Method.Equals("dmarc", StringComparison.OrdinalIgnoreCase)).ToList() is [var dmarc]
            && dmarc.Result.Equals("pass", StringComparison.OrdinalIgnoreCase)
            // Bei Unterdomains nennt Gmail die Hauptdomain.
            && dmarc.Properties.Any(p => p.PropertyType == "header" && p.Property == "from" && p.Value.Contains('.') && SafeDomain.Covers(SafeDomain.ToAscii(p.Value), domain));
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
