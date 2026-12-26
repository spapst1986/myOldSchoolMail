using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using MimeKit;

namespace MyOldschoolMail.Core;

/// <summary>Liest aus einer E-Mail heraus, was in Listen, Antworten und in der Textansicht gebraucht wird.</summary>
public static partial class MessageText
{
    public static string OneLine(string? s) => Whitespace().Replace(s ?? "", " ").Trim();

    public static string Preview(string text)
    {
        var line = OneLine(text.Length > 1000 ? text[..1000] : text);
        return line.Length > 160 ? line[..160] : line;
    }

    public static string Names(IEnumerable<InternetAddress> addresses) => string.Join(", ", addresses.Select(a =>
        !string.IsNullOrWhiteSpace(a.Name) ? OneLine(a.Name) : (a as MailboxAddress)?.Address ?? ""));

    public static string PlainText(MimeMessage m)
    {
        if (m.TextBody is { } text && !string.IsNullOrWhiteSpace(text))
            return text.Replace("\r\n", "\n").TrimEnd();
        return m.HtmlBody is { } html ? HtmlToText(html) : "";
    }

    public static string HtmlToText(string html)
    {
        html = Invisible().Replace(html, " ");
        html = Whitespace().Replace(html, " ");
        html = ListItem().Replace(html, "\n• ");
        html = LineEnd().Replace(html, "\n");
        html = Paragraph().Replace(html, "\n\n");
        var text = WebUtility.HtmlDecode(Tag().Replace(html, "")).Replace('\u00A0', ' ');
        text = string.Join('\n', text.Split('\n').Select(l => l.Trim()));
        return ManyBreaks().Replace(text, "\n\n").Trim();
    }

    /// <summary>Internet- und E-Mail-Adressen im Text, ohne das Satzzeichen dahinter.</summary>
    public static IEnumerable<(int Index, string Shown, Uri Target)> Links(string text)
    {
        foreach (Match m in LinkInText().Matches(text))
        {
            var shown = m.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', '"', '\'');
            var target = shown.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + shown
                : shown.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? shown : "mailto:" + shown;
            if (Uri.TryCreate(target, UriKind.Absolute, out var uri))
                yield return (m.Index, shown, uri);
        }
    }

    /// <summary>Echte Anhänge, ohne die im Text eingebetteten Bilder.</summary>
    public static IEnumerable<MimeEntity> Attachments(MimeMessage m)
    {
        var html = m.HtmlBody;
        foreach (var part in m.BodyParts)
        {
            if (part is TextPart text && !text.IsAttachment && string.IsNullOrEmpty(text.FileName))
                continue;
            if (part.ContentId is { Length: > 0 } cid && html != null && html.Contains("cid:" + cid, StringComparison.OrdinalIgnoreCase))
                continue;
            if (part is MimePart or MessagePart)
                yield return part;
        }
    }

    public static string AttachmentName(MimeEntity e)
    {
        var name = e switch
        {
            MimePart p => p.FileName,
            MessagePart mp => (mp.Message?.Subject ?? Texts.Get("Attachment")) + ".eml",
            _ => null,
        };
        return SafeFileName(name ?? Texts.Get("Attachment") + Extension(e));
    }

    private static string Extension(MimeEntity e) =>
        MimeTypes.TryGetExtension(e.ContentType.MimeType, out var ext) ? ext : "";

    public static string SafeFileName(string name)
    {
        // Der Name kommt vom Absender: keine Ordner, keine unsichtbaren oder von rechts nach links laufenden Zeichen.
        var sb = new StringBuilder();
        foreach (var c in name)
            if (!char.IsControl(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format)
                sb.Append("<>:\"/\\|?*".Contains(c) ? '_' : c);
        var safe = sb.ToString().Trim().TrimEnd('.', ' ');
        if (safe.Length > 120)
        {
            var ext = Path.GetExtension(safe);
            safe = safe[..(120 - Math.Min(ext.Length, 20))] + (ext.Length <= 20 ? ext : "");
        }
        return safe.Trim('.', ' ') == "" ? Texts.Get("Attachment") : safe;
    }

    public static byte[] Content(MimeEntity e)
    {
        var ms = new MemoryStream();
        if (e is MimePart { Content: { } content })
            content.DecodeTo(ms);
        else if (e is MessagePart { Message: { } message })
            message.WriteTo(ms);
        return ms.ToArray();
    }

    private static readonly HashSet<string> Dangerous = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".scr", ".pif", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta",
        ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle", ".appinstaller", ".msp", ".mst", ".jar", ".lnk", ".url", ".reg", ".cpl", ".dll",
        ".sys", ".inf", ".iso", ".img", ".vhd", ".vhdx", ".chm", ".application", ".gadget", ".scf", ".library-ms", ".search-ms",
        ".settingcontent-ms", ".msc", ".xll", ".docm", ".xlsm", ".pptm", ".dotm", ".xlam", ".xltm", ".ppam", ".one", ".rdp", ".theme", ".website",
        ".html", ".htm", ".shtml", ".xhtml", ".mht", ".mhtml", ".svg",
    };

    /// <summary>Dateiarten, über die Schadprogramme und gefälschte Anmeldeseiten verschickt werden. Sie lassen sich nicht öffnen.</summary>
    public static bool IsDangerous(string fileName) => Dangerous.Contains(Path.GetExtension(fileName));

    [GeneratedRegex(@"\b(https?://|www\.)[^\s<>""]+|\b[\w.+-]+@[\w-]+(\.[\w-]+)+", RegexOptions.IgnoreCase)] private static partial Regex LinkInText();
    [GeneratedRegex(@"\s+")] private static partial Regex Whitespace();
    [GeneratedRegex(@"<(script|style|head|title)\b.*?</\1\s*>|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Invisible();
    [GeneratedRegex(@"<li\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex ListItem();
    [GeneratedRegex(@"<br\b[^>]*>|</(div|tr|h[1-6])\s*>", RegexOptions.IgnoreCase)] private static partial Regex LineEnd();
    [GeneratedRegex(@"</(p|table|ul|ol|blockquote)\s*>", RegexOptions.IgnoreCase)] private static partial Regex Paragraph();
    [GeneratedRegex(@"<[^>]*>")] private static partial Regex Tag();
    [GeneratedRegex(@"\n{3,}")] private static partial Regex ManyBreaks();
}
