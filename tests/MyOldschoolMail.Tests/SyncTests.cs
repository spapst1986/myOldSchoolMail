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

    private MailFolderKind Own(string name) => Store.GetOwnFolders().Single(f => f.Name == name).Id;

    [ServerFact]
    public async Task Own_folders_are_shown_and_synced_in_both_directions()
    {
        var a = Store.SaveAccount(Mails.Account(_user));
        await using var other = await OtherDevice.ConnectAsync(_user);
        await other.CreateAsync("Familie");
        await other.CreateAsync("Reisen.Kroatien");
        await other.CreateAsync("Familie.Gesendet");
        await other.DeliverAsync(Mails.Raw("Taufe"), "Familie");
        await other.DeliverAsync(Mails.Raw("Rechnung"));
        await Sync(a);
        // „Reisen“ ist auf dem Server nur eine Zwischenebene ohne E-Mails.
        Assert.Equal(["Familie", "Familie › Gesendet", "Reisen › Kroatien"], Store.GetOwnFolders().Select(f => f.Name));
        Assert.Equal(["Taufe"], Subjects(Own("Familie")));
        Assert.Equal(1, Store.GetOwnFolders()[0].Unread);

        // Am anderen Gerät gelesen und etwas Neues abgelegt.
        await (await other.OpenAsync("Familie")).AddFlagsAsync(0, MessageFlags.Seen, true);
        await Sync(a);
        Assert.True(Store.ListMessages(Own("Familie")).Single().IsRead);
        await other.DeliverAsync(Mails.Raw("Hochzeit"), "Familie");
        await Sync(a);
        Assert.Equal(["Hochzeit", "Taufe"], Subjects(Own("Familie")).Order());

        // Hier verschoben: vom Posteingang in den Ordner, von dort in einen anderen und in den Papierkorb.
        Store.Move(Store.ListMessages(MailFolderKind.Inbox).Single().Id, Own("Reisen › Kroatien"));
        Store.Move(Store.ListMessages(Own("Familie")).Single(m => m.Subject == "Taufe").Id, MailFolderKind.Trash);
        await Sync(a);
        await Sync(a);
        Assert.Equal(["Rechnung"], await other.SubjectsAsync("Reisen.Kroatien"));
        Assert.Equal(["Rechnung"], Subjects(Own("Reisen › Kroatien")));
        Assert.Equal(["Hochzeit"], await other.SubjectsAsync("Familie"));
        Assert.Equal(["Taufe"], await other.SubjectsAsync("Papierkorb"));
        Assert.Empty(await other.SubjectsAsync("INBOX"));
        Assert.Empty(Store.GetPending(a.Id));

        // Am anderen Gerät den ganzen Ordner gelöscht.
        await other.DeleteAsync("Familie");
        await Sync(a);
        Assert.DoesNotContain("Familie", Store.GetOwnFolders().Select(f => f.Name));
    }

    [ServerFact]
    public async Task An_unchanged_folder_is_skipped_until_something_happens_there()
    {
        var a = Store.SaveAccount(Mails.Account(_user));
        await using var other = await OtherDevice.ConnectAsync(_user);
        await other.CreateAsync("Familie");
        await other.DeliverAsync(Mails.Raw("Taufe"), "Familie");
        await Sync(a);
        var state = Store.GetOwnFolders().Single().State;
        Assert.NotEqual("", state);
        // Eine von Hand entfernte Kennung bliebe nur stehen, wenn der Ordner wirklich übersprungen wird.
        Store.EnsureValidity(a.Id, Own("Familie"), 1);
        await Sync(a);
        Assert.Empty(Store.GetUids(a.Id, Own("Familie")));
        await other.DeliverAsync(Mails.Raw("Hochzeit"), "Familie");
        await Sync(a);
        Assert.Equal(2, Store.GetUids(a.Id, Own("Familie")).Count);
        Assert.Equal(["Hochzeit", "Taufe"], Subjects(Own("Familie")).Order());
        Assert.NotEqual(state, Store.GetOwnFolders().Single().State);
    }

    [ServerFact]
    public async Task Drafts_are_on_the_server_and_can_be_continued_on_both_sides()
    {
        using var smtp = new SmtpSink();
        var a = Store.SaveAccount(Mails.Account(_user, smtpPort: smtp.Port));
        var composer = new MailComposer(Store);
        await using var other = await OtherDevice.ConnectAsync(_user);
        var id = composer.SaveDraft(new() { AccountId = a.Id, To = "Eva, halb get", Subject = "eins", Body = "Servus" });
        await Sync(a);
        await Sync(a);
        Assert.Equal(["eins"], await other.SubjectsAsync("Entwürfe"));
        Assert.True((await (await other.OpenAsync("Entwürfe")).FetchAsync(0, 0, MessageSummaryItems.Flags))[0].Flags!.Value.HasFlag(MessageFlags.Draft));
        Assert.Equal(id, Store.ListMessages(MailFolderKind.Drafts).Single().Id);

        // Weitergeschrieben ersetzt den alten Stand, zweimal zwischen zwei Abgleichen ebenso.
        id = composer.SaveDraft(composer.OpenDraft(id) with { Subject = "zwei" });
        var draft = composer.OpenDraft(composer.SaveDraft(composer.OpenDraft(id) with { Subject = "drei" }));
        Assert.Equal("Eva, halb get", draft.To);
        await Sync(a);
        await Sync(a);
        Assert.Equal(["drei"], await other.SubjectsAsync("Entwürfe"));
        Assert.Equal(["drei"], Subjects(MailFolderKind.Drafts));

        // Am anderen Gerät begonnen, hier fertig geschrieben und gesendet.
        await other.DeliverAsync(Mails.Raw("vom Handy", "Text vom Handy"), "Entwürfe");
        await Sync(a);
        var phone = Store.ListMessages(MailFolderKind.Drafts).Single(m => m.Subject == "vom Handy");
        Assert.True(phone.IsRead);
        draft = composer.OpenDraft(phone.Id);
        Assert.Equal(("Hans <hans@test.at>", "Text vom Handy"), (draft.To, draft.Body.Trim()));
        await composer.SendAsync(draft, "geheim");
        await Sync(a);
        Assert.Equal(["drei"], await other.SubjectsAsync("Entwürfe"));
        Assert.Equal(["vom Handy"], await other.SubjectsAsync("Gesendet"));

        // Verworfen: in den Papierkorb und zurückgeholt, dann endgültig gelöscht.
        id = Store.ListMessages(MailFolderKind.Drafts).Single().Id;
        Store.Move(id, MailFolderKind.Trash);
        await Sync(a);
        Assert.Equal(["drei"], await other.SubjectsAsync("Papierkorb"));
        Store.Move(id, MailFolderKind.Drafts);
        await Sync(a);
        Assert.Equal(["drei"], await other.SubjectsAsync("Entwürfe"));
        Store.DeleteForever(id);
        await Sync(a);
        Assert.Empty(await other.SubjectsAsync("Entwürfe"));
        Assert.Empty(Subjects(MailFolderKind.Drafts));
        Assert.Empty(Store.GetPending(a.Id));
    }

    [ServerFact]
    public async Task A_restored_backup_does_not_double_drafts()
    {
        var a = Store.SaveAccount(Mails.Account(_user));
        new MailComposer(Store).SaveDraft(new() { AccountId = a.Id, Subject = "eins" });
        var backup = BackupService.Create(Store, Path.Combine(_t.Folder, "s"), DateTime.Now);
        await Sync(a);
        _t.Store = BackupService.Restore(Store, backup.Path);
        await Sync(a);
        await Sync(a);
        await using var other = await OtherDevice.ConnectAsync(_user);
        Assert.Equal(["eins"], await other.SubjectsAsync("Entwürfe"));
        Assert.Equal(["eins"], Subjects(MailFolderKind.Drafts));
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
