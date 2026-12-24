using System.Xml.Linq;

namespace MyOldschoolMail.Core;

public sealed record ProviderSettings(ServerAddress? Imap, ServerAddress? Pop, ServerAddress Smtp, bool UserIsLocalPart = false)
{
    public Account Apply(Account account, IncomingKind kind)
    {
        // Nicht jeder Anbieter hat beides, z. B. iCloud kein POP.
        if (kind == IncomingKind.Pop && Pop == null)
            kind = IncomingKind.Imap;
        else if (kind == IncomingKind.Imap && Imap == null)
            kind = IncomingKind.Pop;
        return account with
        {
            Kind = kind,
            Incoming = (kind == IncomingKind.Imap ? Imap : Pop)!,
            Outgoing = Smtp,
            UserName = UserIsLocalPart ? account.Address.Split('@')[0] : account.Address,
        };
    }
}

/// <summary>
/// Findet zur E-Mail-Adresse die Serverdaten: erst die eingebaute Liste, dann die öffentliche Mozilla-Datenbank
/// (dorthin geht nur der Teil nach dem @), zuletzt die üblichen Namen.
/// Die eingebauten Daten stammen aus https://github.com/thunderbird/autoconfig.
/// </summary>
public static class Providers
{
    private static ServerAddress Ssl(string host, int port) => new(host, port, Encryption.Ssl);
    private static ServerAddress Tls(string host) => new(host, 587, Encryption.StartTls);

    private static readonly (string[] Domains, ProviderSettings Settings)[] Known =
    [
        (["gmx.at", "gmx.de", "gmx.net", "gmx.ch", "gmx.eu", "gmx.org", "gmx.info", "gmx.biz"],
            new(Ssl("imap.gmx.net", 993), Ssl("pop.gmx.net", 995), Ssl("mail.gmx.net", 465))),
        (["web.de", "email.de"],
            new(Ssl("imap.web.de", 993), Ssl("pop3.web.de", 995), Ssl("smtp.web.de", 465), UserIsLocalPart: true)),
        (["gmail.com", "googlemail.com"],
            new(Ssl("imap.gmail.com", 993), Ssl("pop.gmail.com", 995), Ssl("smtp.gmail.com", 465))),
        (["aon.at", "a1.net", "a1.at"],
            new(Ssl("securemail.a1.net", 993), Ssl("securemail.a1.net", 995), Tls("securemail.a1.net"))),
        (["t-online.de", "magenta.de"],
            new(Ssl("secureimap.t-online.de", 993), Ssl("securepop.t-online.de", 995), Ssl("securesmtp.t-online.de", 465))),
        (["icloud.com", "me.com", "mac.com"],
            new(Ssl("imap.mail.me.com", 993), null, Tls("smtp.mail.me.com"))),
        (["yahoo.com", "yahoo.de", "yahoo.at", "ymail.com", "rocketmail.com"],
            new(Ssl("imap.mail.yahoo.com", 993), Ssl("pop.mail.yahoo.com", 995), Ssl("smtp.mail.yahoo.com", 465))),
    ];

    public static string Domain(string address) => address[(address.LastIndexOf('@') + 1)..].Trim().ToLowerInvariant();

    public static ProviderSettings? FindKnown(string address)
    {
        var domain = Domain(address);
        return Known.FirstOrDefault(k => k.Domains.Contains(domain)).Settings;
    }

    /// <summary>Microsoft nimmt bei Outlook.com seit September 2024 kein Passwort mehr an, nur noch die Anmeldung über den Browser.</summary>
    public static bool NeedsMicrosoftSignIn(string address)
    {
        var name = Domain(address).Split('.')[0];
        return name is "outlook" or "hotmail" or "live" or "msn";
    }

    public static string? PasswordHintKey(string address) => Domain(address) switch
    {
        "gmail.com" or "googlemail.com" => "Hint_Gmail",
        "icloud.com" or "me.com" or "mac.com" => "Hint_AppPassword",
        var d when d.StartsWith("yahoo.") || d is "ymail.com" or "rocketmail.com" => "Hint_AppPassword",
        var d when d.StartsWith("gmx.") || d is "web.de" or "email.de" => "Hint_Gmx",
        "t-online.de" or "magenta.de" => "Hint_TOnline",
        _ => null,
    };

    public static async Task<ProviderSettings> FindAsync(string address, HttpClient http, CancellationToken ct = default)
    {
        if (FindKnown(address) is { } known)
            return known;
        var domain = Domain(address);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            var xml = await http.GetStringAsync($"https://autoconfig.thunderbird.net/v1.1/{Uri.EscapeDataString(domain)}", timeout.Token);
            if (ParseAutoconfig(xml) is { } found)
                return found;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Xml.XmlException)
        {
            ct.ThrowIfCancellationRequested();
        }
        return new(Ssl($"imap.{domain}", 993), Ssl($"pop.{domain}", 995), Tls($"smtp.{domain}"));
    }

    public static ProviderSettings? ParseAutoconfig(string xml)
    {
        var servers = XDocument.Parse(xml).Descendants().Where(e => e.Name.LocalName is "incomingServer" or "outgoingServer").ToList();
        var smtp = Server("smtp");
        var imap = Server("imap");
        var pop = Server("pop3");
        if (smtp == null || (imap == null && pop == null))
            return null;
        var localPart = servers.First().Element("username")?.Value.Trim() == "%EMAILLOCALPART%";
        return new(imap, pop, smtp, localPart);

        ServerAddress? Server(string type) => servers
            .Where(e => (string?)e.Attribute("type") == type)
            .Select(e => (Host: e.Element("hostname")?.Value.Trim(), Port: (string?)e.Element("port"), Socket: e.Element("socketType")?.Value.Trim()))
            // Unverschlüsselte Angebote kommen nicht in Frage.
            .Where(s => !string.IsNullOrEmpty(s.Host) && int.TryParse(s.Port, out _) && s.Socket is "SSL" or "STARTTLS")
            .Select(s => new ServerAddress(s.Host!, int.Parse(s.Port!), s.Socket == "SSL" ? Encryption.Ssl : Encryption.StartTls))
            .OrderBy(s => s.Encryption)
            .FirstOrDefault();
    }
}
