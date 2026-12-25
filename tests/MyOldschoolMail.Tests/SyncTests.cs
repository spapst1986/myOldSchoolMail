using MailKit;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

public sealed class SyncTests : IDisposable
{
    private readonly TempStore _t = new();
    private readonly string _user = "u" + Guid.NewGuid().ToString("N");
    private MailStore Store => _t.Store;

    public void Dispose() => _t.Dispose();

    private Task<int> Sync(Account a) => new MailSync(Store).SyncAsync(a, "geheim");

    private IEnumerable<string> Subjects(MailFolderKind f) => Store.ListMessages(f).Select(m => m.Subject);

    [ServerFact]
    public async Task Imap_both_directions()
    {
        var a = Store.SaveAccount(Mails.Account(_user));
        await using var other = await OtherDevice.ConnectAsync(_user);
        foreach (var s in new[] { "eins", "zwei", "drei" })
            await other.DeliverAsync(Mails.Raw(s));
        Assert.Equal(3, await Sync(a));
        Assert.Equal(0, await Sync(a));
        Assert.Equal(["drei", "eins", "zwei"], Subjects(MailFolderKind.Inbox).Order());

        // Hier gelesen und gelöscht, am Server nachgezogen und nicht doppelt zurückgekommen.
        var rows = Store.ListMessages(MailFolderKind.Inbox).ToDictionary(m => m.Subject);
        Store.SetRead(rows["eins"].Id, true);
        Store.Move(rows["zwei"].Id, MailFolderKind.Trash);
        await Sync(a);
        await Sync(a);
        Assert.Equal(["zwei"], await other.SubjectsAsync("Papierkorb"));
        Assert.Equal(["zwei"], Subjects(MailFolderKind.Trash));
        Assert.Equal(["eins", "drei"], await other.SubjectsAsync("INBOX"));
        var inbox = await other.OpenAsync("INBOX");
        Assert.True((await inbox.FetchAsync(0, 0, MessageSummaryItems.Flags))[0].Flags!.Value.HasFlag(MessageFlags.Seen));

        // Am anderen Gerät gelesen und gelöscht.
        await inbox.AddFlagsAsync(0, MessageFlags.Deleted, true);
        await inbox.AddFlagsAsync(1, MessageFlags.Seen, true);
        await inbox.ExpungeAsync();
        await Sync(a);
        Assert.True(Store.ListMessages(MailFolderKind.Inbox).Single() is { Subject: "drei", IsRead: true });

        // Endgültig löschen.
        Store.DeleteForever(Store.ListMessages(MailFolderKind.Trash).Single().Id);
        await Sync(a);
        Assert.Empty(await other.SubjectsAsync("Papierkorb"));
        Assert.Empty(Store.GetPending(a.Id));
    }

    [ServerFact]
    public async Task Blocked_senders_go_to_spam_here_and_on_the_server()
    {
        var a = Store.SaveAccount(Mails.Account(_user));
        Store.SetSenderRule("werbung@boese.example", SenderRule.Blocked);
        await using var other = await OtherDevice.ConnectAsync(_user);
        await other.DeliverAsync(Mails.Raw("Gewinn", from: "Lotto <Werbung@boese.example>"));
        await other.DeliverAsync(Mails.Raw("Hallo"));
        Assert.Equal(1, await Sync(a));
        Assert.Equal(["Gewinn"], await other.SubjectsAsync("Spam"));
        Assert.Equal(["Hallo"], await other.SubjectsAsync("INBOX"));
        await Sync(a);
        Assert.Equal(["Gewinn"], Subjects(MailFolderKind.Junk));
        Assert.Equal(["Hallo"], Subjects(MailFolderKind.Inbox));

        // Als Spam markiert und wieder zurückgeholt.
        Store.Move(Store.ListMessages(MailFolderKind.Inbox).Single().Id, MailFolderKind.Junk);
        await Sync(a);
        Assert.Equal(["Gewinn", "Hallo"], (await other.SubjectsAsync("Spam")).Order());
        Store.Move(Store.ListMessages(MailFolderKind.Junk).Single(m => m.Subject == "Hallo").Id, MailFolderKind.Inbox);
        await Sync(a);
        Assert.Equal(["Hallo"], await other.SubjectsAsync("INBOX"));
        Assert.Empty(Store.GetPending(a.Id));
    }

    [ServerFact]
    public async Task Blocked_senders_go_to_spam_with_pop()
    {
        var a = Store.SaveAccount(Mails.Account(_user, IncomingKind.Pop));
        Store.SetSenderRule("werbung@boese.example", SenderRule.Blocked);
        await using var other = await OtherDevice.ConnectAsync(_user);
        await other.DeliverAsync(Mails.Raw("Gewinn", from: "Lotto <werbung@boese.example>"));
        await other.DeliverAsync(Mails.Raw("Hallo"));
        Assert.Equal(1, await Sync(a));
        Assert.Equal(0, await Sync(a));
        Assert.Equal(["Gewinn"], Subjects(MailFolderKind.Junk));
        Assert.Equal(["Hallo"], Subjects(MailFolderKind.Inbox));
    }

    [ServerFact]
    public async Task Undo_after_sync_brings_the_mail_back()
    {
        var a = Store.SaveAccount(Mails.Account(_user));
        await using var other = await OtherDevice.ConnectAsync(_user);
        await other.DeliverAsync(Mails.Raw("eins"));
        await Sync(a);
        var id = Store.ListMessages(MailFolderKind.Inbox).Single().Id;
        Store.Move(id, MailFolderKind.Trash);
        await Sync(a);
        Store.Move(id, MailFolderKind.Inbox);
        await Sync(a);
        Assert.Equal(["eins"], await other.SubjectsAsync("INBOX"));
        Assert.Empty(await other.SubjectsAsync("Papierkorb"));
        Assert.Equal(id, Store.ListMessages(MailFolderKind.Inbox).Single().Id);
        Assert.Empty(Subjects(MailFolderKind.Trash));
    }

    [ServerFact]
    public async Task Sent_mail_appears_once_here_and_on_the_server()
    {
        using var smtp = new SmtpSink { DropAfterData = true };
        var a = Store.SaveAccount(Mails.Account(_user, smtpPort: smtp.Port));
        await new MailComposer(Store).SendAsync(new() { AccountId = a.Id, To = "Eva <eva@beispiel.at>", Subject = "Grüße", Body = "Servus\n.\nEnde" }, "geheim");
        await Sync(a);
        await Sync(a);
        Assert.Equal(["Grüße"], Subjects(MailFolderKind.Sent));
        await using var other = await OtherDevice.ConnectAsync(_user);
        Assert.Equal(["Grüße"], await other.SubjectsAsync("Gesendet"));
        Assert.Equal("Eva", Store.GetContacts().Single().Name);
        Assert.Contains("Ende", smtp.Messages.Single());
    }

    [Fact]
    public async Task A_refused_recipient_is_named_and_nothing_counts_as_sent()
    {
        using var smtp = new SmtpSink();
        var a = Store.SaveAccount(Mails.Account(_user, smtpPort: smtp.Port));
        var p = await Assert.ThrowsAsync<MailProblem>(() => new MailComposer(Store).SendAsync(new() { AccountId = a.Id, To = "gibtsnicht@beispiel.at", Subject = "x" }, "geheim"));
        Assert.Equal(ProblemKind.Recipient, p.Kind);
        Assert.Contains("gibtsnicht@beispiel.at", p.Message);
        Assert.Empty(Subjects(MailFolderKind.Sent));
    }

    [ServerFact]
    public async Task Restored_mails_survive_the_next_sync()
    {
        var a = Store.SaveAccount(Mails.Account(_user));
        await using var other = await OtherDevice.ConnectAsync(_user);
        await other.DeliverAsync(Mails.Raw("bleibt"));
        await other.DeliverAsync(Mails.Raw("gelöscht"));
        await Sync(a);
        var backup = BackupService.Create(Store, Path.Combine(_t.Folder, "s"), DateTime.Now);
        Store.DeleteForever(Store.ListMessages(MailFolderKind.Inbox).Single(m => m.Subject == "gelöscht").Id);
        await Sync(a);
        Assert.Equal(["bleibt"], await other.SubjectsAsync("INBOX"));

        _t.Store = BackupService.Restore(Store, backup.Path);
        await Sync(a);
        await Sync(a);
        Assert.Equal(["bleibt", "gelöscht"], Subjects(MailFolderKind.Inbox).Order());
        Assert.Equal(["bleibt"], await other.SubjectsAsync("INBOX"));
    }

    [ServerFact]
    public async Task Pop_fetches_once_and_deletes_only_when_wanted()
    {
        var a = Store.SaveAccount(Mails.Account(_user, IncomingKind.Pop));
        await using (var other = await OtherDevice.ConnectAsync(_user))
        {
            await other.DeliverAsync(Mails.Raw("eins"));
            await other.DeliverAsync(Mails.Raw("zwei"));
        }
        Assert.Equal(2, await Sync(a));
        Assert.Equal(0, await Sync(a));

        // Papierkorb ist bei POP nur lokal; erst endgültiges Löschen wirkt am Server.
        var id = Store.ListMessages(MailFolderKind.Inbox).Single(m => m.Subject == "eins").Id;
        Store.Move(id, MailFolderKind.Trash);
        Assert.Equal(0, await Sync(a));
        Store.DeleteForever(id);
        Assert.Equal(0, await Sync(a));
        await using (var other = await OtherDevice.ConnectAsync(_user))
            Assert.Equal(["zwei"], await other.SubjectsAsync("INBOX"));

        a = Store.SaveAccount(a with { LeaveOnServer = false });
        await Sync(a);
        await using (var other = await OtherDevice.ConnectAsync(_user))
            Assert.Empty(await other.SubjectsAsync("INBOX"));
        Assert.Equal(["zwei"], Subjects(MailFolderKind.Inbox));
    }

    [ServerFact]
    public async Task Wrong_password_is_recognised()
    {
        var p = await Assert.ThrowsAsync<MailProblem>(() => new MailSync(Store).SyncAsync(Store.SaveAccount(Mails.Account(_user)), "falsch"));
        Assert.Equal(ProblemKind.Password, p.Kind);
    }

    [ServerFact]
    public async Task An_untrusted_certificate_is_refused_before_the_password_is_sent()
    {
        foreach (var server in new ServerAddress[] { new("127.0.0.1", 10993, Encryption.Ssl), new("127.0.0.1", 10143, Encryption.StartTls) })
        {
            var p = await Assert.ThrowsAsync<MailProblem>(() => MailSync.TestAsync(Mails.Account(_user) with { Incoming = server }, "geheim"));
            Assert.Equal(ProblemKind.Certificate, p.Kind);
        }
    }

    [Fact]
    public async Task No_server_is_a_connection_problem()
    {
        var a = Mails.Account(_user) with { Incoming = new("127.0.0.1", 1, Encryption.Ssl) };
        var p = await Assert.ThrowsAsync<MailProblem>(() => MailSync.TestAsync(a, "x"));
        Assert.Equal(ProblemKind.NoConnection, p.Kind);
    }
}
