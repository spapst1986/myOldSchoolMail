using MailKit.Net.Smtp;
using MimeKit;

namespace MyOldschoolMail.Core;

public sealed record Attachment(string Name, string ContentType, byte[] Data);

/// <summary>Eine E-Mail beim Schreiben. Als Entwurf liegt sie als normale E-Mail im Ordner Entwürfe, bei IMAP auch auf dem Server.</summary>
public sealed record Draft
{
    public long AccountId { get; init; }
    public string To { get; init; } = "";
    public string Cc { get; init; } = "";
    public string Subject { get; init; } = "";
    public string Body { get; init; } = "";

    /// <summary>Derselbe Text mit Formatierung und Bildern; null, wenn es keine gibt. Dann geht eine reine Text-E-Mail hinaus.</summary>
    public RichText? Rich { get; init; }

    public IReadOnlyList<Attachment> Attachments { get; init; } = [];
    public string? InReplyTo { get; init; }
    public IReadOnlyList<string> References { get; init; } = [];

    /// <summary>Zeile im Ordner Entwürfe, aus der weitergeschrieben wird.</summary>
    public long DraftRowId { get; init; }

    /// <summary>Anhänge und Bilder im Text zusammen.</summary>
    public long Size => Attachments.Sum(a => (long)a.Data.Length) + (Rich?.Images.Sum(i => (long)i.File.Data.Length) ?? 0);

    public bool IsEmpty => string.IsNullOrWhiteSpace(To + Cc + Subject + Body) && Attachments.Count == 0;
}

public sealed class MailComposer(MailStore store)
{
    /// <summary>Die meisten Anbieter nehmen höchstens 20 bis 25 MB an; durch die Kodierung wächst ein Anhang um ein Drittel.</summary>
    public const long MaxAttachmentBytes = 15 * 1024 * 1024;

    /// <summary>Steht automatisch unter jeder neuen E-Mail, Antwort und Weiterleitung; leer = keine.</summary>
    public string Signature
    {
        get => store.GetSetting("signature") ?? "";
        set => store.SetSetting("signature", value.Replace("\r\n", "\n").Trim('\n', ' '));
    }

    /// <summary>Platz zum Schreiben, darunter die Unterschrift.</summary>
    private string Start => Signature == "" ? "" : "\n\n\n" + Signature;

    // ---- Vorlagen ----

    public Draft New(long accountId, string to = "") => new() { AccountId = accountId, To = to, Body = Start };

    public Draft New(long accountId, MailtoLink link) => New(accountId, link.To) with { Cc = link.Cc, Subject = link.Subject, Body = link.Body + Start };

    public Draft Reply(long rowId, bool toAll)
    {
        var (info, m) = Load(rowId);
        var own = store.GetAccounts().Select(a => a.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<MailboxAddress> to;
        // Auch eine gesendete E-Mail, die in einen eigenen Ordner verschoben wurde, geht wieder an den Empfänger.
        if (info.Folder == MailFolderKind.Sent || (info.Folder.IsOwn() && own.Contains(info.FromAddress)))
            to = [.. m.To.Mailboxes];
        else
        {
            to = [.. (m.ReplyTo.Count > 0 ? m.ReplyTo : m.From).Mailboxes];
            if (toAll)
                to.AddRange(m.To.Mailboxes.Where(x => !own.Contains(x.Address)));
        }
        var cc = toAll ? m.Cc.Mailboxes.Where(x => !own.Contains(x.Address)) : [];
        to = [.. to.DistinctBy(x => x.Address.ToLowerInvariant())];
        cc = cc.Where(c => !to.Any(t => t.Address.Equals(c.Address, StringComparison.OrdinalIgnoreCase)));
        var quote = string.Join('\n', MessageText.PlainText(m).Split('\n').Select(l => l.StartsWith('>') ? ">" + l : "> " + l));
        return new Draft
        {
            AccountId = info.AccountId,
            To = Format(to),
            Cc = Format(cc),
            Subject = Prefix("Re: ", ["re:", "aw:", "antw:"], m.Subject),
            Body = Start + "\n\n\n" + Texts.Get("QuoteHeader", Texts.Date(info.Date, "d. MMMM yyyy"), Texts.Date(info.Date, "HH:mm"),
                info.FromName == "" ? info.FromAddress : info.FromName) + "\n" + quote,
            InReplyTo = m.MessageId,
            References = [.. m.References, .. m.MessageId is { } id ? new[] { id } : []],
        };
    }

    public Draft Forward(long rowId)
    {
        var (info, m) = Load(rowId);
        return new Draft
        {
            AccountId = info.AccountId,
            Subject = Prefix("Fwd: ", ["fwd:", "fw:", "wg:"], m.Subject),
            Body = Start + "\n\n\n" + Texts.Get("ForwardHeader", m.From.ToString(), Texts.Date(info.Date, "f"), MessageText.OneLine(m.Subject), m.To.ToString())
                + "\n\n" + MessageText.PlainText(m),
            Attachments = [.. Read(m, includeInline: true)],
        };
    }

    public Draft OpenDraft(long rowId)
    {
        var (info, m) = Load(rowId);
        var rich = m.HtmlBody is { } html ? RichText.FromHtml(html, id => Embedded(m, id)) : null;
        // Bilder, die nicht im Text gelandet sind, bleiben als Anhang erhalten.
        var shown = rich?.Images.Select(i => i.File.Data).ToList() ?? [];
        return new Draft
        {
            AccountId = info.AccountId,
            To = m.Headers["X-MOSM-To"] ?? Format(m.To.Mailboxes),
            Cc = m.Headers["X-MOSM-Cc"] ?? Format(m.Cc.Mailboxes),
            Subject = m.Subject ?? "",
            // Entwürfe anderer Programme gibt es manchmal nur als HTML.
            Body = m.TextBody?.Replace("\r\n", "\n") ?? MessageText.PlainText(m),
            Rich = rich is { IsPlain: false } ? rich : null,
            Attachments = [.. Read(m, includeInline: m.HtmlBody != null).Where(a => !shown.Any(s => s.AsSpan().SequenceEqual(a.Data)))],
            InReplyTo = m.InReplyTo,
            References = [.. m.References],
            DraftRowId = rowId,
        };
    }

    private (MessageInfo, MimeMessage) Load(long rowId) =>
        (store.GetInfo(rowId) ?? throw new InvalidOperationException(), store.GetMessage(rowId) ?? throw new InvalidOperationException());

    private static IEnumerable<Attachment> Read(MimeMessage m, bool includeInline)
    {
        var parts = MessageText.Attachments(m);
        if (includeInline)
            parts = parts.Union(m.BodyParts.OfType<MimePart>().Where(p => p.ContentType.IsMimeType("image", "*")));
        return parts.Select(p => new Attachment(MessageText.AttachmentName(p), p.ContentType.MimeType, MessageText.Content(p)));
    }

    private static Attachment? Embedded(MimeMessage m, string contentId) =>
        m.BodyParts.OfType<MimePart>().FirstOrDefault(p => p.ContentId == contentId && p.ContentType.IsMimeType("image", "*")) is { } p
            ? new Attachment(MessageText.AttachmentName(p), p.ContentType.MimeType, MessageText.Content(p)) : null;

    private static string Prefix(string prefix, string[] existing, string? subject)
    {
        var s = MessageText.OneLine(subject);
        return existing.Any(e => s.StartsWith(e, StringComparison.OrdinalIgnoreCase)) ? s : prefix + s;
    }

    // ---- Adressen ----

    public static string Format(IEnumerable<MailboxAddress> addresses) => string.Join("; ", addresses.Select(a => Format(a.Name, a.Address)));

    public static string Format(string? name, string address)
    {
        name = MessageText.OneLine(name).Replace("\"", "").Replace(";", "").Replace("<", "").Replace(">", "");
        return name == "" || name.Equals(address, StringComparison.OrdinalIgnoreCase) ? address : $"{name} <{address}>";
    }

    /// <summary>
    /// Trennt an Strichpunkt, Beistrich oder Zeilenende. „Huber, Maria &lt;maria@…&gt;“ bleibt dabei eine Person.
    /// </summary>
    /// <param name="invalid">Der erste Teil, der keine vollständige E-Mail-Adresse ist.</param>
    public static List<MailboxAddress> ParseAddresses(string text, out string? invalid)
    {
        invalid = null;
        var result = new List<MailboxAddress>();
        foreach (var block in text.Split([';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var name = "";
            foreach (var piece in block.Split(',', StringSplitOptions.TrimEntries))
            {
                if (piece == "")
                    continue;
                var candidate = name == "" ? piece : name + ", " + piece;
                var open = candidate.LastIndexOf('<');
                var address = open >= 0 && candidate.EndsWith('>') ? candidate[(open + 1)..^1].Trim() : piece;
                if (!IsAddress(address))
                {
                    name = candidate;
                    continue;
                }
                if (open < 0 && name != "")
                {
                    invalid ??= name;
                    name = "";
                }
                result.Add(new MailboxAddress(open >= 0 ? candidate[..open].Trim().Trim('"') : "", address));
                name = "";
            }
            if (name != "")
                invalid ??= name;
        }
        return result;
    }

    public static bool IsAddress(string s)
    {
        var at = s.LastIndexOf('@');
        if (at <= 0 || s.Any(c => char.IsWhiteSpace(c) || "<>()[]\\,;:\"".Contains(c)) || s.IndexOf('@') != at)
            return false;
        var domain = s[(at + 1)..];
        return domain.Contains('.') && domain.Split('.').All(p => p.Length > 0) && MailboxAddress.TryParse(s, out _);
    }

    // ---- Speichern und senden ----

    private MimeMessage Build(Draft d, Account account, bool isDraft)
    {
        var m = new MimeMessage();
        m.From.Add(new MailboxAddress(account.DisplayName, account.Address));
        m.To.AddRange(ParseAddresses(d.To, out _));
        m.Cc.AddRange(ParseAddresses(d.Cc, out _));
        if (isDraft)
        {
            // Halb getippte Adressen sollen im Entwurf genau so wieder dastehen.
            m.Headers.Add("X-MOSM-To", MessageText.OneLine(d.To));
            m.Headers.Add("X-MOSM-Cc", MessageText.OneLine(d.Cc));
        }
        m.Subject = MessageText.OneLine(d.Subject);
        m.Date = DateTimeOffset.Now;
        m.MessageId = $"{Guid.NewGuid():N}@{Providers.Domain(account.Address)}";
        if (!string.IsNullOrEmpty(d.InReplyTo))
            m.InReplyTo = d.InReplyTo;
        m.References.AddRange(d.References);
        var builder = new BodyBuilder { TextBody = d.Body.Replace("\r\n", "\n").Replace("\n", "\r\n") };
        if (d.Rich is { } rich)
        {
            builder.HtmlBody = rich.ToHtml().Replace("\n", "\r\n");
            foreach (var image in rich.Images)
                builder.LinkedResources.Add(image.File.Name, image.File.Data, TypeOf(image.File)).ContentId = image.ContentId;
        }
        foreach (var a in d.Attachments)
            builder.Attachments.Add(a.Name, a.Data, TypeOf(a));
        m.Body = builder.ToMessageBody();
        return m;
    }

    private static ContentType TypeOf(Attachment a) =>
        ContentType.TryParse(a.ContentType, out var type) ? type : new ContentType("application", "octet-stream");

    private static byte[] Bytes(MimeMessage m)
    {
        var ms = new MemoryStream();
        m.WriteTo(ms);
        return ms.ToArray();
    }

    public long SaveDraft(Draft d)
    {
        var account = store.GetAccounts().First(a => a.Id == d.AccountId);
        var id = store.AddMessage(account.Id, MailFolderKind.Drafts, null, Bytes(Build(d, account, isDraft: true)), isRead: true);
        store.QueueAppend(id);
        if (d.DraftRowId != 0)
            store.DeleteForever(d.DraftRowId);
        return id;
    }

    public async Task SendAsync(Draft d, string secret, CancellationToken ct = default)
    {
        var account = store.GetAccounts().First(a => a.Id == d.AccountId);
        var m = Build(d, account, isDraft: false);
        try
        {
            using var client = new SmtpClient { Timeout = 120_000 };
            await MailSync.ConnectAsync(client, account, secret, ct);
            client.Timeout = 120_000;
            await client.SendAsync(m, ct);
            try
            {
                await client.DisconnectAsync(true, ct);
            }
            catch (Exception ex) when (ex is IOException or SmtpProtocolException or OperationCanceledException)
            {
                // Die E-Mail ist bereits angenommen. Ein Fehler beim Abmelden darf nicht zum zweiten Senden führen.
            }
        }
        catch (Exception ex)
        {
            throw MailProblem.From(ex, account);
        }
        var id = store.AddMessage(account.Id, MailFolderKind.Sent, null, Bytes(m), isRead: true);
        store.QueueAppend(id);
        foreach (var r in m.To.Mailboxes.Concat(m.Cc.Mailboxes))
            store.RememberContact(r.Name ?? "", r.Address);
        if (d.DraftRowId != 0)
            store.DeleteForever(d.DraftRowId);
    }
}
