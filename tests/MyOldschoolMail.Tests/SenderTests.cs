using MimeKit;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

public sealed class SenderTests
{
    private static readonly Contact[] Contacts = [new(1, "Maria Huber", "maria@beispiel.at"), new(2, "Franz", "franz@beispiel.at")];

    private static readonly SafeDomain Volksbank = new("volksbank.at", "Volksbank", true);
    private const string Gmail = "imap.gmail.com";

    private static SenderNote? Check(string name, string address, SenderRule? rule = null, params string[] results) => Check([], "", name, address, rule, results);

    private static SenderNote? Check(SafeDomain[] safe, string server, string name, string address, SenderRule? rule = null, params string[] results)
    {
        var m = new MimeMessage();
        m.From.Add(new MailboxAddress(name, address));
        foreach (var r in results)
            m.Headers.Add("Authentication-Results", r);
        // Einmal hin und zurück, damit die Kopfzeilen wie bei einer echten E-Mail kodiert sind.
        return SenderCheck.Check(Mails.Parse(Mails.Bytes(m)), Contacts, ["hans@test.at"], rule, safe, server);
    }

    [Theory]
    [InlineData("Erste Bank", "service@kunden-info.xyz")]
    [InlineData("Sparkasse", "info@sparkasse.at.kunden-info.xyz")]
    [InlineData("Ihre Raiffeisenbank", "noreply@elba-login.com")]
    [InlineData("PayPal Kundenservice", "service@paypal-hilfe.com")]
    [InlineData("PayPa1", "service@beispiel.com")]
    [InlineData("Р\u0430yРal", "service@beispiel.com")]
    [InlineData("Pay\u200bPal", "service@beispiel.com")]
    [InlineData("Österreichische Post", "paket@zustellung.info")]
    [InlineData("DHL Paket", "info@dhl-zoll.net")]
    [InlineData("FinanzOnline", "bmf@gv-at.com")]
    [InlineData("ID Austria", "info@idaustria.info")]
    [InlineData("", "service@paypal-sicherheit.com")]
    [InlineData("Service", "service@paypaI.com")]
    [InlineData("Service", "info@arnazon.com")]
    [InlineData("Service", "info@xn--pypal-4ve.com")]
    [InlineData("Volksbank Kundendienst", "volksbank@gmail.com")]
    [InlineData("Hausbank", "hausbank2026@gmx.at")]
    [InlineData("Polizei Wien", "polizei.wien@outlook.com")]
    [InlineData("chef@firma.at", "x7@beispiel.com")]
    [InlineData("Maria Huber", "maria.huber77@gmail.com")]
    public void False_senders_are_recognised(string name, string address) => Assert.True(Check(name, address)?.CanTrust);

    [Theory]
    [InlineData("Erste Bank", "service@erstebank.at")]
    [InlineData("Sparkasse", "info@news.sparkasse.at")]
    [InlineData("PayPal", "service@paypal.at")]
    [InlineData("Amazon.de", "bestellung@amazon.de")]
    [InlineData("FinanzOnline", "noreply@bmf.gv.at")]
    [InlineData("Österreichische Post", "noreply@post.at")]
    [InlineData("Maria Huber", "maria@beispiel.at")]
    [InlineData("maria@beispiel.at", "maria@beispiel.at")]
    [InlineData("Franz", "franz.gruber@gmail.com")]
    [InlineData("Ing. Hans Berger", "berger@gmx.at")]
    [InlineData("Post und Partner", "office@kanzlei.at")]
    [InlineData("Peter Frank", "peter@gmail.com")]
    [InlineData("GMX Kundenservice", "service@gmx.net")]
    [InlineData("Groups Reisen", "info@groups-reisen.at")]
    [InlineData("", "")]
    public void Honest_senders_are_left_alone(string name, string address) => Assert.Null(Check(name, address));

    [Fact]
    public void Trusting_an_address_silences_doubts_about_the_address_only()
    {
        Assert.Null(Check("Sparkasse", "info@sparkasse-musterstadt.de", SenderRule.Trusted));
        var forged = Check("Sparkasse", "info@sparkasse-musterstadt.de", SenderRule.Trusted, "mx.gmx.net; dmarc=fail header.from=sparkasse-musterstadt.de");
        Assert.False(forged!.CanTrust);
    }

    [Fact]
    public void Only_the_result_of_the_own_provider_counts()
    {
        Assert.NotNull(Check("Erste Bank", "service@erstebank.at", null, "mx.google.com; spf=fail smtp.mailfrom=x.com; dmarc=fail (p=REJECT) header.from=erstebank.at"));
        Assert.NotNull(Check("Hans", "hans@test.at", null, "mx.google.com; dmarc=fail header.from=test.at"));
        Assert.NotNull(Check("Eva", "eva@beispiel.at", null, "spf=fail (sender IP is 1.2.3.4) smtp.mailfrom=x.com; dkim=none (message not signed) header.d=none;dmarc=fail action=none header.from=beispiel.at;compauth=fail reason=001"));
        Assert.Null(Check("Eva", "eva@beispiel.at", null, "mx.google.com; dkim=pass header.i=@beispiel.at; dmarc=pass header.from=beispiel.at", "boese.example; dmarc=fail"));
        Assert.NotNull(Check("Eva", "eva@beispiel.at", null, "mx.google.com; dmarc=fail header.from=beispiel.at", "boese.example; dmarc=pass"));
    }

    [Theory]
    // Eigene Bank
    [InlineData("Volksbank", "info@volksbank.at", SenderLevel.Unchecked)]
    [InlineData("Volksbank", "info@news.volksbank.at", SenderLevel.Unchecked)]
    [InlineData("Volksbank Wien", "info@volksbankwien.at", SenderLevel.Unchecked)]
    [InlineData("Volksbank", "service@kunden-info.xyz", SenderLevel.False)]
    [InlineData("Service", "info@volksbank.at.kunden.xyz", SenderLevel.False)]
    [InlineData("Service", "info@meine-volksbank.at", SenderLevel.False)]
    // Andere Banken
    [InlineData("Erste Bank", "info@konto-pruefung.com", SenderLevel.False)]
    [InlineData("Erste Bank", "info@erstebank.at", SenderLevel.OtherBank)]
    [InlineData("Hypo Tirol", "info@hypotirol.com", SenderLevel.OtherBank)]
    // Keine Banken im Sinn dieser Liste
    [InlineData("PayPal", "service@paypal.at", null)]
    [InlineData("Maria Huber", "maria@beispiel.at", null)]
    public void Only_the_own_bank_is_expected(string name, string address, SenderLevel? level)
    {
        var note = Check([Volksbank], "", name, address);
        Assert.Equal(level, note?.Level);
        Assert.NotEqual(true, note?.CanTrust);
    }

    [Fact]
    public void Own_banks_the_program_does_not_know_are_protected_too()
    {
        SafeDomain[] own = [new("sparkasse-musterstadt.de", "Sparkasse Musterstadt", true), new("dorfbank.example", "Dorfbank", true), new("hypo.at", "Hypo", true)];
        Assert.Equal(SenderLevel.Unchecked, Check(own, "", "Sparkasse", "info@sparkasse-musterstadt.de")!.Level);
        Assert.Contains("Ihrer Bank", Check(own, "", "Sparkasse", "info@boese.example")!.Text);
        Assert.Contains("Ihrer Bank", Check(own, "", "Dorfbank", "info@boese.example")!.Text);
        Assert.Contains("Ihrer Bank", Check(own, "", "", "info@dorfbank-login.example")!.Text);
        Assert.Null(Check(own, "", "Sparkasse", "info@sparkasse.at"));
        Assert.Equal(SenderLevel.OtherBank, Check(own, "", "Hypo Tirol", "info@hypotirol.com")!.Level);
    }

    [Fact]
    public void Safe_senders_that_are_no_bank_only_silence_doubts_about_the_address()
    {
        SafeDomain[] safe = [new("verein.example", "Verein", false)];
        Assert.NotNull(Check("Sparkasse Sportverein", "info@verein.example"));
        Assert.Null(Check(safe, "", "Sparkasse Sportverein", "info@verein.example"));
        Assert.Equal(SenderLevel.False, Check(safe, "", "Verein", "info@verein.example", null, "mx.google.com; dmarc=fail header.from=verein.example")!.Level);
        // Ohne eigene Bank bleibt alles wie bisher.
        Assert.Null(Check(safe, "", "Erste Bank", "info@erstebank.at"));
        Assert.True(Check(safe, "", "Erste Bank", "info@boese.example")!.CanTrust);
    }

    [Theory]
    [InlineData(Gmail, "mx.google.com; dkim=pass header.i=@volksbank.at; dmarc=pass (p=REJECT sp=REJECT dis=NONE) header.from=volksbank.at", SenderLevel.Confirmed)]
    [InlineData("imap.mail.yahoo.com", "atlas321.free.mail.ne1.yahoo.com; dkim=pass header.i=@volksbank.at; dmarc=pass(p=REJECT) header.from=volksbank.at", SenderLevel.Confirmed)]
    [InlineData("outlook.office365.com", "spf=pass (sender IP is 1.2.3.4) smtp.mailfrom=volksbank.at; dkim=pass (signature was verified) header.d=volksbank.at;dmarc=pass action=none header.from=volksbank.at;compauth=pass reason=100", SenderLevel.Confirmed)]
    [InlineData(Gmail, "mx.google.com; dmarc=fail header.from=volksbank.at", SenderLevel.False)]
    [InlineData(Gmail, "mx.google.com; dmarc=none header.from=volksbank.at", SenderLevel.Unchecked)]
    [InlineData(Gmail, "mx.google.com; spf=pass smtp.mailfrom=boese.example", SenderLevel.Unchecked)]
    [InlineData(Gmail, "mx.google.com; dmarc=pass header.from=boese.example", SenderLevel.Unchecked)]
    // Vom Absender erfunden: Der Anbieter ist ein anderer oder schreibt selbst keine solche Zeile.
    [InlineData(Gmail, "boese.example; dmarc=pass header.from=volksbank.at", SenderLevel.Unchecked)]
    [InlineData(Gmail, "dmarc=pass header.from=volksbank.at", SenderLevel.Unchecked)]
    [InlineData("imap.gmx.net", "gmx.net; dmarc=pass header.from=volksbank.at", SenderLevel.Unchecked)]
    [InlineData("mail.beispiel.at", "mx.google.com; dmarc=pass header.from=volksbank.at", SenderLevel.Unchecked)]
    public void Green_needs_the_confirmation_of_the_own_provider(string server, string result, SenderLevel level) =>
        Assert.Equal(level, Check([Volksbank], server, "Volksbank", "info@volksbank.at", null, result)!.Level);

    [Fact]
    public void A_forged_confirmation_further_down_does_not_count()
    {
        Assert.Equal(SenderLevel.Unchecked, Check([Volksbank], Gmail, "Volksbank", "info@volksbank.at", null,
            "mx.google.com; spf=none", "mx.google.com; dmarc=pass header.from=volksbank.at")!.Level);
        // Gmail nennt bei Unterdomains die Hauptdomain.
        Assert.Equal(SenderLevel.Confirmed, Check([Volksbank], Gmail, "Volksbank", "info@news.volksbank.at", null, "mx.google.com; dmarc=pass header.from=volksbank.at")!.Level);
    }

    [Fact]
    public void Known_addresses_of_other_banks_stay_quiet() =>
        Assert.Null(Check([Volksbank], "", "Erste Bank", "info@erstebank.at", SenderRule.Trusted));

    [Theory]
    [InlineData("*@volksbank.at", "volksbank.at")]
    [InlineData(" @Volksbank.AT ", "volksbank.at")]
    [InlineData("volksbank.at", "volksbank.at")]
    [InlineData("info@volksbank.at", "volksbank.at")]
    [InlineData("https://www.volksbank.at/privat", "volksbank.at")]
    [InlineData("*.volksbank.at", "volksbank.at")]
    [InlineData("bücher.example", "xn--bcher-kva.example")]
    [InlineData("bmf.gv.at", "bmf.gv.at")]
    public void Domains_may_be_typed_in_many_ways(string input, string domain)
    {
        Assert.Equal(DomainProblem.None, SafeDomain.Parse(input, out var parsed));
        Assert.Equal(domain, parsed);
    }

    [Theory]
    [InlineData("*@gmail.com", DomainProblem.FreeMail)]
    [InlineData("gmx.at", DomainProblem.FreeMail)]
    [InlineData("chello.at", DomainProblem.FreeMail)]
    [InlineData("at", DomainProblem.TooWide)]
    [InlineData("*.at", DomainProblem.TooWide)]
    [InlineData("co.at", DomainProblem.TooWide)]
    [InlineData("gv.at", DomainProblem.TooWide)]
    [InlineData("", DomainProblem.Invalid)]
    [InlineData("*", DomainProblem.Invalid)]
    [InlineData("meine bank", DomainProblem.Invalid)]
    [InlineData("volksbank.at, sparkasse.at", DomainProblem.Invalid)]
    public void Too_wide_or_wrong_domains_are_refused(string input, DomainProblem problem) => Assert.Equal(problem, SafeDomain.Parse(input, out _));

    [Fact]
    public void Known_banks_can_be_picked_and_imitations_are_noticed()
    {
        Assert.Contains(Volksbank, SenderCheck.KnownBanks);
        Assert.DoesNotContain(SenderCheck.KnownBanks, b => b.Name == "PayPal");
        Assert.All(SenderCheck.KnownBanks, b => Assert.Equal(DomainProblem.None, SafeDomain.Parse(b.Domain, out _)));
        Assert.Equal("Volksbank", SenderCheck.Imitates("volksbank-login.at"));
        Assert.Null(SenderCheck.Imitates("volksbank.at"));
        Assert.Null(SenderCheck.Imitates("verein.example"));
    }

    [Fact]
    public void Safe_domains_survive_a_backup()
    {
        using var t = new TempStore();
        t.Store.SaveSafeDomain(new("verein.example", "Verein", false));
        t.Store.SaveSafeDomain(Volksbank);
        t.Store.SaveSafeDomain(new("verein.example", "Mein Verein", false));
        var backup = BackupService.Create(t.Store, Path.Combine(t.Folder, "Sicherung"), new DateTime(2026, 12, 26));
        t.Store.DeleteSafeDomain("volksbank.at");
        Assert.Single(t.Store.GetSafeDomains());
        t.Store = BackupService.Restore(t.Store, backup.Path);
        Assert.Equal([Volksbank, new("verein.example", "Mein Verein", false)], t.Store.GetSafeDomains());
    }

    [Fact]
    public void Rules_survive_a_backup_and_ignore_upper_case()
    {
        using var t = new TempStore();
        t.Store.SetSenderRule("Werbung@Boese.example", SenderRule.Blocked);
        t.Store.SetSenderRule("bank@beispiel.at", SenderRule.Trusted);
        Assert.Equal(SenderRule.Blocked, t.Store.GetSenderRule("werbung@boese.example"));
        var backup = BackupService.Create(t.Store, Path.Combine(t.Folder, "Sicherung"), new DateTime(2026, 12, 25));
        t.Store.SetSenderRule("WERBUNG@boese.example", null);
        Assert.Empty(t.Store.GetSenders(SenderRule.Blocked));
        t.Store = BackupService.Restore(t.Store, backup.Path);
        Assert.Equal(["Werbung@Boese.example"], t.Store.GetSenders(SenderRule.Blocked));
    }
}
