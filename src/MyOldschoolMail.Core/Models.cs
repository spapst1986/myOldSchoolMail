namespace MyOldschoolMail.Core;

/// <summary>
/// Die festen Ordner. Werte ab <see cref="OwnFolder.FirstId"/> sind eigene Ordner aus der Tabelle folders; dadurch
/// gelten Verschieben, Löschen und Abgleich für sie ohne Sonderfälle.
/// </summary>
public enum MailFolderKind { Inbox = 0, Sent = 1, Drafts = 2, Junk = 3, Trash = 4 }

/// <summary>Ein Ordner, den der Benutzer selbst auf dem IMAP-Server angelegt hat.</summary>
public sealed record OwnFolder(MailFolderKind Id, long AccountId, string Path, string Name, int Unread, string State)
{
    public const int FirstId = 100;
}

public static class MailFolders
{
    public static bool IsOwn(this MailFolderKind folder) => (int)folder >= OwnFolder.FirstId;
}

public enum IncomingKind { Imap = 0, Pop = 1 }

public enum SignInKind { Password = 0, Microsoft = 1 }

/// <summary>None gibt es nur für die Tests gegen einen lokalen Server, die Oberfläche bietet es nicht an.</summary>
public enum Encryption { Ssl = 0, StartTls = 1, None = 2 }

public sealed record ServerAddress(string Host, int Port, Encryption Encryption);

public sealed record Account
{
    public long Id { get; init; }
    public string DisplayName { get; init; } = "";
    public string Address { get; init; } = "";
    public string UserName { get; init; } = "";
    public IncomingKind Kind { get; init; }
    public ServerAddress Incoming { get; init; } = new("", 993, Encryption.Ssl);
    public ServerAddress Outgoing { get; init; } = new("", 587, Encryption.StartTls);

    public SignInKind SignIn { get; init; }

    /// <summary>
    /// Passwort oder, bei Microsoft, der Schlüssel zum Erneuern des Zugangs.
    /// Verschlüsselt durch den <see cref="IPasswordVault"/>, nie im Klartext.
    /// </summary>
    public string ProtectedPassword { get; init; } = "";

    /// <summary>Nur POP: E-Mails nach dem Abholen auf dem Server lassen.</summary>
    public bool LeaveOnServer { get; init; } = true;

    /// <summary>Nur IMAP: so viele Monate zurück werden E-Mails geladen, 0 = alle.</summary>
    public int SyncMonths { get; init; } = 12;
}

public interface IPasswordVault
{
    string Protect(string password);

    /// <summary>null, wenn das Passwort auf diesem Rechner nicht lesbar ist (z. B. nach dem Wiederherstellen auf einem neuen PC).</summary>
    string? Unprotect(string protectedPassword);
}

public sealed record MessageInfo
{
    public long Id { get; init; }
    public long AccountId { get; init; }
    public MailFolderKind Folder { get; init; }
    public string FromName { get; init; } = "";
    public string FromAddress { get; init; } = "";
    public string To { get; init; } = "";
    public string Subject { get; init; } = "";
    public DateTimeOffset Date { get; init; }
    public bool IsRead { get; init; }
    public bool HasAttachments { get; init; }
    public string Preview { get; init; } = "";
}

/// <summary>Was der Benutzer über einen Absender entschieden hat.</summary>
public enum SenderRule { Blocked = 1, Trusted = 2 }

public sealed record Contact(long Id, string Name, string Address);

public sealed record CalendarEntry
{
    public long Id { get; init; }
    public string Title { get; init; } = "";
    public string Place { get; init; } = "";
    public string Note { get; init; } = "";
    public DateOnly Day { get; init; }

    /// <summary>null = ganztägig.</summary>
    public TimeOnly? Time { get; init; }
}
