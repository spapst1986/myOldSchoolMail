using Microsoft.Data.Sqlite;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

public sealed class StoreTests : IDisposable
{
    private readonly TempStore _t = new();
    private MailStore Store => _t.Store;
    private readonly Account _account;

    public StoreTests() => _account = Store.SaveAccount(Mails.Account("hans"));

    public void Dispose() => _t.Dispose();

    private long Add(string subject, string? uid = "7", MailFolderKind folder = MailFolderKind.Inbox, string text = "Hallo") =>
        Store.AddMessage(_account.Id, folder, uid, Mails.Raw(subject, text), false);

    [Fact]
    public void Undo_before_sync_leaves_nothing_to_transfer()
    {
        var id = Add("A");
        Store.Move(id, MailFolderKind.Trash);
        Assert.Single(Store.GetPending(_account.Id));
        Store.Move(id, MailFolderKind.Inbox);
        Assert.Empty(Store.GetPending(_account.Id));
        Assert.Equal("7", Store.GetUids(_account.Id, MailFolderKind.Inbox).Single().Uid);
    }

    [Fact]
    public void Deleting_from_trash_before_sync_deletes_at_the_original_place()
    {
        var id = Add("A");
        Store.Move(id, MailFolderKind.Trash);
        Store.DeleteForever(id);
        var p = Store.GetPending(_account.Id).Single();
        Assert.Equal((PendingKind.Delete, MailFolderKind.Inbox, "7"), (p.Kind, p.Source, p.Uid));
    }

    [Fact]
    public void Search_finds_umlauts_and_all_words_but_no_wildcards()
    {
        Add("Übergabe der Schlüssel", text: "am Freitag");
        Add("Rabatt 100%");
        Assert.Single(Store.ListMessages(MailFolderKind.Inbox, "ÜBERGABE freitag"));
        Assert.Empty(Store.ListMessages(MailFolderKind.Inbox, "übergabe montag"));
        Assert.Single(Store.ListMessages(MailFolderKind.Inbox, "%"));
    }

    [Fact]
    public void Removing_an_account_removes_its_mails()
    {
        Add("A");
        Store.DeleteAccount(_account.Id);
        Assert.Empty(Store.ListMessages(MailFolderKind.Inbox));
    }

    [Fact]
    public void Contacts_keep_the_name_the_user_chose()
    {
        Store.SaveContact(new(0, "Mitzi", "maria@beispiel.at"));
        Store.RememberContact("Maria Huber", "Maria@Beispiel.at");
        Assert.Equal("Mitzi", Store.GetContacts().Single().Name);
    }

    [Fact]
    public void Calendar_sorts_all_day_first()
    {
        var day = new DateOnly(2026, 12, 24);
        Store.SaveEntry(new() { Title = "Arzt", Day = day, Time = new(9, 30) });
        Store.SaveEntry(new() { Title = "Geburtstag", Day = day });
        Store.SaveEntry(new() { Title = "anderer Tag", Day = day.AddDays(1) });
        Assert.Equal(["Geburtstag", "Arzt"], Store.GetEntries(day, day).Select(e => e.Title));
    }

    [Fact]
    public void Backup_restores_everything_and_keeps_the_previous_state()
    {
        var id = Add("Wichtig");
        Store.SaveContact(new(0, "Mitzi", "maria@beispiel.at"));
        var folder = Path.Combine(_t.Folder, "Sicherung");
        var backup = BackupService.Create(Store, folder, new DateTime(2026, 12, 24, 10, 0, 0));
        Store.DeleteForever(id);

        _t.Store = BackupService.Restore(Store, backup.Path);

        Assert.Equal("Wichtig", Store.ListMessages(MailFolderKind.Inbox).Single().Subject);
        Assert.Equal("Hallo", MessageText.PlainText(Store.GetMessage(Store.ListMessages(MailFolderKind.Inbox)[0].Id)!));
        Assert.Single(Store.GetContacts());
        Assert.Empty(Store.GetPending(_account.Id));
        Assert.True(File.Exists(Path.Combine(_t.Folder, "vor-wiederherstellung.db")));
        Assert.Equal([backup.Path], Directory.GetFiles(folder));
    }

    [Fact]
    public void A_backup_from_version_0_1_can_still_be_restored()
    {
        Add("Wichtig");
        // Stand vor der Microsoft-Anmeldung: die Spalte gab es noch nicht.
        using (var con = new SqliteConnection($"Data Source={Store.DatabasePath}"))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "ALTER TABLE accounts DROP COLUMN sign_in; DROP TABLE senders; DROP TABLE sudoku; DROP TABLE schnapsen; DROP TABLE folders; DROP TABLE safe_domains; DROP TABLE mahjong; PRAGMA user_version=1;";
            cmd.ExecuteNonQuery();
        }
        var backup = BackupService.Create(Store, Path.Combine(_t.Folder, "Sicherung"), new DateTime(2026, 12, 24));

        _t.Store = BackupService.Restore(Store, backup.Path);

        var account = Assert.Single(Store.GetAccounts());
        Assert.Equal(_account with { Id = account.Id }, account);
        Assert.Single(Store.ListMessages(MailFolderKind.Inbox));
        Store.SaveAccount(account with { SignIn = SignInKind.Microsoft });
        Assert.Equal(SignInKind.Microsoft, Store.GetAccounts()[0].SignIn);
        Store.SetSenderRule("x@boese.example", SenderRule.Blocked);
        Assert.Single(Store.GetSenders(SenderRule.Blocked));
        Assert.All(Store.GetSudokuStatistics(), s => Assert.Equal(0, s.Solved));
    }

    [Fact]
    public void Data_from_version_0_4_keep_their_blocked_senders()
    {
        Store.SetSenderRule("x@boese.example", SenderRule.Blocked);
        using (var con = new SqliteConnection($"Data Source={Store.DatabasePath}"))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "DROP TABLE sudoku; DROP TABLE schnapsen; DROP TABLE folders; DROP TABLE safe_domains; DROP TABLE mahjong; PRAGMA user_version=3;";
            cmd.ExecuteNonQuery();
        }
        _t.Store = new MailStore(Store.DatabasePath);
        Assert.Single(Store.GetSenders(SenderRule.Blocked));
        Assert.Equal(4, Store.GetSudokuStatistics().Count);
    }

    [Fact]
    public void Drafts_from_version_0_6_are_uploaded_once()
    {
        Add("Angefangen", uid: null, MailFolderKind.Drafts);
        var pop = Store.SaveAccount(Mails.Account("pop", IncomingKind.Pop));
        Store.AddMessage(pop.Id, MailFolderKind.Drafts, null, Mails.Raw("bleibt hier"), true);
        using (var con = new SqliteConnection($"Data Source={Store.DatabasePath}"))
        {
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText = "DROP TABLE folders; DROP TABLE safe_domains; DROP TABLE mahjong; PRAGMA user_version=5;";
            cmd.ExecuteNonQuery();
        }
        _t.Store = new MailStore(Store.DatabasePath);
        _t.Store = new MailStore(Store.DatabasePath);
        Assert.Equal(PendingKind.Append, Assert.Single(Store.GetPending(_account.Id)).Kind);
        Assert.Empty(Store.GetPending(pop.Id));
    }

    [Fact]
    public void A_folder_that_vanished_on_the_server_takes_its_mails_but_not_those_still_on_their_way()
    {
        Store.SetOwnFolders(_account.Id, [("Familie", "Familie"), ("Reisen", "Reisen")]);
        var (family, travel) = (Store.GetOwnFolders()[0].Id, Store.GetOwnFolders()[1].Id);
        Assert.True(family.IsOwn() && travel.IsOwn());
        Add("alt", folder: family);
        Add("Hotel", folder: travel);
        Store.Move(Add("unterwegs", uid: "8"), family);

        Store.SetOwnFolders(_account.Id, [("Reisen", "Reisen"), ("Neu", "Neu")]);

        Assert.Equal(["Neu", "Reisen"], Store.GetOwnFolders().Select(f => f.Name));
        Assert.DoesNotContain(family, Store.GetOwnFolders().Select(f => f.Id));
        Assert.Empty(Store.ListMessages(family));
        Assert.Single(Store.ListMessages(travel));
        // Ohne den Auftrag holt der nächste Abgleich sie wieder in den Posteingang.
        Assert.Empty(Store.GetPending(_account.Id));
    }

    [Fact]
    public void The_server_copy_of_a_sent_mail_is_recognised_without_its_id()
    {
        Add("Gruß", uid: null, MailFolderKind.Sent);
        Assert.False(Store.AdoptSent(_account.Id, "3", "Anderer Betreff", DateTimeOffset.Now));
        Assert.False(Store.AdoptSent(_account.Id, "3", "Gruß", DateTimeOffset.Now.AddHours(1)));
        Assert.True(Store.AdoptSent(_account.Id, "3", "Gruß", DateTimeOffset.Now.AddSeconds(5)));
        Assert.False(Store.AdoptSent(_account.Id, "4", "Gruß", DateTimeOffset.Now));
        Assert.Equal("3", Assert.Single(Store.GetUids(_account.Id, MailFolderKind.Sent)).Uid);
    }

    [Fact]
    public void A_broken_backup_changes_nothing()
    {
        Add("Wichtig");
        var bad = Path.Combine(_t.Folder, "kaputt.zip");
        File.WriteAllText(bad, "kein Zip");
        Assert.Throws<InvalidDataException>(() => BackupService.Restore(Store, bad));
        Assert.Single(Store.ListMessages(MailFolderKind.Inbox));
    }

    [Fact]
    public void Copying_a_file_in_use_takes_everything_and_changes_nothing()
    {
        Add("Eben erst gekommen");
        var target = Path.Combine(_t.Folder, "neu", "mail.db");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        // Hält die Datei wirklich in Verwendung. Sonst schließt ReleaseFile eines gleichzeitig laufenden Tests alle Verbindungen,
        // und SQLite schreibt dabei selbst in die Datei.
        using var inUse = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Store.DatabasePath, Pooling = false }.ToString());
        inUse.Open();
        using var command = inUse.CreateCommand();
        command.CommandText = "SELECT count(*) FROM messages";
        command.ExecuteScalar();
        var before = File.ReadAllBytes(Store.DatabasePath);
        MailStore.CopyFile(Store.DatabasePath, target);
        Assert.Equal(before, File.ReadAllBytes(Store.DatabasePath));
        var copy = new MailStore(target);
        Assert.Equal("Eben erst gekommen", Assert.Single(copy.ListMessages(MailFolderKind.Inbox, "")).Subject);
        copy.ReleaseFile();
    }

    [Fact]
    public void Backups_with_the_old_spelling_are_still_found()
    {
        var folder = Path.Combine(_t.Folder, "Sicherung");
        var created = BackupService.Create(Store, folder, new DateTime(2026, 12, 1)).Path;
        File.Move(created, Path.Combine(folder, Path.GetFileName(created).Replace("myOldSchoolMail", "myOldschoolMail")));
        Assert.Equal(new DateTime(2026, 12, 1), Assert.Single(BackupService.List(folder)).Created);
    }

    [Fact]
    public void Only_own_old_backups_are_cleaned_up()
    {
        var folder = Path.Combine(_t.Folder, "Sicherung");
        Directory.CreateDirectory(folder);
        var foreign = Path.Combine(folder, "myOldschoolMail Fotos.zip");
        File.WriteAllText(foreign, "x");
        for (var i = 0; i < BackupService.KeepCount + 2; i++)
            BackupService.Create(Store, folder, new DateTime(2026, 12, 1 + i));
        Assert.Equal(BackupService.KeepCount, BackupService.List(folder).Count);
        Assert.Equal(new DateTime(2026, 12, BackupService.KeepCount + 2), BackupService.List(folder)[0].Created);
        Assert.True(File.Exists(foreign));
    }
}
