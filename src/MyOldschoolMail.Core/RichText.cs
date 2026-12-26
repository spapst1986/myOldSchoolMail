using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace MyOldschoolMail.Core;

public enum TextSize { Small, Normal, Large, Huge }

/// <summary>Die Namen sind zugleich die Schlüssel der Farben in Theme.xaml.</summary>
public enum TextColor { Ink, Red, Blue, Green }

public sealed record TextFormat(bool Bold = false, bool Italic = false, bool Underline = false, TextSize Size = TextSize.Normal, TextColor Color = TextColor.Ink)
{
    public static readonly TextFormat Plain = new();
}

public abstract record RichPart;

public sealed record RichRun(string Text, TextFormat Format) : RichPart;

/// <param name="Width">Breite in der E-Mail in Bildpunkten; die Höhe ergibt sich daraus.</param>
public sealed record RichImage(Attachment File, int Width) : RichPart
{
    /// <summary>Aus dem Inhalt berechnet: Dasselbe Bild behält seine Kennung und wird nur einmal mitgeschickt.</summary>
    public string ContentId { get; } = Convert.ToHexString(SHA256.HashData(File.Data)).ToLowerInvariant()[..32] + "@bild";
}

public sealed record RichLine(IReadOnlyList<RichPart> Parts, bool IsBullet = false);

/// <summary>
/// Der Text einer E-Mail mit dem wenigen, was sich beim Schreiben einstellen lässt. Was der Editor nicht anbietet, gibt es hier nicht;
/// fremdes HTML wird beim Lesen darauf vereinfacht.
/// </summary>
public sealed record RichText(IReadOnlyList<RichLine> Lines)
{
    public IEnumerable<RichImage> Images => Lines.SelectMany(l => l.Parts).OfType<RichImage>().DistinctBy(i => i.ContentId);

    /// <summary>Ohne jede Formatierung genügt eine reine Text-E-Mail.</summary>
    public bool IsPlain => Lines.All(l => !l.IsBullet && l.Parts.All(p => p is RichRun r && r.Format == TextFormat.Plain));

    public static RichText FromPlain(string text) =>
        new([.. text.Split('\n').Select(l => new RichLine(l == "" ? [] : [new RichRun(l, TextFormat.Plain)]))]);

    public string ToPlain() => string.Join('\n', Lines.Select(l => (l.IsBullet ? "• " : "") + string.Concat(l.Parts.Select(p => p switch
    {
        RichRun r => r.Text,
        RichImage i => $"[{Texts.Get("Image")}: {i.File.Name}]",
        _ => "",
    }))));

    // ---- HTML schreiben ----

    public static string Hex(TextColor color) => color switch
    {
        TextColor.Red => "#C62828",
        TextColor.Blue => "#1B6EC2",
        TextColor.Green => "#367E3B",
        _ => "#14171A",
    };

    private static int Percent(TextSize size) => size switch { TextSize.Small => 80, TextSize.Large => 135, TextSize.Huge => 180, _ => 100 };

    public string ToHtml()
    {
        var sb = new StringBuilder("<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\"></head><body>\n<div style=\"font-family:'Segoe UI',Arial,sans-serif\">\n");
        var inList = false;
        foreach (var line in Lines)
        {
            if (line.IsBullet != inList)
                sb.Append(line.IsBullet ? "<ul style=\"margin:0;padding-left:28px\">\n" : "</ul>\n");
            inList = line.IsBullet;
            var tag = inList ? "li" : "div";
            sb.Append($"<{tag}>");
            Write(sb, line);
            sb.Append($"</{tag}>\n");
        }
        return sb.Append(inList ? "</ul>\n" : "").Append("</div>\n</body></html>\n").ToString();
    }

    private static void Write(StringBuilder sb, RichLine line)
    {
        if (line.Parts.All(p => p is RichRun { Text: "" }))
        {
            sb.Append("<br>");
            return;
        }
        // HTML fasst Leerzeichen zusammen und lässt sie am Rand der Zeile weg; geschützte bleiben stehen.
        var afterSpace = true;
        for (var i = 0; i < line.Parts.Count; i++)
        {
            if (line.Parts[i] is RichImage image)
            {
                sb.Append($"<img src=\"cid:{image.ContentId}\" width=\"{image.Width}\" alt=\"{WebUtility.HtmlEncode(image.File.Name)}\" style=\"max-width:100%;height:auto\">");
                afterSpace = false;
            }
            if (line.Parts[i] is not RichRun { Text: not "" } run)
                continue;
            var text = run.Text.Replace("\t", "    ").ToCharArray();
            for (var c = 0; c < text.Length; c++)
            {
                var isLast = c == text.Length - 1 && i == line.Parts.Count - 1;
                if (text[c] == ' ' && (afterSpace || isLast))
                    text[c] = '\u00A0';
                afterSpace = text[c] == ' ';
            }
            var style = Style(run.Format);
            sb.Append(style == "" ? "" : $"<span style=\"{style}\">");
            WriteText(sb, new string(text));
            sb.Append(style == "" ? "" : "</span>");
        }
    }

    private static void WriteText(StringBuilder sb, string text)
    {
        var from = 0;
        foreach (var link in MessageText.Links(text))
        {
            sb.Append(Encode(text[from..link.Index]));
            sb.Append($"<a href=\"{WebUtility.HtmlEncode(link.Target.AbsoluteUri)}\">{Encode(link.Shown)}</a>");
            from = link.Index + link.Shown.Length;
        }
        sb.Append(Encode(text[from..]));
        static string Encode(string s) => WebUtility.HtmlEncode(s).Replace("\u00A0", "&nbsp;").Replace("&#160;", "&nbsp;");
    }

    private static string Style(TextFormat f)
    {
        var parts = new List<string>();
        if (f.Bold)
            parts.Add("font-weight:bold");
        if (f.Italic)
            parts.Add("font-style:italic");
        if (f.Underline)
            parts.Add("text-decoration:underline");
        if (f.Size != TextSize.Normal)
            parts.Add($"font-size:{Percent(f.Size)}%");
        if (f.Color != TextColor.Ink)
            parts.Add("color:" + Hex(f.Color));
        return string.Join(';', parts);
    }

    // ---- HTML lesen ----

    /// <param name="image">Liefert das Bild zu einer Kennung (ohne „cid:“) oder null.</param>
    public static RichText FromHtml(string html, Func<string, Attachment?> image)
    {
        var reader = new Reader(image);
        reader.Children(new HtmlParser().ParseDocument(html).Body!, TextFormat.Plain, false);
        reader.EndLine(false);
        return new(reader.Lines);
    }

    public static TextSize SizeOf(double pixels) => pixels <= 13 ? TextSize.Small : pixels <= 19 ? TextSize.Normal : pixels <= 26 ? TextSize.Large : TextSize.Huge;

    private sealed class Reader(Func<string, Attachment?> image)
    {
        private static readonly HashSet<string> Blocks =
        [
            "address", "article", "aside", "blockquote", "center", "dd", "div", "dl", "dt", "fieldset", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6",
            "header", "hr", "li", "main", "ol", "p", "pre", "section", "table", "tr", "ul",
        ];

        private readonly List<RichPart> _parts = [];
        public List<RichLine> Lines { get; } = [];

        public void EndLine(bool bullet, bool evenIfEmpty = false)
        {
            // Leerzeichen am Zeilenende sind im HTML nur Einrückung; gewollte sind geschützt.
            if (_parts is [.., RichRun last] && last.Text.EndsWith(' '))
            {
                _parts.RemoveAt(_parts.Count - 1);
                if (last.Text.TrimEnd(' ') is { Length: > 0 } rest)
                    _parts.Add(last with { Text = rest });
            }
            if (_parts.Count > 0 || evenIfEmpty)
                Lines.Add(new([.. _parts.Select(p => p is RichRun r ? r with { Text = r.Text.Replace('\u00A0', ' ') } : p)], bullet));
            _parts.Clear();
        }

        public void Children(INode node, TextFormat format, bool bullet)
        {
            foreach (var child in node.ChildNodes)
            {
                if (child is IText text)
                    AddText(text.Data, format);
                else if (child is IElement element)
                    Element(element, format, bullet);
            }
        }

        private void AddText(string text, TextFormat format)
        {
            var sb = new StringBuilder();
            var afterSpace = _parts.Count == 0 || _parts[^1] is RichRun r && r.Text.EndsWith(' ');
            foreach (var c in text)
            {
                var isSpace = c is ' ' or '\t' or '\r' or '\n' or '\f';
                if (!isSpace || !afterSpace)
                    sb.Append(isSpace ? ' ' : c);
                afterSpace = isSpace;
            }
            if (sb.Length == 0)
                return;
            if (_parts is [.., RichRun last] && last.Format == format)
                _parts[^1] = last with { Text = last.Text + sb };
            else
                _parts.Add(new RichRun(sb.ToString(), format));
        }

        private void Element(IElement e, TextFormat format, bool bullet)
        {
            switch (e.LocalName)
            {
                case "script" or "style" or "title" or "template" or "noscript":
                    return;
                case "br":
                    EndLine(bullet, evenIfEmpty: true);
                    return;
                case "img":
                    var source = e.GetAttribute("src") ?? "";
                    if (source.StartsWith("cid:", StringComparison.OrdinalIgnoreCase) && image(Uri.UnescapeDataString(source[4..])) is { } file)
                        _parts.Add(new RichImage(file, int.TryParse(e.GetAttribute("width"), CultureInfo.InvariantCulture, out var width) && width > 0 ? width : 0));
                    return;
            }
            var inner = Format(e, format);
            if (!Blocks.Contains(e.LocalName))
            {
                Children(e, inner, bullet);
                if (e.LocalName is "td" or "th")
                    AddText(" ", format);
                // Die Adresse hinter einem Wort ginge sonst verloren.
                if (e.LocalName == "a" && e.GetAttribute("href") is { } href && href.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    && !MessageText.Links(e.TextContent).Any())
                    AddText($" ({href})", format);
                return;
            }
            EndLine(bullet);
            var isBullet = bullet;
            if (e.LocalName == "li")
            {
                isBullet = e.ParentElement?.LocalName != "ol";
                if (!isBullet)
                    AddText($"{e.ParentElement!.Children.Index().First(c => c.Item == e).Index + 1}. ", inner);
            }
            var before = Lines.Count;
            Children(e, inner, isBullet);
            EndLine(isBullet, evenIfEmpty: e.LocalName == "li" && Lines.Count == before);
            if (e.LocalName is "p" or "h1" or "h2" or "h3" && e.NextElementSibling != null)
                EndLine(false, evenIfEmpty: true);
        }

        private static TextFormat Format(IElement e, TextFormat f)
        {
            f = e.LocalName switch
            {
                "b" or "strong" or "th" or "h3" or "h4" => f with { Bold = true },
                "h1" => f with { Bold = true, Size = TextSize.Huge },
                "h2" => f with { Bold = true, Size = TextSize.Large },
                "i" or "em" => f with { Italic = true },
                "u" or "ins" => f with { Underline = true },
                _ => f,
            };
            foreach (var part in (e.GetAttribute("style") ?? "").Split(';'))
            {
                if (part.Split(':', 2, StringSplitOptions.TrimEntries) is not [var name, var value])
                    continue;
                value = value.ToLowerInvariant();
                f = name.ToLowerInvariant() switch
                {
                    "font-weight" => f with { Bold = value.StartsWith("bold") || int.TryParse(value, out var weight) && weight >= 600 },
                    "font-style" => f with { Italic = value == "italic" },
                    "text-decoration" or "text-decoration-line" => f with { Underline = f.Underline || value.Contains("underline") },
                    "font-size" => f with { Size = ParseSize(value) ?? f.Size },
                    // Andere Farben fallen weg: Weiße Schrift gehört meist zu einem dunklen Hintergrund, den es hier nicht gibt.
                    "color" => f with { Color = Enum.GetValues<TextColor>().FirstOrDefault(c => Hex(c).Equals(value, StringComparison.OrdinalIgnoreCase)) },
                    _ => f,
                };
            }
            return f;
        }

        private static TextSize? ParseSize(string value)
        {
            foreach (var (unit, pixels) in new[] { ("%", 0.16), ("px", 1), ("pt", 4 / 3.0), ("rem", 16), ("em", 16) })
                if (value.EndsWith(unit) && double.TryParse(value[..^unit.Length], NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                    return SizeOf(n * pixels);
            return null;
        }
    }
}
