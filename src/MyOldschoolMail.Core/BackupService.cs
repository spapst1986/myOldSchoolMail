using System.Globalization;
using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace MyOldschoolMail.Core;

public sealed record BackupFile(string Path, DateTime Created, long Size);

/// <summary>Sichert alle Daten in eine ZIP-Datei in einem Ordner nach Wahl und stellt sie von dort wieder her.</summary>
public static class BackupService
{
    private const string Prefix = "myOldSchoolMail ";

    // Bis 0.10.0 hieß das Programm „myOldschoolMail“; diese Sicherungen zählen weiter mit.
    private static readonly EnumerationOptions AnyCase = new() { MatchCasing = MatchCasing.CaseInsensitive };
    private const string EntryName = "mail.db";
    public const int KeepCount = 5;

    public static BackupFile Create(MailStore store, string folder, DateTime now)
    {
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, Prefix + now.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture) + ".zip");
        // Erst vollständig unter anderem Namen schreiben: eine abgebrochene Sicherung sieht nie wie eine fertige aus.
        var unfinished = target + ".tmp";
        var copy = target + ".db.tmp";
        try
        {
            store.CopyTo(copy);
            using (var zip = ZipFile.Open(unfinished, ZipArchiveMode.Create))
                zip.CreateEntryFromFile(copy, EntryName, CompressionLevel.Fastest);
            File.Move(unfinished, target, overwrite: true);
        }
        finally
        {
            File.Delete(copy);
            File.Delete(unfinished);
        }
        foreach (var old in List(folder).Skip(KeepCount))
            File.Delete(old.Path);
        return new(target, now, new FileInfo(target).Length);
    }

    /// <summary>Die Sicherungen im Ordner, neueste zuerst. Andere Dateien bleiben unbeachtet.</summary>
    public static IReadOnlyList<BackupFile> List(string folder)
    {
        if (!Directory.Exists(folder))
            return [];
        return [.. Directory.GetFiles(folder, Prefix + "*.zip", AnyCase)
            .Select(p => (Path: p, Ok: DateTime.TryParseExact(Path.GetFileNameWithoutExtension(p)[Prefix.Length..], "yyyy-MM-dd HH-mm-ss",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var d), Date: d))
            .Where(x => x.Ok)
            .OrderByDescending(x => x.Date)
            .Select(x => new BackupFile(x.Path, x.Date, new FileInfo(x.Path).Length))];
    }

    /// <summary>
    /// Ersetzt die Daten durch die Sicherung. Der bisherige Stand bleibt als „vor-wiederherstellung.db“ daneben liegen.
    /// </summary>
    public static MailStore Restore(MailStore current, string backupPath)
    {
        var target = current.DatabasePath;
        var incoming = target + ".neu";
        try
        {
            using (var zip = ZipFile.OpenRead(backupPath))
                (zip.GetEntry(EntryName) ?? throw new InvalidDataException(Texts.Get("Err_BadBackup"))).ExtractToFile(incoming, overwrite: true);
            Check(incoming);
        }
        catch (Exception ex)
        {
            File.Delete(incoming);
            throw ex is InvalidDataException { Message: var m } && m == Texts.Get("Err_NewerData")
                ? ex
                : new InvalidDataException(Texts.Get("Err_BadBackup"), ex);
        }
        current.ReleaseFile();
        var previous = Path.Combine(Path.GetDirectoryName(target)!, "vor-wiederherstellung.db");
        File.Delete(target + "-wal");
        File.Delete(target + "-shm");
        File.Move(target, previous, overwrite: true);
        File.Move(incoming, target);
        var restored = new MailStore(target);
        restored.MarkAsRestored();
        return restored;
    }

    private static void Check(string path)
    {
        using var con = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        con.Open();
        using var cmd = con.CreateCommand();
        cmd.CommandText = "PRAGMA user_version";
        var version = (long)cmd.ExecuteScalar()!;
        if (version > MailStore.SchemaVersion)
            throw new InvalidDataException(Texts.Get("Err_NewerData"));
        cmd.CommandText = "SELECT COUNT(*) FROM messages";
        cmd.ExecuteScalar();
        cmd.CommandText = "PRAGMA quick_check";
        if (version < 1 || (string)cmd.ExecuteScalar()! != "ok")
            throw new InvalidDataException(Texts.Get("Err_BadBackup"));
    }
}
