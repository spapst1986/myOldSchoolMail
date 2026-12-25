using MimeKit;
using MimeKit.Utils;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

public sealed class MessageTests
{
    private static MimeMessage Html(string html)
    {
        var m = new MimeMessage { Subject = "Test", Body = new TextPart("html") { Text = html } };
        m.From.Add(new MailboxAddress("Shop", "shop@beispiel.at"));
        return m;
    }

    [Fact]
    public void Html_loses_scripts_forms_frames_and_handlers()
    {
        var v = HtmlView.Create(Html("""
            <html><head><title>x</title><meta http-equiv="refresh" content="0;url=http://boese.example"><style>p{color:red}</style></head>
            <body onload="a()"><script>alert(1)</script><iframe src="http://boese.example"></iframe>
            <form action="http://boese.example"><input name="pin"></form><p onclick="b()">Guten Tag</p><a href="javascript:c()">x</a></body></html>
            """), allowRemoteImages: true);
        foreach (var bad in new[] { "<script", "alert", "<iframe", "<form", "<input", "onclick", "onload", "refresh", "javascript:" })
            Assert.DoesNotContain(bad, v.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Guten Tag", v.Html);
        Assert.Contains("color", v.Html);
        Assert.Empty(v.Links);
    }

    [Fact]
    public void Remote_images_are_blocked_until_allowed()
    {
        var m = Html("<p>Hallo</p><img src=\"https://spion.example/pixel.gif\">");
        var blocked = HtmlView.Create(m, false);
        Assert.True(blocked.HasBlockedImages);
        Assert.DoesNotContain("spion.example", blocked.Html);
        var allowed = HtmlView.Create(m, true);
        Assert.False(allowed.HasBlockedImages);
        Assert.Contains("https://spion.example/pixel.gif", allowed.Html);
    }

    [Fact]
    public void Embedded_images_are_shown_and_not_listed_as_attachment()
    {
        var b = new BodyBuilder();
        var image = b.LinkedResources.Add("bild.png", new byte[] { 1, 2, 3 }, new ContentType("image", "png"));
        image.ContentId = MimeUtils.GenerateMessageId();
        b.HtmlBody = $"<img src=\"cid:{image.ContentId}\">";
        b.Attachments.Add("rechnung.pdf", new byte[] { 4 }, new ContentType("application", "pdf"));
        var m = new MimeMessage { Body = b.ToMessageBody() };
        var v = HtmlView.Create(m, false);
        Assert.False(v.HasBlockedImages);
        Assert.Equal([1, 2, 3], v.Images.Single().Data);
        Assert.Contains(HtmlView.Origin + "bild/0", v.Html);
        Assert.Equal(["rechnung.pdf"], MessageText.Attachments(m).Select(MessageText.AttachmentName));
    }

    [Theory]
    [InlineData("www.sparkasse.at", "https://boese.example/login", true)]
    [InlineData("https://www.sparkasse.at/login", "https://sparkasse.at.boese.example", true)]
    [InlineData("www.sparkasse.at", "https://login.sparkasse.at/x", false)]
    [InlineData("Hier klicken", "https://boese.example", false)]
    public void Links_with_a_false_address_are_noticed(string text, string target, bool misleading)
    {
        var link = HtmlView.Create(Html($"<a href=\"{target}\"><b>{text}</b></a>"), false).Links.Single();
        Assert.Equal(misleading, link.IsMisleading);
        Assert.Equal(new Uri(target), link.Target);
    }

    [Theory]
    [InlineData("rechnung.pdf.exe", true)]
    [InlineData("BRIEF.JS", true)]
    [InlineData("anmeldung.html", true)]
    [InlineData("foto.jpg", false)]
    [InlineData("brief.docx", false)]
    public void Dangerous_files(string name, bool dangerous) => Assert.Equal(dangerous, MessageText.IsDangerous(name));

    [Theory]
    [InlineData("..\\..\\start.bat", ".._.._start.bat")]
    [InlineData("foto\u202Egpj.exe", "fotogpj.exe")]
    [InlineData("brief.exe. ", "brief.exe")]
    [InlineData("a:b.txt", "a_b.txt")]
    public void File_names_from_the_sender_are_made_safe(string name, string safe) => Assert.Equal(safe, MessageText.SafeFileName(name));

    [Fact]
    public void Html_becomes_readable_text() => Assert.Equal("Liebe Grüße\n\nMaria & Franz\n\n• eins\n• zwei",
        MessageText.HtmlToText("<style>x</style><p>Liebe&nbsp;Gr&uuml;&szlig;e</p>\n<div>Maria &amp; Franz</div><ul><li>eins</li><li>zwei</li></ul>"));

    [Fact]
    public void Addresses_can_be_separated_and_named_in_every_usual_way()
    {
        var a = MailComposer.ParseAddresses("Huber, Maria <maria@beispiel.at>; franz@beispiel.at, Eva <eva@beispiel.at>\n", out var bad);
        Assert.Null(bad);
        Assert.Equal(["maria@beispiel.at", "franz@beispiel.at", "eva@beispiel.at"], a.Select(x => x.Address));
        Assert.Equal("Huber, Maria", a[0].Name);
        MailComposer.ParseAddresses("franz@beispiel.at; maria@", out bad);
        Assert.Equal("maria@", bad);
        MailComposer.ParseAddresses("Maria franz@beispiel.at", out bad);
        Assert.NotNull(bad);
    }

    [Fact]
    public void Reply_to_all_leaves_out_myself()
    {
        using var t = new TempStore();
        var account = t.Store.SaveAccount(Mails.Account("hans"));
        var m = Mails.Parse(Mails.Raw("AW: Ausflug", "Wann?\n\nBis bald", "abc@beispiel.at"));
        m.To.Add(new MailboxAddress("Eva", "eva@beispiel.at"));
        m.Cc.Add(new MailboxAddress("", "MARIA@beispiel.at"));
        var id = t.Store.AddMessage(account.Id, MailFolderKind.Inbox, "1", Mails.Bytes(m), true);
        var composer = new MailComposer(t.Store);
        var reply = composer.Reply(id, true);
        Assert.Equal("Maria Huber <maria@beispiel.at>; Eva <eva@beispiel.at>", reply.To);
        Assert.Equal("", reply.Cc);
        Assert.Equal("AW: Ausflug", reply.Subject);
        Assert.Contains("> Wann?\n", reply.Body);
        Assert.Equal("abc@beispiel.at", reply.InReplyTo);
        Assert.Equal("Maria Huber <maria@beispiel.at>", composer.Reply(id, false).To);
    }

    [Theory]
    [InlineData("mailto:eva@beispiel.at", "eva@beispiel.at", "", "", "")]
    [InlineData("MAILTO:eva@beispiel.at,max@beispiel.at?CC=uli@beispiel.at&Subject=Sch%C3%B6ne%20Gr%C3%BC%C3%9Fe&body=Eins%0D%0AZwei%26drei", "eva@beispiel.at; max@beispiel.at", "uli@beispiel.at", "Schöne Grüße", "Eins\nZwei&drei")]
    [InlineData("mailto:?to=eva@beispiel.at&subject=a+b=c", "eva@beispiel.at", "", "a+b=c", "")]
    [InlineData("mailto:Huber%2C%20Eva%20%3Ceva@beispiel.at%3E", "Huber, Eva <eva@beispiel.at>", "", "", "")]
    [InlineData("mailto:eva@beispiel.at?subject=a%0D%0ABcc:%20x@beispiel.at&bcc=x@beispiel.at&attach=C:%5Cgeheim.txt", "eva@beispiel.at", "", "a Bcc: x@beispiel.at", "")]
    [InlineData("mailto:100%@beispiel.at", "100%@beispiel.at", "", "", "")]
    [InlineData("mailto:", "", "", "", "")]
    public void Mailto_link_is_read(string link, string to, string cc, string subject, string body) =>
        Assert.Equal(new MailtoLink(to, cc, subject, body), MailtoLink.Parse(link));

    [Theory]
    [InlineData("https://beispiel.at")]
    [InlineData("--daten")]
    [InlineData(null)]
    public void Other_links_are_ignored(string? link) => Assert.Null(MailtoLink.Parse(link));

    [Fact]
    public void Mailto_text_stands_above_the_signature()
    {
        using var t = new TempStore();
        var account = t.Store.SaveAccount(Mails.Account("hans"));
        var composer = new MailComposer(t.Store) { Signature = "Hans" };
        var draft = composer.New(account.Id, new MailtoLink("eva@beispiel.at", "", "Frage", "Hallo"));
        Assert.Equal(("eva@beispiel.at", "Frage", "Hallo\n\n\nHans"), (draft.To, draft.Subject, draft.Body));
    }

    [Fact]
    public void Signature_is_added_once_above_the_quote()
    {
        using var t = new TempStore();
        var account = t.Store.SaveAccount(Mails.Account("hans"));
        var id = t.Store.AddMessage(account.Id, MailFolderKind.Inbox, "1", Mails.Bytes(Mails.Parse(Mails.Raw("Ausflug", "Wann?"))), true);
        var composer = new MailComposer(t.Store);
        Assert.True(composer.New(account.Id).IsEmpty);
        composer.Signature = "Hans\r\nTel. 1\r\n\r\n";
        Assert.Equal("\n\n\nHans\nTel. 1", composer.New(account.Id).Body);
        Assert.StartsWith("\n\n\nHans\nTel. 1\n\n\n", composer.Reply(id, false).Body);
        Assert.StartsWith("\n\n\nHans\nTel. 1\n\n\n", composer.Forward(id).Body);
        var draft = composer.New(account.Id) with { Subject = "x" };
        Assert.Equal(draft.Body, composer.OpenDraft(composer.SaveDraft(draft)).Body.TrimEnd());
    }

    [Fact]
    public void Draft_comes_back_as_it_was_left()
    {
        using var t = new TempStore();
        var account = t.Store.SaveAccount(Mails.Account("hans"));
        var composer = new MailComposer(t.Store);
        var id = composer.SaveDraft(new() { AccountId = account.Id, To = "mar", Subject = "Grüße", Body = "Erste\nZeile", Attachments = [new("ä.txt", "text/plain", [65])] });
        var d = composer.OpenDraft(id);
        Assert.Equal(("mar", "Grüße", "Erste\nZeile", "ä.txt"), (d.To, d.Subject, d.Body, d.Attachments.Single().Name));
        composer.SaveDraft(d with { Body = "Neu" });
        Assert.Single(t.Store.ListMessages(MailFolderKind.Drafts));
    }

    [Fact]
    public void Autoconfig_takes_only_encrypted_servers()
    {
        const string xml = """
            <clientConfig><emailProvider><incomingServer type="imap"><hostname>offen.example</hostname><port>143</port><socketType>plain</socketType></incomingServer>
            <incomingServer type="imap"><hostname>imap.example</hostname><port>143</port><socketType>STARTTLS</socketType><username>%EMAILLOCALPART%</username></incomingServer>
            <outgoingServer type="smtp"><hostname>smtp.example</hostname><port>465</port><socketType>SSL</socketType></outgoingServer></emailProvider></clientConfig>
            """;
        var s = Providers.ParseAutoconfig(xml)!;
        Assert.Equal(new ServerAddress("imap.example", 143, Encryption.StartTls), s.Imap);
        Assert.Null(s.Pop);
        Assert.Null(Providers.ParseAutoconfig(xml.Replace("SSL", "plain")));
    }

    [Theory]
    [InlineData("x@live.com", true)]
    [InlineData("x@hotmail.de", true)]
    [InlineData("x@gmx.at", false)]
    public void Microsoft_addresses_are_recognised(string address, bool yes) => Assert.Equal(yes, Providers.NeedsMicrosoftSignIn(address));
}
