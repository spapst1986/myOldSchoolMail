using System.Globalization;
using Microsoft.Data.Sqlite;
using MimeKit;

namespace MyOldschoolMail.Core;

public enum PendingKind { Move = 0, Delete = 1, MarkRead = 2, MarkUnread = 3, Append = 4 }

/// <summary>Eine Änderung, die lokal schon gilt und beim nächsten Abgleich auf dem Server nachgezogen wird.</summary>
public sealed record PendingChange(long Id, long AccountId, long MessageRowId, PendingKind Kind,
    MailFolderKind Source, MailFolderKind Target, string? Uid, string MessageId, int Attempts);

public sealed record LocalUid(long RowId, string Uid, bool IsRead, bool KeepLocal);

/// <summary>
/// Alle Daten des Programms in einer SQLite-Datei: Konten, E-Mails im Original, Adressbuch, Kalender, Einstellungen.
/// </summary>
public sealed class MailStore
{
    public const int SchemaVersion = 8;
    private readonly string _connectionString;

    public string DatabasePath { get; }

    public MailStore(string databasePath)
    {
        DatabasePath = databasePath;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            DefaultTimeout = 30,
            ForeignKeys = true,
        }.ToString();
        CreateSchema();
    }

    private void CreateSchema()
    {
        using var con = Open();
        var version = (long)Scalar(con, "PRAGMA user_version")!;
        if (version > SchemaVersion)
            throw new InvalidDataException(Texts.Get("Err_NewerData"));
        Exec(con, "PRAGMA journal_mode=WAL");
        if (version == SchemaVersion)
            return;
        if (version > 0)
        {
            Exec(con, "BEGIN;" + (version == 1 ? "ALTER TABLE accounts ADD COLUMN sign_in INTEGER NOT NULL DEFAULT 0;" : "")
                + (version < 3 ? SendersTable : "") + (version < 4 ? SudokuTable : "") + (version < 5 ? SchnapsenTable : "")
                + (version < 6 ? FoldersTable + QueueLocalDrafts : "") + (version < 7 ? SafeDomainsTable : "") + MahjongTable + $"PRAGMA user_version={SchemaVersion}; COMMIT;");
            return;
        }
        Exec(con, $"""
            BEGIN;
            CREATE TABLE accounts(
                id INTEGER PRIMARY KEY, display_name TEXT NOT NULL, address TEXT NOT NULL, user_name TEXT NOT NULL,
                kind INTEGER NOT NULL,
                in_host TEXT NOT NULL, in_port INTEGER NOT NULL, in_enc INTEGER NOT NULL,
                out_host TEXT NOT NULL, out_port INTEGER NOT NULL, out_enc INTEGER NOT NULL,
                password TEXT NOT NULL, leave_on_server INTEGER NOT NULL, sync_months INTEGER NOT NULL,
                sign_in INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE messages(
                id INTEGER PRIMARY KEY,
                account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
                folder INTEGER NOT NULL, uid TEXT, message_id TEXT NOT NULL,
                from_name TEXT NOT NULL, from_address TEXT NOT NULL, to_text TEXT NOT NULL, subject TEXT NOT NULL,
                date INTEGER NOT NULL, is_read INTEGER NOT NULL, has_attachments INTEGER NOT NULL,
                preview TEXT NOT NULL, search TEXT NOT NULL,
                keep_local INTEGER NOT NULL DEFAULT 0);
            CREATE INDEX ix_messages_list ON messages(folder, date DESC);
            CREATE INDEX ix_messages_uid ON messages(account_id, folder, uid);
            CREATE INDEX ix_messages_mid ON messages(account_id, message_id);
            CREATE TABLE bodies(
                message_row INTEGER PRIMARY KEY REFERENCES messages(id) ON DELETE CASCADE, raw BLOB NOT NULL);
            CREATE TABLE pending(
                id INTEGER PRIMARY KEY,
                account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
                message_row INTEGER NOT NULL, kind INTEGER NOT NULL,
                source INTEGER NOT NULL, target INTEGER NOT NULL, uid TEXT, message_id TEXT NOT NULL,
                attempts INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE folder_state(
                account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
                folder INTEGER NOT NULL, validity INTEGER NOT NULL, PRIMARY KEY(account_id, folder));
            CREATE TABLE pop_seen(
                account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
                uid TEXT NOT NULL, PRIMARY KEY(account_id, uid));
            CREATE TABLE contacts(id INTEGER PRIMARY KEY, name TEXT NOT NULL, address TEXT NOT NULL COLLATE NOCASE UNIQUE);
            CREATE TABLE events(id INTEGER PRIMARY KEY, title TEXT NOT NULL, place TEXT NOT NULL, note TEXT NOT NULL,
                day TEXT NOT NULL, time TEXT);
            CREATE INDEX ix_events_day ON events(day);
            {SendersTable}
            {SudokuTable}
            {SchnapsenTable}
            {MahjongTable}
            {FoldersTable}
            {SafeDomainsTable}
            CREATE TABLE settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            PRAGMA user_version={SchemaVersion};
            COMMIT;
            """);
    }

    private const string SendersTable = "CREATE TABLE senders(address TEXT PRIMARY KEY COLLATE NOCASE, rule INTEGER NOT NULL);";
    private const string SafeDomainsTable = "CREATE TABLE safe_domains(domain TEXT PRIMARY KEY, name TEXT NOT NULL, bank INTEGER NOT NULL);";
    private const string SudokuTable = "CREATE TABLE sudoku(id INTEGER PRIMARY KEY, level INTEGER NOT NULL, points INTEGER NOT NULL, mistakes INTEGER NOT NULL, hints INTEGER NOT NULL);";
    private const string SchnapsenTable = "CREATE TABLE schnapsen(id INTEGER PRIMARY KEY, players INTEGER NOT NULL, won INTEGER NOT NULL, bummerl INTEGER NOT NULL);";
    private const string MahjongTable = "CREATE TABLE mahjong(id INTEGER PRIMARY KEY, level INTEGER NOT NULL, hints INTEGER NOT NULL, shuffles INTEGER NOT NULL);";

    // Ein gelöschter Ordner gibt seine Nummer nie weiter, sonst zeigte ein offenes Fenster plötzlich fremde E-Mails.
    private static readonly string FoldersTable = $"""
        CREATE TABLE folders(
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            account_id INTEGER NOT NULL REFERENCES accounts(id) ON DELETE CASCADE,
            path TEXT NOT NULL, name TEXT NOT NULL, state TEXT NOT NULL DEFAULT '', UNIQUE(account_id, path));
        INSERT INTO sqlite_sequence VALUES('folders', {OwnFolder.FirstId - 1});
        """;

    /// <summary>Entwürfe, die nur auf dem Computer liegen, kommen beim nächsten Abgleich auf den IMAP-Server.</summary>
    private const string QueueLocalDrafts = """
        INSERT INTO pending(account_id,message_row,kind,source,target,uid,message_id)
        SELECT m.account_id,m.id,4,2,2,NULL,m.message_id FROM messages m JOIN accounts a ON a.id=m.account_id
        WHERE m.folder=2 AND m.uid IS NULL AND a.kind=0;
        """;

    // ---- Konten ----

    public IReadOnlyList<Account> GetAccounts() => Query("SELECT * FROM accounts ORDER BY id", r => new Account
    {
        Id = r.GetInt64(0),
        DisplayName = r.GetString(1),
        Address = r.GetString(2),
        UserName = r.GetString(3),
        Kind = (IncomingKind)r.GetInt32(4),
        Incoming = new(r.GetString(5), r.GetInt32(6), (Encryption)r.GetInt32(7)),
        Outgoing = new(r.GetString(8), r.GetInt32(9), (Encryption)r.GetInt32(10)),
        ProtectedPassword = r.GetString(11),
        LeaveOnServer = r.GetBoolean(12),
        SyncMonths = r.GetInt32(13),
        SignIn = (SignInKind)r.GetInt32(14),
    });

    public Account SaveAccount(Account a)
    {
        (string, object?)[] args =
        [
            ("$dn", a.DisplayName), ("$ad", a.Address), ("$un", a.UserName), ("$k", (int)a.Kind),
            ("$ih", a.Incoming.Host), ("$ip", a.Incoming.Port), ("$ie", (int)a.Incoming.Encryption),
            ("$oh", a.Outgoing.Host), ("$op", a.Outgoing.Port), ("$oe", (int)a.Outgoing.Encryption),
            ("$pw", a.ProtectedPassword), ("$ls", a.LeaveOnServer), ("$sm", a.SyncMonths), ("$si", (int)a.SignIn), ("$id", a.Id),
        ];
        using var con = Open();
        if (a.Id == 0)
        {
            var id = (long)Scalar(con, """
                INSERT INTO accounts(display_name,address,user_name,kind,in_host,in_port,in_enc,out_host,out_port,out_enc,password,leave_on_server,sync_months,sign_in)
                VALUES($dn,$ad,$un,$k,$ih,$ip,$ie,$oh,$op,$oe,$pw,$ls,$sm,$si) RETURNING id
                """, args)!;
            return a with { Id = id };
        }
        Exec(con, """
            UPDATE accounts SET display_name=$dn,address=$ad,user_name=$un,kind=$k,in_host=$ih,in_port=$ip,in_enc=$ie,
                out_host=$oh,out_port=$op,out_enc=$oe,password=$pw,leave_on_server=$ls,sync_months=$sm,sign_in=$si WHERE id=$id
            """, args);
        return a;
    }

    /// <summary>Speichert nur den erneuerten Schlüssel, damit gleichzeitige Änderungen am Konto nicht verloren gehen.</summary>
    public void SetSecret(long accountId, string protectedPassword) => Exec(
        "UPDATE accounts SET password=$p WHERE id=$id", ("$p", protectedPassword), ("$id", accountId));

    /// <summary>Entfernt das Konto und seine lokalen E-Mails. Auf dem Server ändert sich nichts.</summary>
    public void DeleteAccount(long id) => Exec("DELETE FROM accounts WHERE id=$id", ("$id", id));

    // ---- E-Mails lesen ----

    private const string InfoColumns =
        "id,account_id,folder,from_name,from_address,to_text,subject,date,is_read,has_attachments,preview";

    private static MessageInfo ReadInfo(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(0),
        AccountId = r.GetInt64(1),
        Folder = (MailFolderKind)r.GetInt32(2),
        FromName = r.GetString(3),
        FromAddress = r.GetString(4),
        To = r.GetString(5),
        Subject = r.GetString(6),
        Date = DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(7)).ToLocalTime(),
        IsRead = r.GetBoolean(8),
        HasAttachments = r.GetBoolean(9),
        Preview = r.GetString(10),
    };

    public IReadOnlyList<MessageInfo> ListMessages(MailFolderKind folder, string? search = null, int limit = 100)
    {
        var words = (search ?? "").ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var args = new List<(string, object?)> { ("$f", (int)folder), ("$l", limit) };
        var where = "folder=$f";
        for (var i = 0; i < words.Length; i++)
        {
            where += $" AND search LIKE $w{i} ESCAPE '\\'";
            var word = words[i].Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            args.Add(($"$w{i}", $"%{word}%"));
        }
        return Query($"SELECT {InfoColumns} FROM messages WHERE {where} ORDER BY date DESC, id DESC LIMIT $l", ReadInfo, [.. args]);
    }

    public MessageInfo? GetInfo(long id) =>
        Query($"SELECT {InfoColumns} FROM messages WHERE id=$id", ReadInfo, ("$id", id)).FirstOrDefault();

    public int CountUnread(MailFolderKind folder)
    {
        using var con = Open();
        return (int)(long)Scalar(con, "SELECT COUNT(*) FROM messages WHERE folder=$f AND is_read=0", ("$f", (int)folder))!;
    }

    public int Count(MailFolderKind folder)
    {
        using var con = Open();
        return (int)(long)Scalar(con, "SELECT COUNT(*) FROM messages WHERE folder=$f", ("$f", (int)folder))!;
    }

    public byte[]? GetRaw(long id)
    {
        using var con = Open();
        return (byte[]?)Scalar(con, "SELECT raw FROM bodies WHERE message_row=$id", ("$id", id));
    }

    public MimeMessage? GetMessage(long id) => GetRaw(id) is { } raw ? MimeMessage.Load(new MemoryStream(raw)) : null;

    // ---- E-Mails schreiben ----

    /// <param name="popUid">Bei POP wird die Kennung im selben Schritt als abgeholt vermerkt.</param>
    public long AddMessage(long accountId, MailFolderKind folder, string? uid, byte[] raw, bool isRead,
        DateTimeOffset? received = null, string? popUid = null)
    {
        var m = MimeMessage.Load(new MemoryStream(raw));
        var from = m.From.Mailboxes.FirstOrDefault() ?? m.Sender;
        var text = MessageText.PlainText(m);
        var subject = MessageText.OneLine(m.Subject);
        var to = MessageText.Names(m.To.Concat(m.Cc));
        var fromName = MessageText.OneLine(from?.Name);
        var fromAddress = from?.Address ?? "";
        var date = received ?? m.Date;
        if (date.Year < 1980 || date > DateTimeOffset.Now.AddDays(2))
            date = DateTimeOffset.Now;
        var search = string.Join('\n', subject, fromName, fromAddress, to, text.Length > 20000 ? text[..20000] : text)
            .ToLowerInvariant();

        using var con = Open();
        using var tx = con.BeginTransaction();
        var id = (long)Scalar(con, """
            INSERT INTO messages(account_id,folder,uid,message_id,from_name,from_address,to_text,subject,date,is_read,has_attachments,preview,search)
            VALUES($a,$f,$u,$m,$fn,$fa,$to,$s,$d,$r,$h,$p,$q) RETURNING id
            """,
            ("$a", accountId), ("$f", (int)folder), ("$u", uid), ("$m", m.MessageId ?? ""), ("$fn", fromName),
            ("$fa", fromAddress), ("$to", to), ("$s", subject), ("$d", date.ToUnixTimeSeconds()), ("$r", isRead),
            ("$h", MessageText.Attachments(m).Any()), ("$p", MessageText.Preview(text)), ("$q", search))!;
        Exec(con, "INSERT INTO bodies VALUES($id,$raw)", ("$id", id), ("$raw", raw));
        if (popUid != null)
            Exec(con, "INSERT OR IGNORE INTO pop_seen VALUES($a,$u)", ("$a", accountId), ("$u", popUid));
        tx.Commit();
        return id;
    }

    public void SetRead(long id, bool read)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        var row = Row(con, id);
        if (row != null && row.IsRead != read)
        {
            Exec(con, "UPDATE messages SET is_read=$r WHERE id=$id", ("$r", read), ("$id", id));
            if (row.IsImap && row.Uid != null)
                AddPending(con, row, read ? PendingKind.MarkRead : PendingKind.MarkUnread, row.Folder);
        }
        tx.Commit();
    }

    public void Move(long id, MailFolderKind target)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        var row = Row(con, id);
        if (row != null && row.Folder != target)
        {
            // Eine noch nicht übertragene Verschiebung wird geändert statt eine zweite anzuhängen.
            var open = Query(con, "SELECT id,source,uid FROM pending WHERE message_row=$id AND kind=0",
                r => (Id: r.GetInt64(0), Source: (MailFolderKind)r.GetInt32(1), Uid: r.IsDBNull(2) ? null : r.GetString(2)),
                ("$id", id)).FirstOrDefault();
            string? uid = null;
            if (open.Id != 0 && open.Source == target)
            {
                Exec(con, "DELETE FROM pending WHERE id=$p", ("$p", open.Id));
                uid = open.Uid;
            }
            else if (open.Id != 0)
                Exec(con, "UPDATE pending SET target=$t WHERE id=$p", ("$t", (int)target), ("$p", open.Id));
            else if (row.IsImap && (row.Uid != null || !row.KeepLocal))
                AddPending(con, row, PendingKind.Move, target);
            else if (!row.IsImap)
                uid = row.Uid;
            Exec(con, "UPDATE messages SET folder=$t, uid=$u WHERE id=$id", ("$t", (int)target), ("$u", uid), ("$id", id));
        }
        tx.Commit();
    }

    /// <summary>Löscht endgültig, beim nächsten Abgleich auch auf dem Server.</summary>
    public void DeleteForever(long id)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        DeleteForever(con, id);
        tx.Commit();
    }

    public void EmptyFolder(MailFolderKind folder)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        foreach (var id in Query(con, "SELECT id FROM messages WHERE folder=$f", r => r.GetInt64(0), ("$f", (int)folder)))
            DeleteForever(con, id);
        tx.Commit();
    }

    private static void DeleteForever(SqliteConnection con, long id)
    {
        if (Row(con, id) is not { } row)
            return;
        var move = Query(con, "SELECT source,uid FROM pending WHERE message_row=$id AND kind=0",
            r => (Source: (MailFolderKind)r.GetInt32(0), Uid: r.IsDBNull(1) ? null : r.GetString(1), Found: true), ("$id", id)).FirstOrDefault();
        Exec(con, "DELETE FROM pending WHERE message_row=$id", ("$id", id));
        if (move.Found)
            row = row with { Folder = move.Source, Uid = move.Uid };
        if (row.Uid != null || (row.IsImap && !row.KeepLocal && row.MessageId != ""))
            AddPending(con, row, PendingKind.Delete, row.Folder);
        Exec(con, "DELETE FROM messages WHERE id=$id", ("$id", id));
    }

    /// <summary>Merkt vor, dass eine hier entstandene E-Mail (gesendet oder Entwurf) auf den Server kopiert wird.</summary>
    public void QueueAppend(long id)
    {
        using var con = Open();
        if (Row(con, id) is { IsImap: true } row)
            AddPending(con, row, PendingKind.Append, row.Folder);
    }

    private sealed record StoredRow(long Id, long AccountId, MailFolderKind Folder, string? Uid, string MessageId, bool IsRead, bool KeepLocal, bool IsImap);

    private static StoredRow? Row(SqliteConnection con, long id) => Query(con,
        "SELECT m.id,m.account_id,m.folder,m.uid,m.message_id,m.is_read,m.keep_local,a.kind FROM messages m JOIN accounts a ON a.id=m.account_id WHERE m.id=$id",
        r => new StoredRow(r.GetInt64(0), r.GetInt64(1), (MailFolderKind)r.GetInt32(2), r.IsDBNull(3) ? null : r.GetString(3),
            r.GetString(4), r.GetBoolean(5), r.GetBoolean(6), r.GetInt32(7) == (int)IncomingKind.Imap), ("$id", id)).FirstOrDefault();

    private static void AddPending(SqliteConnection con, StoredRow row, PendingKind kind, MailFolderKind target) => Exec(con,
        "INSERT INTO pending(account_id,message_row,kind,source,target,uid,message_id) VALUES($a,$r,$k,$s,$t,$u,$m)",
        ("$a", row.AccountId), ("$r", row.Id), ("$k", (int)kind), ("$s", (int)row.Folder), ("$t", (int)target),
        ("$u", row.Uid), ("$m", row.MessageId));

    // ---- Eigene Ordner ----

    public IReadOnlyList<OwnFolder> GetOwnFolders() =>
        [.. Query("""
                SELECT f.id,f.account_id,f.path,f.name,f.state,(SELECT COUNT(*) FROM messages m WHERE m.folder=f.id AND m.is_read=0) FROM folders f
                """, r => new OwnFolder((MailFolderKind)r.GetInt32(0), r.GetInt64(1), r.GetString(2), r.GetString(3), r.GetInt32(5), r.GetString(4)))
            .OrderBy(f => f.AccountId).ThenBy(f => f.Name, StringComparer.Create(CultureInfo.GetCultureInfo("de-DE"), true))];

    /// <summary>
    /// Übernimmt die Ordnerliste des Servers. Dort gelöschte Ordner verschwinden samt ihren E-Mails, nur
    /// wiederhergestellte E-Mails halten ihren Ordner fest.
    /// </summary>
    public void SetOwnFolders(long accountId, IReadOnlyCollection<(string Path, string Name)> onServer)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        foreach (var (path, name) in onServer)
            Exec(con, "INSERT INTO folders(account_id,path,name) VALUES($a,$p,$n) ON CONFLICT(account_id,path) DO UPDATE SET name=$n",
                ("$a", accountId), ("$p", path), ("$n", name));
        var paths = onServer.Select(f => f.Path).ToHashSet();
        foreach (var (id, _) in Query(con, "SELECT id,path FROM folders WHERE account_id=$a", r => (Id: r.GetInt64(0), Path: r.GetString(1)), ("$a", accountId))
            .Where(f => !paths.Contains(f.Path)))
            // Was erst hierher verschoben werden sollte, liegt auf dem Server noch am alten Platz und kommt von dort wieder.
            Exec(con, """
                DELETE FROM messages WHERE folder=$f AND keep_local=0;
                UPDATE messages SET uid=NULL WHERE folder=$f;
                DELETE FROM pending WHERE source=$f OR target=$f;
                DELETE FROM folder_state WHERE folder=$f;
                DELETE FROM folders WHERE id=$f AND NOT EXISTS(SELECT 1 FROM messages WHERE folder=$f);
                """, ("$f", id));
        tx.Commit();
    }

    /// <summary>Merkt sich den Stand des Servers, damit unveränderte Ordner beim nächsten Mal übersprungen werden.</summary>
    public void SetFolderState(MailFolderKind folder, string state) => Exec(
        "UPDATE folders SET state=$s WHERE id=$f", ("$s", state), ("$f", (int)folder));

    // ---- Abgleich mit dem Server ----

    public IReadOnlyList<PendingChange> GetPending(long accountId) => Query(
        "SELECT id,account_id,message_row,kind,source,target,uid,message_id,attempts FROM pending WHERE account_id=$a ORDER BY id",
        r => new PendingChange(r.GetInt64(0), r.GetInt64(1), r.GetInt64(2), (PendingKind)r.GetInt32(3), (MailFolderKind)r.GetInt32(4),
            (MailFolderKind)r.GetInt32(5), r.IsDBNull(6) ? null : r.GetString(6), r.GetString(7), r.GetInt32(8)), ("$a", accountId));

    public void FinishPending(long pendingId) => Exec("DELETE FROM pending WHERE id=$id", ("$id", pendingId));

    public void FailPending(long pendingId) => Exec("UPDATE pending SET attempts=attempts+1 WHERE id=$id", ("$id", pendingId));

    /// <summary>Trägt die neue Server-Kennung nach, sofern die E-Mail inzwischen nicht wieder verschoben wurde.</summary>
    public void SetUid(long rowId, MailFolderKind folder, string uid) => Exec(
        "UPDATE messages SET uid=$u WHERE id=$id AND folder=$f AND uid IS NULL", ("$u", uid), ("$id", rowId), ("$f", (int)folder));

    public IReadOnlyList<LocalUid> GetUids(long accountId, MailFolderKind folder) => Query(
        "SELECT id,uid,is_read,keep_local FROM messages WHERE account_id=$a AND folder=$f AND uid IS NOT NULL",
        r => new LocalUid(r.GetInt64(0), r.GetString(1), r.GetBoolean(2), r.GetBoolean(3)), ("$a", accountId), ("$f", (int)folder));

    /// <summary>Vergibt der Server seine Kennungen neu, gelten die alten nicht mehr; zugeordnet wird dann über die Message-ID.</summary>
    public void EnsureValidity(long accountId, MailFolderKind folder, uint validity)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        (string, object?)[] args = [("$a", accountId), ("$f", (int)folder), ("$v", (long)validity)];
        var old = (long?)Scalar(con, "SELECT validity FROM folder_state WHERE account_id=$a AND folder=$f", args);
        if (old != validity)
        {
            if (old != null)
            {
                Exec(con, "UPDATE messages SET uid=NULL WHERE account_id=$a AND folder=$f", args);
                Exec(con, "UPDATE pending SET uid=NULL WHERE account_id=$a AND source=$f", args);
            }
            Exec(con, "INSERT INTO folder_state VALUES($a,$f,$v) ON CONFLICT DO UPDATE SET validity=$v", args);
        }
        tx.Commit();
    }

    /// <summary>Ordnet eine Server-E-Mail einer lokalen ohne Kennung zu (gesendet oder verschoben).</summary>
    public bool Adopt(long accountId, MailFolderKind folder, string uid, string? messageId, bool isRead)
    {
        if (string.IsNullOrEmpty(messageId))
            return false;
        using var con = Open();
        return Exec(con, """
            UPDATE messages SET uid=$u, is_read=$r, keep_local=0 WHERE id=(
                SELECT id FROM messages WHERE account_id=$a AND folder=$f AND uid IS NULL AND message_id=$m LIMIT 1)
            """, ("$u", uid), ("$r", isRead), ("$a", accountId), ("$f", (int)folder), ("$m", messageId)) > 0;
    }

    /// <summary>
    /// Outlook.com legt Gesendetes selbst ab und kann dabei die Message-ID ändern. Dann zählen Betreff und Uhrzeit.
    /// </summary>
    public bool AdoptSent(long accountId, string uid, string? subject, DateTimeOffset? date)
    {
        if (date is not { } d)
            return false;
        using var con = Open();
        return Exec(con, """
            UPDATE messages SET uid=$u, keep_local=0 WHERE id=(
                SELECT id FROM messages WHERE account_id=$a AND folder=$f AND uid IS NULL AND subject=$s AND ABS(date-$d)<=120
                ORDER BY ABS(date-$d) LIMIT 1)
            """, ("$u", uid), ("$a", accountId), ("$f", (int)MailFolderKind.Sent), ("$s", MessageText.OneLine(subject)), ("$d", d.ToUnixTimeSeconds())) > 0;
    }

    public void SetReadFromServer(long rowId, bool isRead) => Exec(
        "UPDATE messages SET is_read=$r WHERE id=$id AND NOT EXISTS(SELECT 1 FROM pending WHERE message_row=$id)", ("$r", isRead), ("$id", rowId));

    /// <summary>Auf dem Server gelöscht: lokal entfernen, wiederhergestellte E-Mails aber behalten.</summary>
    public void RemoveGone(IEnumerable<LocalUid> gone, MailFolderKind folder)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        foreach (var g in gone)
        {
            (string, object?)[] args = [("$id", g.RowId), ("$u", g.Uid), ("$f", (int)folder)];
            Exec(con, g.KeepLocal
                ? "UPDATE messages SET uid=NULL WHERE id=$id AND uid=$u AND folder=$f"
                : "DELETE FROM messages WHERE id=$id AND uid=$u AND folder=$f", args);
        }
        tx.Commit();
    }

    /// <summary>Wiederhergestellte E-Mails, die es auf dem Server noch gibt, werden wieder normal abgeglichen.</summary>
    public void ConfirmOnServer(long rowId) => Exec("UPDATE messages SET keep_local=0 WHERE id=$id AND uid IS NOT NULL", ("$id", rowId));

    public HashSet<string> GetPopSeen(long accountId) =>
        [.. Query("SELECT uid FROM pop_seen WHERE account_id=$a", r => r.GetString(0), ("$a", accountId))];

    public void ForgetPopSeen(long accountId, IEnumerable<string> uids)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        foreach (var uid in uids)
            Exec(con, "DELETE FROM pop_seen WHERE account_id=$a AND uid=$u", ("$a", accountId), ("$u", uid));
        tx.Commit();
    }

    // ---- Adressbuch ----

    public IReadOnlyList<Contact> GetContacts() =>
        [.. Query("SELECT id,name,address FROM contacts", r => new Contact(r.GetInt64(0), r.GetString(1), r.GetString(2)))
            .OrderBy(c => c.Name == "" ? c.Address : c.Name, StringComparer.Create(CultureInfo.GetCultureInfo("de-DE"), true))];

    public void SaveContact(Contact c)
    {
        if (c.Id != 0)
            Exec("DELETE FROM contacts WHERE id=$id", ("$id", c.Id));
        Exec("INSERT INTO contacts(name,address) VALUES($n,$a) ON CONFLICT(address) DO UPDATE SET name=$n",
            ("$n", c.Name.Trim()), ("$a", c.Address.Trim()));
    }

    /// <summary>Merkt sich Empfänger beim Senden, ohne einen selbst vergebenen Namen zu überschreiben.</summary>
    public void RememberContact(string name, string address) => Exec(
        "INSERT INTO contacts(name,address) VALUES($n,$a) ON CONFLICT(address) DO UPDATE SET name=$n WHERE name=''",
        ("$n", name.Trim()), ("$a", address.Trim()));

    public void DeleteContact(long id) => Exec("DELETE FROM contacts WHERE id=$id", ("$id", id));

    // ---- Absender ----

    public IReadOnlyList<string> GetSenders(SenderRule rule) =>
        Query("SELECT address FROM senders WHERE rule=$r ORDER BY address", r => r.GetString(0), ("$r", (int)rule));

    public SenderRule? GetSenderRule(string address)
    {
        using var con = Open();
        return (SenderRule?)(long?)Scalar(con, "SELECT rule FROM senders WHERE address=$a", ("$a", address));
    }

    /// <param name="rule">null = wieder wie jeder andere Absender behandeln.</param>
    public void SetSenderRule(string address, SenderRule? rule)
    {
        if (rule is { } r)
            Exec("INSERT INTO senders VALUES($a,$r) ON CONFLICT DO UPDATE SET rule=$r", ("$a", address), ("$r", (int)r));
        else
            Exec("DELETE FROM senders WHERE address=$a", ("$a", address));
    }

    /// <summary>Banken zuerst.</summary>
    public IReadOnlyList<SafeDomain> GetSafeDomains() =>
        Query("SELECT domain,name,bank FROM safe_domains ORDER BY bank DESC, name COLLATE NOCASE", r => new SafeDomain(r.GetString(0), r.GetString(1), r.GetBoolean(2)));

    public void SaveSafeDomain(SafeDomain d) => Exec("INSERT INTO safe_domains VALUES($d,$n,$b) ON CONFLICT DO UPDATE SET name=$n, bank=$b",
        ("$d", d.Domain), ("$n", d.Name), ("$b", d.IsBank ? 1 : 0));

    public void DeleteSafeDomain(string domain) => Exec("DELETE FROM safe_domains WHERE domain=$d", ("$d", domain));

    /// <summary>Verschiebt eine neue E-Mail in den Spam-Ordner, wenn ihr Absender gesperrt ist.</summary>
    public bool JunkIfBlocked(long id)
    {
        if (GetInfo(id) is not { } info || GetSenderRule(info.FromAddress) != SenderRule.Blocked)
            return false;
        Move(id, MailFolderKind.Junk);
        return true;
    }

    // ---- Kalender ----

    public IReadOnlyList<CalendarEntry> GetEntries(DateOnly from, DateOnly to) => Query(
        "SELECT id,title,place,note,day,time FROM events WHERE day BETWEEN $f AND $t ORDER BY day, time IS NOT NULL, time, id",
        r => new CalendarEntry
        {
            Id = r.GetInt64(0),
            Title = r.GetString(1),
            Place = r.GetString(2),
            Note = r.GetString(3),
            Day = DateOnly.ParseExact(r.GetString(4), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Time = r.IsDBNull(5) ? null : TimeOnly.ParseExact(r.GetString(5), "HH:mm", CultureInfo.InvariantCulture),
        }, ("$f", Iso(from)), ("$t", Iso(to)));

    public void SaveEntry(CalendarEntry e) => Exec(e.Id == 0
        ? "INSERT INTO events(title,place,note,day,time) VALUES($t,$p,$n,$d,$c)"
        : "UPDATE events SET title=$t,place=$p,note=$n,day=$d,time=$c WHERE id=$id",
        ("$t", e.Title), ("$p", e.Place), ("$n", e.Note), ("$d", Iso(e.Day)),
        ("$c", e.Time?.ToString("HH:mm", CultureInfo.InvariantCulture)), ("$id", e.Id));

    public void DeleteEntry(long id) => Exec("DELETE FROM events WHERE id=$id", ("$id", id));

    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // ---- Sudoku ----

    /// <summary>Das angefangene Spiel.</summary>
    public SudokuGame? LoadSudoku() => SudokuGame.Load(GetSetting("sudokugame"));

    public void SaveSudoku(SudokuGame game) => SetSetting("sudokugame", game.Save());

    /// <summary>Trägt ein gelöstes Spiel ein und beendet es, damit es nicht doppelt zählt.</summary>
    public void FinishSudoku(SudokuGame game)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        Exec(con, "INSERT INTO sudoku(level,points,mistakes,hints) VALUES($l,$p,$m,$h)",
            ("$l", (int)game.Puzzle.Level), ("$p", game.Points), ("$m", game.Mistakes), ("$h", game.Hints));
        Exec(con, "DELETE FROM settings WHERE key='sudokugame'");
        tx.Commit();
    }

    /// <summary>Immer alle vier Stufen, auch noch nie gespielte.</summary>
    public IReadOnlyList<SudokuStatistics> GetSudokuStatistics()
    {
        var played = Query("SELECT level,COUNT(*),SUM(mistakes=0),SUM(points),SUM(hints) FROM sudoku GROUP BY level",
            r => new SudokuStatistics((SudokuLevel)r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4)));
        return [.. Enum.GetValues<SudokuLevel>().Select(l => played.FirstOrDefault(p => p.Level == l) ?? new(l, 0, 0, 0, 0))];
    }

    // ---- Schnapsen ----

    /// <summary>Die angefangene Partie.</summary>
    public SchnapsenGame? LoadSchnapsen() => SchnapsenGame.Load(GetSetting("schnapsengame"));

    public void SaveSchnapsen(SchnapsenGame game) => SetSetting("schnapsengame", game.Save());

    /// <summary>Trägt eine fertige Partie ein und beendet sie, damit sie nicht doppelt zählt.</summary>
    public void FinishSchnapsen(SchnapsenGame game)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        Exec(con, "INSERT INTO schnapsen(players,won,bummerl) VALUES($p,$w,$b)", ("$p", game.Players), ("$w", game.HumanWon ? 1 : 0), ("$b", game.BummerlOf(0)));
        Exec(con, "DELETE FROM settings WHERE key='schnapsengame'");
        tx.Commit();
    }

    /// <summary>Immer zu zweit, zu dritt und zu viert, auch noch nie gespielt.</summary>
    public IReadOnlyList<SchnapsenStatistics> GetSchnapsenStatistics()
    {
        var played = Query("SELECT players,COUNT(*),SUM(won),SUM(bummerl) FROM schnapsen GROUP BY players",
            r => new SchnapsenStatistics(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3)));
        return [.. Enumerable.Range(2, 3).Select(n => played.FirstOrDefault(p => p.Players == n) ?? new(n, 0, 0, 0))];
    }

    // ---- Mahjong ----

    /// <summary>Das angefangene Spiel.</summary>
    public MahjongGame? LoadMahjong() => MahjongGame.Load(GetSetting("mahjonggame"));

    public void SaveMahjong(MahjongGame game) => SetSetting("mahjonggame", game.Save());

    /// <summary>Trägt ein fertiges Spiel ein und beendet es, damit es nicht doppelt zählt.</summary>
    public void FinishMahjong(MahjongGame game)
    {
        using var con = Open();
        using var tx = con.BeginTransaction();
        Exec(con, "INSERT INTO mahjong(level,hints,shuffles) VALUES($l,$h,$s)", ("$l", (int)game.Level), ("$h", game.Hints), ("$s", game.Shuffles));
        Exec(con, "DELETE FROM settings WHERE key='mahjonggame'");
        tx.Commit();
    }

    /// <summary>Immer alle drei Stufen, auch noch nie gespielte.</summary>
    public IReadOnlyList<MahjongStatistics> GetMahjongStatistics()
    {
        var played = Query("SELECT level,COUNT(*),SUM(hints=0 AND shuffles=0),SUM(hints),SUM(shuffles) FROM mahjong GROUP BY level",
            r => new MahjongStatistics((MahjongLevel)r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4)));
        return [.. Enum.GetValues<MahjongLevel>().Select(l => played.FirstOrDefault(p => p.Level == l) ?? new(l, 0, 0, 0, 0))];
    }

    // ---- Einstellungen ----

    public string? GetSetting(string key)
    {
        using var con = Open();
        return (string?)Scalar(con, "SELECT value FROM settings WHERE key=$k", ("$k", key));
    }

    public void SetSetting(string key, string value) => Exec(
        "INSERT INTO settings VALUES($k,$v) ON CONFLICT DO UPDATE SET value=$v", ("$k", key), ("$v", value));

    // ---- Sicherung ----

    /// <summary>Schreibt eine in sich stimmige Kopie, auch während gerade E-Mails abgeholt werden.</summary>
    public void CopyTo(string targetPath)
    {
        using var con = Open();
        Copy(con, targetPath);
    }

    /// <summary>Wie <see cref="CopyTo"/>, ohne an der fremden Datei etwas zu ändern. Sie darf gerade in Verwendung sein.</summary>
    public static void CopyFile(string sourcePath, string targetPath)
    {
        using var con = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = sourcePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        con.Open();
        Copy(con, targetPath);
    }

    private static void Copy(SqliteConnection source, string targetPath)
    {
        using var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = targetPath, Pooling = false }.ToString());
        target.Open();
        source.BackupDatabase(target);
        Exec(target, "PRAGMA journal_mode=DELETE");
    }

    /// <summary>
    /// Nach dem Wiederherstellen: E-Mails, die es auf dem Server nicht mehr gibt, bleiben erhalten,
    /// und alte, noch nicht übertragene Löschungen werden nicht nachgeholt.
    /// </summary>
    public void MarkAsRestored() => Exec("DELETE FROM pending; UPDATE messages SET keep_local=1; UPDATE folders SET state='';" + QueueLocalDrafts);

    /// <summary>Gibt die Datei frei, damit sie ersetzt werden kann.</summary>
    public void ReleaseFile()
    {
        Exec("PRAGMA wal_checkpoint(TRUNCATE)");
        SqliteConnection.ClearAllPools();
    }

    // ---- Hilfen ----

    private SqliteConnection Open()
    {
        var con = new SqliteConnection(_connectionString);
        con.Open();
        return con;
    }

    private void Exec(string sql, params (string, object?)[] args)
    {
        using var con = Open();
        Exec(con, sql, args);
    }

    private IReadOnlyList<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string, object?)[] args)
    {
        using var con = Open();
        return Query(con, sql, map, args);
    }

    private static SqliteCommand Command(SqliteConnection con, string sql, (string, object?)[] args)
    {
        var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private static int Exec(SqliteConnection con, string sql, params (string, object?)[] args)
    {
        using var cmd = Command(con, sql, args);
        return cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection con, string sql, params (string, object?)[] args)
    {
        using var cmd = Command(con, sql, args);
        return cmd.ExecuteScalar() is { } v and not DBNull ? v : null;
    }

    private static List<T> Query<T>(SqliteConnection con, string sql, Func<SqliteDataReader, T> map, params (string, object?)[] args)
    {
        using var cmd = Command(con, sql, args);
        using var r = cmd.ExecuteReader();
        var list = new List<T>();
        while (r.Read())
            list.Add(map(r));
        return list;
    }
}
