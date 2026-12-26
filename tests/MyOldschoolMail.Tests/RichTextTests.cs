using System.Text.RegularExpressions;
using MimeKit;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

public sealed class RichTextTests
{
    private static readonly Attachment Photo = new("Enkel & Eva.jpg", "image/jpeg", [1, 2, 3]);

    private static readonly RichText Sample = new(
    [
        new([new RichRun("Liebe ", TextFormat.Plain), new RichRun("Eva", new(Bold: true, Color: TextColor.Red)), new RichRun(",  hier  <b> & „Grüße“ ", TextFormat.Plain)]),
        new([]),
        new([new RichRun("  eingerückt", new(Italic: true, Underline: true, Size: TextSize.Huge))]),
        new([new RichRun("Milch", TextFormat.Plain)], IsBullet: true),
        new([], IsBullet: true),
        new([new RichRun("Brot", new(Size: TextSize.Small, Color: TextColor.Green))], IsBullet: true),
        new([new RichRun("Foto: ", TextFormat.Plain), new RichImage(Photo, 320), new RichRun(" schön", new(Size: TextSize.Large, Color: TextColor.Blue))]),
        new([new RichRun("Siehe www.beispiel.at/a?b=1&c=2.", TextFormat.Plain)]),
        new([]),
    ]);

    private static RichText Read(string html) => RichText.FromHtml(html, id => id == "foto" ? Photo : null);

    [Fact]
    public void Html_comes_back_exactly_as_written()
    {
        var html = Sample.ToHtml();
        var back = RichText.FromHtml(html, id => id == Sample.Images.Single().ContentId ? Photo : null);
        Assert.Equal(html, back.ToHtml());
        Assert.Equal(Sample.ToPlain(), back.ToPlain());
        Assert.Contains("""<a href="https://www.beispiel.at/a?b=1&amp;c=2">www.beispiel.at/a?b=1&amp;c=2</a>.""", html);
        Assert.Contains("• Milch\n• \n• Brot\nFoto: [Bild: Enkel & Eva.jpg] schön\n", Sample.ToPlain());
    }

    [Fact]
    public void Formatted_mail_carries_text_and_pictures_and_survives_as_draft()
    {
        using var t = new TempStore();
        var account = t.Store.SaveAccount(Mails.Account("hans"));
        var composer = new MailComposer(t.Store);
        var id = composer.SaveDraft(new() { AccountId = account.Id, Subject = "x", Body = Sample.ToPlain(), Rich = Sample, Attachments = [new("a.pdf", "application/pdf", [9])] });

        var m = t.Store.GetMessage(id)!;
        Assert.Equal(Sample.ToPlain(), m.TextBody!.Replace("\r\n", "\n").TrimEnd('\n') + "\n");
        Assert.Equal(["a.pdf"], MessageText.Attachments(m).Select(MessageText.AttachmentName));
        // Unsere eigene Anzeige zeigt das Bild sofort und behält die Formate.
        var view = HtmlView.Create(m, false);
        Assert.Equal([1, 2, 3], view.Images.Single().Data);
        Assert.False(view.HasBlockedImages);
        Assert.Matches("font-size: ?180%", view.Html);
        Assert.False(view.Links.Single().IsMisleading);

        var draft = composer.OpenDraft(id);
        Assert.Equal(Sample.ToHtml(), draft.Rich!.ToHtml());
        Assert.Equal("a.pdf", draft.Attachments.Single().Name);
        Assert.Equal(4, draft.Size);
    }

    [Fact]
    public void Text_without_formats_stays_a_plain_mail()
    {
        using var t = new TempStore();
        var account = t.Store.SaveAccount(Mails.Account("hans"));
        var composer = new MailComposer(t.Store);
        var text = RichText.FromPlain("Hallo\n\n  Eva");
        Assert.True(text.IsPlain);
        Assert.Equal("Hallo\n\n  Eva", text.ToPlain());
        var id = composer.SaveDraft(new() { AccountId = account.Id, Body = text.ToPlain() });
        Assert.Null(t.Store.GetMessage(id)!.HtmlBody);
        Assert.Null(composer.OpenDraft(id).Rich);
    }

    [Fact]
    public void Foreign_html_is_simplified_without_losing_text()
    {
        var text = Read("""
            <html><head><title>weg</title><style>p { color: red }</style></head><body>
              <h1>Titel</h1>
              <p>Eins <b>zwei</b>
                 drei<br>vier</p><script>weg()</script>
              <ol><li>a</li><li>b</li></ol>
              <table><tr><td>links</td><td>rechts</td></tr></table>
              <p style="color:#ffffff; font-size:10pt"><a href="https://beispiel.at">hier</a> <img src="cid:foto"><img src="https://spion.example/x.gif"></p>
            </body></html>
            """);
        Assert.Equal("Titel\n\nEins zwei drei\nvier\n\n1. a\n2. b\nlinks rechts\nhier (https://beispiel.at) [Bild: Enkel & Eva.jpg]", text.ToPlain().TrimEnd());
        Assert.Equal(new TextFormat(Bold: true, Size: TextSize.Huge), ((RichRun)text.Lines[0].Parts[0]).Format);
        Assert.All(text.Lines.SelectMany(l => l.Parts).OfType<RichRun>(), r => Assert.Equal(TextColor.Ink, r.Format.Color));
    }

    [Fact]
    public void Picture_in_a_foreign_draft_that_is_not_shown_stays_an_attachment()
    {
        using var t = new TempStore();
        var account = t.Store.SaveAccount(Mails.Account("hans"));
        var b = new BodyBuilder { HtmlBody = "<p>Hallo</p>" };
        b.LinkedResources.Add("lose.png", new byte[] { 7 }, new ContentType("image", "png")).ContentId = "lose";
        var id = t.Store.AddMessage(account.Id, MailFolderKind.Drafts, null, Mails.Bytes(new MimeMessage { Body = b.ToMessageBody() }), true);
        Assert.Equal("lose.png", new MailComposer(t.Store).OpenDraft(id).Attachments.Single().Name);
    }

    [Theory]
    [InlineData("FFD8 FFE0 0004 0000 FFE1 0022 457869660000 49492A0008000000 0100 1201 0300 01000000 06000000 00000000 FFDA", 6)]
    [InlineData("FFD8 FFE1 0022 457869660000 4D4D002A00000008 0001 0112 0003 00000001 00080000 00000000 FFDA", 8)]
    [InlineData("FFD8 FFE1 0022 457869660000 4D4D002A00000008 0001 0112 0003 00000001 00630000 00000000 FFDA", 1)]
    [InlineData("FFD8 FFE1 0010 457869660000 4D4D002AFFFFFFFF", 1)]
    [InlineData("FFD8 FFE1 FFFF 4578", 1)]
    [InlineData("89504E470D0A1A0A", 1)]
    [InlineData("", 1)]
    public void Rotation_of_a_phone_photo_is_read(string hex, int expected) =>
        Assert.Equal(expected, JpegOrientation.Read(Convert.FromHexString(hex.Replace(" ", ""))));

    [Fact]
    public void Colors_are_those_of_the_theme()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(d.FullName, "MyOldschoolMail.slnx")))
            d = d.Parent!;
        var theme = File.ReadAllText(Path.Combine(d.FullName, "src/MyOldschoolMail.App/Theme.xaml"));
        foreach (var color in Enum.GetValues<TextColor>())
            Assert.Equal(RichText.Hex(color), Regex.Match(theme, $"x:Key=\"{color}\" Color=\"(#\\w+)\"").Groups[1].Value);
    }
}
