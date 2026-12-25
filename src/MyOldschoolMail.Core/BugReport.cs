using System.Text.RegularExpressions;

namespace MyOldschoolMail.Core;

/// <summary>
/// Bereitet eine Fehlermeldung als vorausgefülltes GitHub-Formular vor. Abgeschickt wird sie erst vom Benutzer im Browser,
/// deshalb braucht das Programm keinen Zugang zu GitHub. Meldungen dort sind öffentlich.
/// </summary>
public static partial class BugReport
{
    public const string Repository = "https://github.com/spapst1986/myoldschoolmail";

    /// <summary>GitHub lehnt zu lange Adressen ab.</summary>
    private const int MaxUrl = 6000;

    public static Uri Url(string description, string details, bool hasScreenshot)
    {
        description = description.Trim();
        var title = MessageText.OneLine(description.Split('\n')[0]);
        if (title.Length > 80)
            title = title[..80] + " …";
        while (true)
        {
            var body = description + "\n\n" + (hasScreenshot ? Texts.Get("Report_PasteHere") + "\n\n" : "") + "```\n" + details + "\n```\n";
            var url = $"{Repository}/issues/new?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}";
            if (url.Length <= MaxUrl)
                return new Uri(url);
            // Erst die technischen Angaben kürzen, die eigenen Worte zuletzt.
            if (details.Length > 200)
                details = Shorten(details);
            else
                description = Shorten(description);
        }
    }

    private static string Shorten(string s)
    {
        var length = s.Length * 3 / 4;
        // Ein Emoji besteht aus zwei Zeichen und darf nicht zerteilt werden.
        return s[..(char.IsHighSurrogate(s[length - 1]) ? length - 1 : length)];
    }

    /// <summary>Entfernt E-Mail-Adressen und den Namen des Windows-Benutzers.</summary>
    public static string Redact(string text)
    {
        text = Address().Replace(text, "***@***");
        return UserFolder().Replace(text, "$1***");
    }

    /// <summary>Der letzte Eintrag aus dem Fehlerprotokoll, ohne persönliche Angaben.</summary>
    public static string? LastError(string logPath)
    {
        if (!File.Exists(logPath))
            return null;
        var last = File.ReadAllText(logPath).Split("\n\n", StringSplitOptions.RemoveEmptyEntries).LastOrDefault(e => e.Trim() != "")?.Trim();
        return last == null ? null : Redact(last.Length > 1500 ? last[..1500] : last);
    }

    [GeneratedRegex(@"[^\s<>""'(),;:]+@[^\s<>""'(),;:]+")] private static partial Regex Address();
    [GeneratedRegex(@"(\\Users\\)[^\\\r\n]+", RegexOptions.IgnoreCase)] private static partial Regex UserFolder();
}
