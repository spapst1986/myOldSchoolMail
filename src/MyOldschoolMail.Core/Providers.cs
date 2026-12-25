using System.Xml.Linq;

namespace MyOldschoolMail.Core;

public sealed record ProviderSettings(ServerAddress? Imap, ServerAddress? Pop, ServerAddress Smtp, bool UserIsLocalPart = false,
    SignInKind SignIn = SignInKind.Password)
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
            SignIn = SignIn,
            UserName = UserIsLocalPart ? account.Address.Split('@')[0] : account.Address,
        };
    }
}

/// <summary>Was man beim Anbieter tun muss, bevor das Passwort hier funktioniert, und die Seite dazu.</summary>
/// <param name="IsAppPassword">Es gilt nicht das normale Passwort, sondern ein eigenes für E-Mail-Programme.</param>
public sealed record ProviderGuide(string TextKey, string? Url, bool IsAppPassword);

/// <summary>
/// Findet zur E-Mail-Adresse die Serverdaten: erst die eingebaute Liste, dann die öffentliche Mozilla-Datenbank
/// (dorthin geht nur der Teil nach dem @), zuletzt die üblichen Namen.
/// Die eingebauten Daten stammen aus https://github.com/thunderbird/autoconfig.
/// </summary>
public static class Providers
{
    public const string ICloudSmtp = "smtp.mail.me.com";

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
            new(Ssl("imap.mail.me.com", 993), null, Tls(ICloudSmtp), UserIsLocalPart: true)),
        (["yahoo.com", "yahoo.de", "yahoo.at", "ymail.com", "rocketmail.com"],
            new(Ssl("imap.mail.yahoo.com", 993), Ssl("pop.mail.yahoo.com", 995), Ssl("smtp.mail.yahoo.com", 465))),
    ];

    public static string Domain(string address) => address[(address.LastIndexOf('@') + 1)..].Trim().ToLowerInvariant();

    private static readonly ProviderSettings Microsoft = new(Ssl("outlook.office365.com", 993), Ssl("outlook.office365.com", 995),
        Tls("smtp-mail.outlook.com"), SignIn: SignInKind.Microsoft);

    public static ProviderSettings? FindKnown(string address)
    {
        if (NeedsMicrosoftSignIn(address))
            return Microsoft;
        var domain = Domain(address);
        return Known.FirstOrDefault(k => k.Domains.Contains(domain)).Settings;
    }

    /// <summary>Microsoft nimmt bei Outlook.com seit September 2024 kein Passwort mehr an, nur noch die Anmeldung über den Browser.</summary>
    public static bool NeedsMicrosoftSignIn(string address)
    {
        var name = Domain(address).Split('.')[0];
        return name is "outlook" or "hotmail" or "live" or "msn";
    }

    public static ProviderGuide? FindGuide(string address) => Domain(address) switch
    {
        "gmail.com" or "googlemail.com" => new("Guide_Gmail", "https://myaccount.google.com/apppasswords", true),
        "icloud.com" or "me.com" or "mac.com" => new("Guide_Apple", "https://account.apple.com", true),
        var d when d.StartsWith("yahoo.") || d is "ymail.com" or "rocketmail.com" => new("Guide_Yahoo", "https://login.yahoo.com/account/security", true),
        var d when d.StartsWith("gmx.") => new("Guide_Gmx", null, false),
        "web.de" or "email.de" => new("Guide_Gmx", null, false),
        "t-online.de" or "magenta.de" => new("Guide_TOnline", null, true),
        _ => null,
    };

    /// <summary>Google zeigt das App-Passwort in Vierergruppen; die Abstände gehören nicht dazu.</summary>
    public static string CleanPassword(string address, string password) =>
        FindGuide(address)?.TextKey == "Guide_Gmail" ? string.Concat(password.Where(c => !char.IsWhiteSpace(c))) : password;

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
