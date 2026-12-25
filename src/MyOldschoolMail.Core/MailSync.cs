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
        var folders = await FindFoldersAsync(client, ct);
        await SendPendingAsync(account, client, folders, ct);
        var fresh = 0;
        foreach (var kind in new[] { MailFolderKind.Inbox, MailFolderKind.Sent, MailFolderKind.Junk, MailFolderKind.Trash })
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
        await client.DisconnectAsync(true, ct);
        return fresh;
    }

    private static readonly Dictionary<MailFolderKind, (SpecialFolder Special, string[] Names)> FolderNames = new()
    {
        [MailFolderKind.Sent] = (SpecialFolder.Sent, ["Sent", "Gesendet", "Gesendete Objekte", "Gesendete Elemente", "Sent Items", "Sent Messages", "Sent Mail"]),
        [MailFolderKind.Junk] = (SpecialFolder.Junk, ["Junk", "Spam", "Spamverdacht", "Junk-E-Mail", "Junk E-mail", "Bulk Mail", "Unerwünscht"]),
        [MailFolderKind.Trash] = (SpecialFolder.Trash, ["Trash", "Papierkorb", "Gelöscht", "Gelöschte Objekte", "Gelöschte Elemente", "Deleted Items", "Deleted Messages"]),
    };

    private static async Task<Dictionary<MailFolderKind, IMailFolder>> FindFoldersAsync(ImapClient client, CancellationToken ct)
    {
        var result = new Dictionary<MailFolderKind, IMailFolder> { [MailFolderKind.Inbox] = client.Inbox! };
        var root = client.GetFolder(client.PersonalNamespaces[0]);
        var all = (await root.GetSubfoldersAsync(false, ct)).ToList();
        try
        {
            all.AddRange(await client.Inbox!.GetSubfoldersAsync(false, ct));
        }
        catch (ImapCommandException)
        {
            // Manche Server erlauben keine Unterordner im Posteingang.
        }
        foreach (var (kind, (special, names)) in FolderNames)
        {
            var folder = client.Capabilities.HasFlag(ImapCapabilities.SpecialUse) || client.Capabilities.HasFlag(ImapCapabilities.XList)
                ? client.GetFolder(special)
                : null;
            folder ??= names.Select(n => all.FirstOrDefault(f => f.Name.Equals(n, StringComparison.OrdinalIgnoreCase)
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
        return result;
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
                    store.FinishPending(change.Id);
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
            // Gmail und Outlook.com legen gesendete E-Mails selbst ab; der Abgleich ordnet sie danach zu.
            if (account.SignIn == SignInKind.Microsoft || client.Capabilities.HasFlag(ImapCapabilities.GMailExt1) || store.GetMessage(change.MessageRowId) is not { } message)
                return;
            if (await source.AppendAsync(message, MessageFlags.Seen, ct) is { } appended)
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
            case PendingKind.Delete:
                await source.AddFlagsAsync(uid, MessageFlags.Deleted, true, ct);
                await source.ExpungeAsync([uid], ct);
                break;
        }
    }

    private async Task<int> SyncFolderAsync(Account account, MailFolderKind kind, IMailFolder folder, IProgress<(int, int)>? progress, CancellationToken ct)
    {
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
                if (flags.HasFlag(MessageFlags.Seen) != row.IsRead)
                    store.SetReadFromServer(row.RowId, flags.HasFlag(MessageFlags.Seen));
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
                var read = flags.HasFlag(MessageFlags.Seen);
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
