using System.IO;
using System.Windows;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

public partial class AboutWindow : Window
{
    public static string Version => typeof(App).Assembly.GetName().Version!.ToString(3);

    public AboutWindow(MainWindow owner)
    {
        Owner = owner;
        InitializeComponent();
        VersionText.Text = Texts.Get("Settings_Version", Version);
        PrivacyText.Text = Texts.Get("About_Privacy") + " " + (StorePackage.IsActive ? Texts.Get("About_PrivacyStore") : Texts.Get("About_PrivacyUpdates"));
        Root.LayoutTransform = new ScaleTransform(owner.State.Scale, owner.State.Scale);
        // Auf kleinen Bildschirmen wird der Text gescrollt, die Schaltflächen bleiben sichtbar.
        Root.MaxHeight = (SystemParameters.WorkArea.Height - 90) / owner.State.Scale;
        Root.Width = Math.Min(Root.Width, (SystemParameters.WorkArea.Width - 100) / owner.State.Scale);
    }

    private void OnWebsite(object sender, RoutedEventArgs e) => AppState.OpenPage("https://www.myarea.at");
    private void OnPrivacy(object sender, RoutedEventArgs e) => AppState.OpenPage(BugReport.Repository + "/blob/main/docs/datenschutz.md");
    private void OnSource(object sender, RoutedEventArgs e) => AppState.OpenPage(BugReport.Repository);

    private void OnLicenses(object sender, RoutedEventArgs e)
    {
        if (LicenseText.Text == "")
        {
            LicenseText.Height = Info.ActualHeight;
            LicenseText.Text = Read("LICENSE") + "\n\n" + Read("THIRD-PARTY-NOTICES.txt");
        }
        LicenseText.Show(true);
        Info.Show(false);
        LicensesButton.IsEnabled = false;
    }

    private static string Read(string name)
    {
        using var reader = new StreamReader(typeof(App).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }
}
