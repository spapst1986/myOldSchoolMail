using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Pop3;
using MailKit.Net.Smtp;
using MailKit.Search;
using MailKit.Security;
using MimeKit;

namespace MyOldschoolMail.Core;

/// <summary>Holt neue E-Mails und überträgt lokale Änderungen auf den Server.</summary>
public sealed class MailSync(MailStore store)
{
    private const int MaxAttempts = 5;
    private const int BatchSize = 50;

    /// <param name="secret">Das Passwort oder bei Microsoft der aktuelle Zugang.</param>
    /// <param name="progress">Meldet, wie viele E-Mails geladen sind und wie viele es insgesamt werden.</param>
    /// <returns>Anzahl der neuen, ungelesenen E-Mails im Posteingang.</returns>
    public async Task<int> SyncAsync(Account account, string secret, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        try
        {
            return account.Kind == IncomingKind.Imap
                ? await SyncImapAsync(account, secret, progress, ct)
                : await SyncPopAsync(account, secret, progress, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            throw MailProblem.From(ex, account);
        }
    }

    /// <summary>Prüft beim Einrichten Empfang und Versand, ohne etwas zu verändern.</summary>
    public static async Task TestAsync(Account account, string secret, CancellationToken ct = default)
    {
        try
        {
            using IMailService incoming = account.Kind == IncomingKind.Imap ? new ImapClient() : new Pop3Client();
            await ConnectAsync(incoming, account, secret, ct);
            // Outlook.com nimmt die Anmeldung auch an, wenn der Zugriff im Postfach ausgeschaltet ist; erst das Öffnen scheitert.
            if (incoming is ImapClient imap)
                await imap.Inbox.OpenAsync(FolderAccess.ReadOnly, ct);
            await incoming.DisconnectAsync(true, ct);
            using var outgoing = new SmtpClient();
            await ConnectAsync(outgoing, account, secret, ct);
            await outgoing.DisconnectAsync(true, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            throw MailProblem.From(ex, account);
        }
    }

    internal static async Task ConnectAsync(IMailService client, Account account, string secret, CancellationToken ct)
    {
        var server = client is SmtpClient ? account.Outgoing : account.Incoming;
        client.Timeout = 30_000;
        await client.ConnectAsync(server.Host, server.Port, server.Encryption switch
        {
            Encryption.Ssl => SecureSocketOptions.SslOnConnect,
            Encryption.StartTls => SecureSocketOptions.StartTls,
            _ => SecureSocketOptions.None,
        }, ct);
        // Server ohne Anmeldung gibt es beim Senden nur im Test.
        if (client is not SmtpClient smtp || smtp.Capabilities.HasFlag(SmtpCapabilities.Authentication))
        {
            // iCloud möchte beim Empfang meist nur den Teil vor dem @, beim Versand die ganze Adresse.
            var user = client is SmtpClient && server.Host == Providers.ICloudSmtp ? account.Address : account.UserName;
            if (account.SignIn == SignInKind.Microsoft)
                await client.AuthenticateAsync(new SaslMechanismOAuth2(user, secret), ct);
            else
                await client.AuthenticateAsync(user, secret, ct);
        }
    }

    // ---- IMAP ----

    private async Task<int> SyncImapAsync(Account account, string secret, IProgress<(int, int)>? progress, CancellationToken ct)
    {
        using var client = new ImapClient();
        await ConnectAsync(client, account, secret, ct);
        var (folders, states) = await FindFoldersAsync(account, client, ct);
        await SendPendingAsync(account, client, folders, ct);
        var fresh = 0;
        foreach (var kind in new[] { MailFolderKind.Inbox, MailFolderKind.Sent, MailFolderKind.Drafts, MailFolderKind.Junk, MailFolderKind.Trash })
            if (folders.TryGetValue(kind, out var folder))
            {
                var count = await SyncFolderAsync(account, kind, folder, kind == MailFolderKind.Inbox ? progress : null, ct);
                if (kind == MailFolderKind.Inbox)
                {
                    fresh = count;
                    // Gesperrte Absender auch auf dem Server gleich verschieben, damit sie am Handy ebenfalls weg sind.
                    await SendPendingAsync(account, client, folders, ct);
                }
            }
        foreach (var own in store.GetOwnFolders().Where(f => folders.ContainsKey(f.Id) && (states[f.Id] == "" || states[f.Id] != f.State)))
            try
            {
                await SyncFolderAsync(account, own.Id, folders[own.Id], progress, ct);
                store.SetFolderState(own.Id, states[own.Id]);
            }
            catch (Exception ex) when (ex is ImapCommandException or FolderNotFoundException)
            {
                // Ein gesperrter Ordner soll die übrigen nicht aufhalten.
            }
        await client.DisconnectAsync(true, ct);
        return fresh;
    }

    private static readonly Dictionary<MailFolderKind, (SpecialFolder Special, string[] Names)> FolderNames = new()
    {
        [MailFolderKind.Sent] = (SpecialFolder.Sent, ["Sent", "Gesendet", "Gesendete Objekte", "Gesendete Elemente", "Sent Items", "Sent Messages", "Sent Mail"]),
        [MailFolderKind.Drafts] = (SpecialFolder.Drafts, ["Drafts", "Entwürfe", "Entwurf", "Draft"]),
        [MailFolderKind.Junk] = (SpecialFolder.Junk, ["Junk", "Spam", "Spamverdacht", "Junk-E-Mail", "Junk E-mail", "Bulk Mail", "Unerwünscht"]),
        [MailFolderKind.Trash] = (SpecialFolder.Trash, ["Trash", "Papierkorb", "Gelöscht", "Gelöschte Objekte", "Gelöschte Elemente", "Deleted Items", "Deleted Messages"]),
    };

    /// <returns>Alle Ordner und zu den eigenen ihren Stand auf dem Server, leer = unbekannt.</returns>
    private async Task<(Dictionary<MailFolderKind, IMailFolder> Folders, Dictionary<MailFolderKind, string> States)> FindFoldersAsync(
        Account account, ImapClient client, CancellationToken ct)
    {
        var result = new Dictionary<MailFolderKind, IMailFolder> { [MailFolderKind.Inbox] = client.Inbox! };
        var personal = client.PersonalNamespaces[0];
        var root = client.GetFolder(personal);
        var wanted = StatusItems.UidValidity | StatusItems.UidNext | StatusItems.Count | StatusItems.Unread;
        if (client.Capabilities.HasFlag(ImapCapabilities.CondStore))
            wanted |= StatusItems.HighestModSeq;
        IList<IMailFolder> all;
        var hasStatus = true;
        try
        {
            all = await client.GetFoldersAsync(personal, wanted, false, ct);
        }
        catch (ImapCommandException)
        {
            // Ein einzelner gesperrter Ordner genügt dafür. Dann eben ohne Stand.
            all = await client.GetFoldersAsync(personal, StatusItems.None, false, ct);
            hasStatus = false;
        }
        // Die üblichen Namen zählen nur auf der obersten Ebene, „Familie/Gesendet“ ist ein eigener Ordner.
        var top = all.Where(f => f.ParentFolder is not { } parent || parent.FullName == root.FullName || parent.FullName == client.Inbox!.FullName).ToList();
        foreach (var (kind, (special, names)) in FolderNames)
        {
            var folder = client.Capabilities.HasFlag(ImapCapabilities.SpecialUse) || client.Capabilities.HasFlag(ImapCapabilities.XList)
                ? client.GetFolder(special)
                : null;
            folder ??= names.Select(n => top.FirstOrDefault(f => f.Name.Equals(n, StringComparison.OrdinalIgnoreCase)
                && !f.Attributes.HasFlag(FolderAttributes.NoSelect))).FirstOrDefault(f => f != null);
            if (folder == null)
            {
                try
                {
                    folder = await root.CreateAsync(names[0], true, ct);
                }
                catch (ImapCommandException)
                {
                    // Dann bleibt dieser Ordner nur lokal.
                }
            }
            if (folder != null)
                result[kind] = folder;
        }

        var known = result.Values.Select(f => f.FullName).ToHashSet();
        var own = all.Where(f => !known.Contains(f.FullName) && !f.FullName.Equals("INBOX", StringComparison.OrdinalIgnoreCase)
            && (f.Attributes & NotOwn) == 0
            // Dovecot führt gelöschte Ordner mit Unterordnern weiter in der Liste, aber ohne Stand.
            && !(hasStatus && f.UidValidity == 0)).DistinctBy(f => f.FullName).ToDictionary(f => f.FullName);
        store.SetOwnFolders(account.Id, [.. own.Values.Select(f => (f.FullName, DisplayName(f)))]);
        var states = new Dictionary<MailFolderKind, string>();
        foreach (var f in store.GetOwnFolders().Where(f => f.AccountId == account.Id && own.ContainsKey(f.Path)))
        {
            var folder = own[f.Path];
            result[f.Id] = folder;
            states[f.Id] = hasStatus
                ? string.Join('/', folder.UidValidity, folder.UidNext, folder.Count, folder.Unread, folder.HighestModSeq, account.SyncMonths)
                : "";
        }
        return (result, states);
    }

    /// <summary>Reine Zwischenebenen und Sammelansichten wie „Alle Nachrichten“ bei Gmail, die jede E-Mail doppelt zeigen würden.</summary>
    private const FolderAttributes NotOwn = FolderAttributes.NoSelect | FolderAttributes.NonExistent
        | FolderAttributes.All | FolderAttributes.Flagged | FolderAttributes.Important;

    private static string DisplayName(IMailFolder folder)
    {
        var parts = folder.FullName.Split(folder.DirectorySeparator);
        return string.Join(" › ", parts.Length > 1 && parts[0].Equals("INBOX", StringComparison.OrdinalIgnoreCase) ? parts[1..] : parts);
    }

    private async Task SendPendingAsync(Account account, ImapClient client, Dictionary<MailFolderKind, IMailFolder> folders, CancellationToken ct)
    {
        foreach (var change in store.GetPending(account.Id))
        {
            // Ohne Zielordner bleibt die Verschiebung vorgemerkt, sonst käme die E-Mail beim Abgleich wieder zurück.
            if (change.Kind == PendingKind.Move && !folders.ContainsKey(change.Target))
                continue;
            try
            {
                await SendPendingAsync(account, client, folders, change, ct);
                store.FinishPending(change.Id);
            }
            catch (Exception ex) when (ex is ImapCommandException or MessageNotFoundException or FolderNotFoundException)
            {
                // Vom Server abgelehnt. Später noch einmal, aber nicht ewig.
                if (change.Attempts + 1 >= MaxAttempts)
                {
                    store.FinishPending(change.Id);
                    // Die E-Mail muss dort wieder auftauchen, obwohl sich auf dem Server nichts geändert hat.
                    store.SetFolderState(change.Source, "");
                }
                else
                    store.FailPending(change.Id);
            }
        }
    }

    private async Task SendPendingAsync(Account account, ImapClient client, Dictionary<MailFolderKind, IMailFolder> folders, PendingChange change, CancellationToken ct)
    {
        if (!folders.TryGetValue(change.Source, out var source))
            return;
        if (change.Kind == PendingKind.Append)
        {
            var draft = change.Source == MailFolderKind.Drafts;
            // Gmail und Outlook.com legen gesendete E-Mails selbst ab; der Abgleich ordnet sie danach zu.
            if (!draft && (account.SignIn == SignInKind.Microsoft || client.Capabilities.HasFlag(ImapCapabilities.GMailExt1)))
                return;
            if (store.GetMessage(change.MessageRowId) is not { } message)
                return;
            if (draft && change.MessageId != "")
            {
                // Nach einer Wiederherstellung oder einem Abbruch kann er schon dort liegen.
                await source.OpenAsync(FolderAccess.ReadWrite, ct);
                if ((await source.SearchAsync(SearchQuery.HeaderContains("Message-Id", change.MessageId), ct)).Count > 0)
                    return;
            }
            if (await source.AppendAsync(message, draft ? MessageFlags.Seen | MessageFlags.Draft : MessageFlags.Seen, ct) is { } appended)
                store.SetUid(change.MessageRowId, change.Source, appended.Id.ToString());
            return;
        }

        await source.OpenAsync(FolderAccess.ReadWrite, ct);
        UniqueId uid;
        if (change.Uid != null)
            uid = new UniqueId(source.UidValidity, uint.Parse(change.Uid));
        else
        {
            if (change.MessageId == "")
                return;
            var found = await source.SearchAsync(SearchQuery.HeaderContains("Message-Id", change.MessageId), ct);
            if (found.Count == 0)
                return;
            uid = found[^1];
        }
        switch (change.Kind)
        {
            case PendingKind.MarkRead:
                await source.AddFlagsAsync(uid, MessageFlags.Seen, true, ct);
                break;
            case PendingKind.MarkUnread:
                await source.RemoveFlagsAsync(uid, MessageFlags.Seen, true, ct);
                break;
            case PendingKind.Move:
                if (await source.MoveToAsync(uid, folders[change.Target], ct) is { } moved)
                    store.SetUid(change.MessageRowId, change.Target, moved.Id.ToString());
                break;
            case PendingKind.Delete when client.Capabilities.HasFlag(ImapCapabilities.GMailExt1)
                && change.Source is not (MailFolderKind.Trash or MailFolderKind.Junk) && folders.TryGetValue(MailFolderKind.Trash, out var trash):
                // Gmail archiviert, was man anderswo löscht. Endgültig weg ist es nur über den Papierkorb.
                if (await source.MoveToAsync(uid, trash, ct) is { } inTrash)
                {
                    await trash.OpenAsync(FolderAccess.ReadWrite, ct);
                    await trash.AddFlagsAsync(inTrash, MessageFlags.Deleted, true, ct);
                    await trash.ExpungeAsync([inTrash], ct);
                }
                break;
            case PendingKind.Delete:
                await source.AddFlagsAsync(uid, MessageFlags.Deleted, true, ct);
                await source.ExpungeAsync([uid], ct);
                break;
        }
    }

    private async Task<int> SyncFolderAsync(Account account, MailFolderKind kind, IMailFolder folder, IProgress<(int, int)>? progress, CancellationToken ct)
    {
        // Entwürfe von anderen Geräten sind nicht „neu“, auch wenn der Server sie als ungelesen führt.
        bool IsRead(MessageFlags flags) => kind == MailFolderKind.Drafts || flags.HasFlag(MessageFlags.Seen);

        await folder.OpenAsync(FolderAccess.ReadWrite, ct);
        store.EnsureValidity(account.Id, kind, folder.UidValidity);
        var onServer = (await folder.SearchAsync(SearchQuery.All, ct)).ToHashSet();
        var local = store.GetUids(account.Id, kind);
        var known = new Dictionary<UniqueId, LocalUid>();
        foreach (var l in local)
            known[new UniqueId(folder.UidValidity, uint.Parse(l.Uid))] = l;

        store.RemoveGone(known.Where(k => !onServer.Contains(k.Key)).Select(k => k.Value), kind);

        var both = known.Keys.Where(onServer.Contains).ToList();
        if (both.Count > 0)
            foreach (var s in await folder.FetchAsync(both, MessageSummaryItems.UniqueId | MessageSummaryItems.Flags, ct))
            {
                if (!known.TryGetValue(s.UniqueId, out var row) || s.Flags is not { } flags)
                    continue;
                if (row.KeepLocal)
                    store.ConfirmOnServer(row.RowId);
                if (IsRead(flags) != row.IsRead)
                    store.SetReadFromServer(row.RowId, IsRead(flags));
            }

        IEnumerable<UniqueId> wanted = onServer;
        if (account.SyncMonths > 0)
            wanted = await folder.SearchAsync(SearchQuery.DeliveredAfter(DateTime.Today.AddMonths(-account.SyncMonths)), ct);
        // Was hier schon verschoben oder gelöscht ist, soll nicht wieder auftauchen.
        var leaving = store.GetPending(account.Id).Where(p => p.Source == kind && p.Kind is PendingKind.Move or PendingKind.Delete).ToList();
        var leavingUids = leaving.Where(p => p.Uid != null).Select(p => p.Uid).ToHashSet();
        var leavingIds = leaving.Where(p => p.MessageId != "").Select(p => p.MessageId).ToHashSet();
        var missing = wanted.Where(u => !known.ContainsKey(u) && !leavingUids.Contains(u.Id.ToString())).OrderByDescending(u => u.Id).ToList();

        var fresh = 0;
        for (var i = 0; i < missing.Count; i += BatchSize)
        {
            var batch = missing.GetRange(i, Math.Min(BatchSize, missing.Count - i));
            var summaries = await folder.FetchAsync(batch, MessageSummaryItems.UniqueId | MessageSummaryItems.Flags
                | MessageSummaryItems.Envelope | MessageSummaryItems.InternalDate, ct);
            foreach (var s in summaries.OrderByDescending(s => s.UniqueId.Id))
            {
                ct.ThrowIfCancellationRequested();
                var flags = s.Flags ?? MessageFlags.None;
                var uid = s.UniqueId.Id.ToString();
                var messageId = s.Envelope?.MessageId;
                if (flags.HasFlag(MessageFlags.Deleted) || (messageId != null && leavingIds.Contains(messageId)))
                    continue;
                var read = IsRead(flags);
                if (store.Adopt(account.Id, kind, uid, messageId, read))
                    continue;
                if (kind == MailFolderKind.Sent && account.SignIn == SignInKind.Microsoft
                    && store.AdoptSent(account.Id, uid, s.Envelope?.Subject, s.Envelope?.Date))
                    continue;
                byte[] raw;
                try
                {
                    using var stream = await folder.GetStreamAsync(s.UniqueId, ct);
                    raw = await ReadAllAsync(stream, ct);
                }
                catch (MessageNotFoundException)
                {
                    continue; // inzwischen auf einem anderen Gerät gelöscht
                }
                var id = store.AddMessage(account.Id, kind, uid, raw, read, s.InternalDate);
                var blocked = kind == MailFolderKind.Inbox && store.JunkIfBlocked(id);
                if (!read && !blocked)
                    fresh++;
            }
            progress?.Report((Math.Min(i + BatchSize, missing.Count), missing.Count));
        }
        await folder.CloseAsync(false, ct);
        return fresh;
    }

    // ---- POP ----

    private async Task<int> SyncPopAsync(Account account, string secret, IProgress<(int, int)>? progress, CancellationToken ct)
    {
        using var client = new Pop3Client();
        await ConnectAsync(client, account, secret, ct);
        if (client.Count > 0 && !client.Capabilities.HasFlag(Pop3Capabilities.UIDL))
            throw new MailProblem(ProblemKind.NotSupported, Texts.Get("Err_NoUidl"));
        var uids = client.Count > 0 ? await client.GetMessageUidsAsync(ct) : [];
        var seen = store.GetPopSeen(account.Id);
        var changes = store.GetPending(account.Id);
        var delete = changes.Where(c => c.Kind == PendingKind.Delete && c.Uid != null).Select(c => c.Uid!).ToHashSet();
        var missing = uids.Count(u => !seen.Contains(u));
        var (fresh, loaded) = (0, 0);
        for (var i = uids.Count - 1; i >= 0; i--)
        {
            ct.ThrowIfCancellationRequested();
            var uid = uids[i];
            var isNew = !seen.Contains(uid);
            if (isNew)
            {
                using var stream = await client.GetStreamAsync(i, false, ct);
                var id = store.AddMessage(account.Id, MailFolderKind.Inbox, uid, await ReadAllAsync(stream, ct), isRead: false, popUid: uid);
                loaded++;
                if (!store.JunkIfBlocked(id))
                    fresh++;
                progress?.Report((loaded, missing));
            }
            if (delete.Contains(uid) || !account.LeaveOnServer)
                await client.DeleteMessageAsync(i, ct);
        }
        // Erst das ordentliche Abmelden löscht auf dem Server.
        await client.DisconnectAsync(true, ct);
        foreach (var c in changes)
            store.FinishPending(c.Id);
        store.ForgetPopSeen(account.Id, seen.Except(uids));
        return fresh;
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken ct)
    {
        var ms = new MemoryStream();
        await stream.CopyToAsync(ms, ct);
        return ms.ToArray();
    }
}
