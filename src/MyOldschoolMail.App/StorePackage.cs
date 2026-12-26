using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>
/// Dasselbe Programm läuft auch als Paket aus dem Microsoft Store. Dort kümmert sich Windows um Installation, Updates und
/// die Anmeldung als E-Mail-Programm (store/AppxManifest.xml).
/// </summary>
public static class StorePackage
{
    /// <summary>Unter diesem Namen kennt Windows das Programm; null, wenn es nicht aus dem Store kommt.</summary>
    public static string? AppId { get; } = FindAppId();

    public static bool IsActive => AppId != null;

    /// <summary>
    /// Windows leitet neue Dateien eines Pakets unter AppData in einen eigenen Bereich um und löscht ihn beim Deinstallieren.
    /// Damit die E-Mails wie sonst erhalten bleiben, liegen sie hier direkt im Benutzerordner.
    /// </summary>
    public static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "myOldSchoolMail");

    /// <summary>Übernimmt beim ersten Start die Daten der Version von GitHub. Dort bleibt alles, wie es ist.</summary>
    public static void TakeOver(string oldFolder)
    {
        var (source, target) = (Path.Combine(oldFolder, "mail.db"), Path.Combine(DataFolder, "mail.db"));
        if (File.Exists(target) || !File.Exists(source))
            return;
        Directory.CreateDirectory(DataFolder);
        // Erst die fertige Kopie bekommt den richtigen Namen, sonst gälte nach einem Abbruch eine halbe als die eigene.
        var part = target + ".neu";
        File.Delete(part);
        MailStore.CopyFile(source, part);
        File.Move(part, target);
    }

    private static string? FindAppId()
    {
        var size = 512;
        var text = new StringBuilder(size);
        try
        {
            return GetCurrentApplicationUserModelId(ref size, text) == 0 ? text.ToString() : null;
        }
        catch (EntryPointNotFoundException)
        {
            // Wine, das wir unter Linux zum Ausprobieren verwenden, kennt keine Pakete.
            return null;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentApplicationUserModelId(ref int size, StringBuilder id);
}
