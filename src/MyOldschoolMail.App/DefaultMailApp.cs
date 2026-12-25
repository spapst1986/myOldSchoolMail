using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>
/// Meldet das Programm bei Windows als E-Mail-Programm an, nur für den angemeldeten Benutzer. Zum Standard machen kann es
/// allein der Benutzer in den Windows-Einstellungen, Windows lässt das Programmen nicht zu. In der Version aus dem Microsoft
/// Store steht die Anmeldung im Paket, hier ist dann nichts einzutragen.
/// </summary>
public static class DefaultMailApp
{
    private const string Name = "myOldSchoolMail";
    private const string ProgId = "MyArea.myOldschoolMail.mailto";
    private const string ClassKey = @"Software\Classes\" + ProgId;
    private const string AppKey = @"Software\MyArea.at\myOldschoolMail";
    private const string ListKey = @"Software\RegisteredApplications";

    /// <summary>Windows 11 öffnet gleich die Seite dieses Programms, Windows 10 nur die Übersicht.</summary>
    public static bool HasOwnPage => Environment.OSVersion.Version.Build >= 22000;

    public static bool IsDefault
    {
        get
        {
            var size = 260;
            var text = new StringBuilder(size);
            // Pakete bekommen von Windows eine eigene ProgId, erkennbar sind sie an der App-Kennung.
            return AssocQueryString(AssocIsProtocol, StorePackage.IsActive ? AssocAppId : AssocProgId, "mailto", null, text, ref size) == 0
                && text.ToString() == (StorePackage.AppId ?? ProgId);
        }
    }

    public static void Register()
    {
        if (StorePackage.IsActive)
            return;
        var exe = Environment.ProcessPath!;
        using (var key = Registry.CurrentUser.CreateSubKey(ClassKey))
        {
            key.SetValue("", "URL:mailto");
            key.SetValue("URL Protocol", "");
            using var icon = key.CreateSubKey("DefaultIcon");
            icon.SetValue("", exe + ",0");
            using var command = key.CreateSubKey(@"shell\open\command");
            command.SetValue("", $"\"{exe}\" \"%1\"");
        }
        using (var key = Registry.CurrentUser.CreateSubKey(AppKey + @"\Capabilities"))
        {
            key.SetValue("ApplicationName", Name);
            key.SetValue("ApplicationDescription", Texts.Get("AppName"));
            key.SetValue("ApplicationIcon", exe + ",0");
            using var links = key.CreateSubKey("UrlAssociations");
            links.SetValue("mailto", ProgId);
        }
        using (var key = Registry.CurrentUser.CreateSubKey(ListKey))
        {
            // Sonst behielte Windows die alte Schreibweise „myOldschoolMail“.
            key.DeleteValue(Name, throwOnMissingValue: false);
            key.SetValue(Name, AppKey + @"\Capabilities");
        }
        SHChangeNotify(AssocChanged, 0, 0, 0);
    }

    private static void Unregister()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(ListKey, writable: true))
            key?.DeleteValue(Name, throwOnMissingValue: false);
        Registry.CurrentUser.DeleteSubKeyTree(ClassKey, throwOnMissingSubKey: false);
        Registry.CurrentUser.DeleteSubKeyTree(AppKey, throwOnMissingSubKey: false);
        SHChangeNotify(AssocChanged, 0, 0, 0);
    }

    // Eine gesperrte Registrierung darf das Installieren und Entfernen nicht aufhalten.
    public static void OnInstalled() => Try(Register);
    public static void OnUninstall() => Try(Unregister);

    private static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (IsLocked(ex))
        {
        }
    }

    public static bool IsLocked(Exception ex) => ex is UnauthorizedAccessException or SecurityException or IOException;

    public static void OpenWindowsSettings() => AppState.OpenPage("ms-settings:defaultapps" + (!HasOwnPage ? ""
        : StorePackage.AppId is { } id ? "?registeredAUMID=" + Uri.EscapeDataString(id) : "?registeredAppUser=" + Name));

    /// <summary>Das schon offene Fenster darf nach vorne kommen, obwohl der Klick in einem anderen Programm war.</summary>
    public static void LetOthersComeToFront() => AllowSetForegroundWindow(-1);

    private const int AssocIsProtocol = 0x1000, AssocProgId = 20, AssocAppId = 21, AssocChanged = 0x08000000;

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, EntryPoint = "AssocQueryStringW")]
    private static extern int AssocQueryString(int flags, int what, string association, string? extra, StringBuilder result, ref int size);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int what, int flags, nint item1, nint item2);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int process);
}
