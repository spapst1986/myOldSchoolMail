using MimeKit;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

public sealed class SenderTests
{
    private static readonly Contact[] Contacts = [new(1, "Maria Huber", "maria@beispiel.at"), new(2, "Franz", "franz@beispiel.at")];

    private static SenderWarning? Check(string name, string address, SenderRule? rule = null, params string[] results)
    {
        var m = new MimeMessage();
        m.From.Add(new MailboxAddress(name, address));
        foreach (var r in results)
            m.Headers.Add("Authentication-Results", r);
        // Einmal hin und zurück, damit die Kopfzeilen wie bei einer echten E-Mail kodiert sind.
        return SenderCheck.Check(Mails.Parse(Mails.Bytes(m)), Contacts, ["hans@test.at"], rule);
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
