using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Ganss.Xss;
using MimeKit;

namespace MyOldschoolMail.Core;

public sealed record InlineImage(string ContentType, byte[] Data);

/// <param name="IsMisleading">Der sichtbare Text nennt eine andere Internetadresse als das Ziel.</param>
public sealed record MailLink(Uri Target, bool IsMisleading);

/// <summary>
/// Bereitet eine HTML-E-Mail für die Anzeige auf: ohne Skripte, Formulare und nachgeladene Inhalte.
/// Eingebettete Bilder liefert die Anzeige unter <see cref="Origin"/> selbst aus.
/// </summary>
public sealed partial class HtmlView
{
    public const string Origin = "https://mail.invalid/";

    public string Html { get; }
    public IReadOnlyList<InlineImage> Images { get; }

    /// <summary>Ziele der Links; im HTML steht nur <c>Origin + "link/Nummer"</c>, damit jeder Klick über die Rückfrage läuft.</summary>
    public IReadOnlyList<MailLink> Links { get; }

    /// <summary>Die E-Mail möchte Bilder aus dem Internet laden; der Absender erführe dadurch, dass sie gelesen wurde.</summary>
    public bool HasBlockedImages { get; }

    private HtmlView(string html, IReadOnlyList<InlineImage> images, IReadOnlyList<MailLink> links, bool blocked) =>
        (Html, Images, Links, HasBlockedImages) = (html, images, links, blocked);

    public static HtmlView Create(MimeMessage message, bool allowRemoteImages)
    {
        var images = new List<InlineImage>();
        var links = new List<MailLink>();
        var blocked = false;
        var sanitizer = new HtmlSanitizer();
        foreach (var tag in new[] { "form", "input", "button", "select", "textarea", "option" })
            sanitizer.AllowedTags.Remove(tag);
        sanitizer.AllowedTags.Add("style");
        sanitizer.AllowedAttributes.Add("class");
        sanitizer.AllowedSchemes.Add("mailto");
        sanitizer.AllowedSchemes.Add("cid");
        sanitizer.AllowedAttributes.Remove("background");
        sanitizer.PostProcessNode += (_, e) =>
        {
            if (e.Node is not IElement el)
                return;
            if (el.LocalName is "a" or "area")
            {
                el.RemoveAttribute("target");
                if (Uri.TryCreate(el.GetAttribute("href"), UriKind.Absolute, out var target) && target.Scheme is "http" or "https" or "mailto")
                {
                    el.SetAttribute("href", $"{Origin}link/{links.Count}");
                    links.Add(new(target, target.Scheme != "mailto" && IsMisleading(el.TextContent, target)));
                }
                else
                    el.RemoveAttribute("href");
            }
            if (el.LocalName != "img")
                return;
            el.RemoveAttribute("srcset");
            var src = el.GetAttribute("src") ?? "";
            if (src.StartsWith("cid:", StringComparison.OrdinalIgnoreCase))
            {
                var id = Uri.UnescapeDataString(src[4..]);
                var part = message.BodyParts.OfType<MimePart>().FirstOrDefault(p => p.ContentId == id && p.ContentType.IsMimeType("image", "*"));
                if (part == null)
                {
                    el.RemoveAttribute("src");
                    return;
                }
                el.SetAttribute("src", $"{Origin}bild/{images.Count}");
                images.Add(new(part.ContentType.MimeType, MessageText.Content(part)));
            }
            else if (!allowRemoteImages && src.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                blocked = true;
                el.RemoveAttribute("src");
            }
        };
        var body = sanitizer.Sanitize(BodyOnly(message.HtmlBody ?? ""));
        if (!allowRemoteImages && RemoteStyle().IsMatch(body))
            blocked = true;
        var remote = allowRemoteImages ? " https: http:" : "";
        var html = $$"""
            <!DOCTYPE html>
            <html lang="{{Texts.Language}}"><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; img-src {{Origin}}{{remote}}">
            <style>
              html { background: #fff; color: #14171A; }
              body { margin: 0; padding: 16px 20px; font: 18px/1.5 "Segoe UI", Arial, sans-serif; overflow-wrap: anywhere; }
              img { max-width: 100%; height: auto; }
              a { color: #1B6EC2; }
              .mosm-print { display: none; }
              @media print { .mosm-print { display: block; border-bottom: 1px solid #555; margin-bottom: 16px; padding-bottom: 8px; } }
            </style></head><body>
            <div class="mosm-print">{{PrintHeader(message)}}</div>
            {{body}}
            </body></html>
            """;
        return new(html, images, links, blocked);
    }

    private static string PrintHeader(MimeMessage m)
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        return $"<b>{E(MessageText.OneLine(m.Subject))}</b><br>{E(Texts.Get("From"))} {E(m.From.ToString())}<br>" +
               $"{E(Texts.Get("To"))} {E(m.To.ToString())}<br>{E(Texts.Date(m.Date.ToLocalTime(), "f"))}";
    }

    /// <summary>Behält Stilangaben aus dem Kopf, lässt aber Titel und Meta-Angaben weg.</summary>
    private static string BodyOnly(string html)
    {
        var head = HeadPart().Match(html);
        if (!head.Success)
            return html;
        return string.Concat(StylePart().Matches(head.Value).Select(m => m.Value)) + html[(head.Index + head.Length)..];
    }

    /// <summary>
    /// Zeigt der sichtbare Text eines Links eine andere Internetadresse als sein Ziel, ist das ein typisches Zeichen für Betrug.
    /// </summary>
    public static bool IsMisleading(string linkText, Uri target)
    {
        var m = HostInText().Match(linkText.Trim());
        return m.Success && !SameSite(m.Groups[1].Value, target.Host);
    }

    internal static bool SameSite(string a, string b)
    {
        a = Strip(a);
        b = Strip(b);
        return a == b || a.EndsWith("." + b) || b.EndsWith("." + a);
        static string Strip(string h) => h.ToLowerInvariant() is var l && l.StartsWith("www.") ? l[4..] : h.ToLowerInvariant();
    }

    [GeneratedRegex(@"<head\b.*?</head\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex HeadPart();
    [GeneratedRegex(@"<style\b.*?</style\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex StylePart();
    [GeneratedRegex(@"url\(\s*[""']?\s*(https?:)?//", RegexOptions.IgnoreCase)] private static partial Regex RemoteStyle();
    [GeneratedRegex(@"^(?:https?://)?((?:[\p{L}\p{N}-]+\.)+\p{L}{2,})(?:[/?#:]\S*)?$", RegexOptions.IgnoreCase)] private static partial Regex HostInText();
}
