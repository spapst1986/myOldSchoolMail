using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using MyOldschoolMail.Core;
using Velopack;

namespace MyOldschoolMail.App;

public partial class App : Application
{
    private Mutex? _single;
    private EventWaitHandle? _showSignal;
    private string[] _args = [];

    public const string LogName = "fehler.log";

    [STAThread]
    private static void Main()
    {
        // Muss vor allem anderen stehen: Beim Installieren und Aktualisieren ruft Velopack das Programm kurz ohne Fenster auf.
        if (!StorePackage.IsActive)
            VelopackApp.Build().SetAutoApplyOnStartup(false)
                .OnAfterInstallFastCallback(_ => DefaultMailApp.OnInstalled())
                .OnAfterUpdateFastCallback(_ => DefaultMailApp.OnInstalled())
                .OnBeforeUninstallFastCallback(_ => DefaultMailApp.OnUninstall())
                .Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Texts.SetLanguage(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

        // --daten <Ordner>: andere Daten verwenden, z. B. zum Ausprobieren. Nur das gilt auch nach einem Neustart.
        _args = e.Args is ["--daten", _, ..] ? e.Args[..2] : [];
        var link = e.Args.Skip(_args.Length).FirstOrDefault(a => MailtoLink.Parse(a) != null);
        var usual = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "myOldschoolMail");
        var folder = _args is [_, var custom] ? Path.GetFullPath(custom) : StorePackage.IsActive ? StorePackage.DataFolder : usual;

        // Ein zweiter Doppelklick holt das offene Fenster nach vorne.
        var name = "myOldschoolMail-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(folder.ToLowerInvariant())))[..16];
        _single = new Mutex(true, name, out var first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-zeigen");
        if (!first)
        {
            if (link != null)
                HandOver(folder, link);
            DefaultMailApp.LetOthersComeToFront();
            _showSignal.Set();
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            Log(folder, args.Exception);
            var text = Texts.Get("Err_Unexpected", args.Exception.Message);
            if (MainWindow is not MainWindow { IsLoaded: true } main)
                MessageWindow.Show(Texts.Get("Problem_Title"), text, "triangle-alert");
            else if (MessageWindow.Ask(Texts.Get("Problem_Title"), text, Texts.Get("Report_Title")))
                main.Report();
        };

        AppState state;
        try
        {
            if (folder == StorePackage.DataFolder)
                StorePackage.TakeOver(usual);
            state = new AppState(folder);
        }
        catch (Exception ex)
        {
            Log(folder, ex);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            MessageWindow.Show(Texts.Get("Problem_Title"), ex.Message, "triangle-alert");
            Shutdown();
            return;
        }
        if (state.Language is { } language)
            Texts.SetLanguage(language);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = Texts.Culture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = Texts.Culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(Texts.Culture.IetfLanguageTag)));

        var window = new MainWindow(state);
        MainWindow = window;
        window.Show();
        // Reste eines Klicks, der das Programm gerade beim Schließen erwischt hat.
        TakeLinks(folder);
        if (MailtoLink.Parse(link) is { } clicked)
            window.Compose(clicked);
        ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (window.WindowState == WindowState.Minimized)
                window.WindowState = WindowState.Maximized;
            window.Activate();
            if (TakeLinks(folder) is [.., var last])
                window.Compose(last);
        }), null, -1, false);
    }

    // ---- Links aus anderen Programmen ----

    private const string LinkExtension = ".mailto";

    /// <summary>Legt den angeklickten Link für das schon offene Programm ab.</summary>
    private static void HandOver(string folder, string link)
    {
        try
        {
            var path = Path.Combine(folder, Guid.NewGuid().ToString("N"));
            File.WriteAllText(path, link);
            File.Move(path, path + LinkExtension);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log(folder, ex);
        }
    }

    private static List<MailtoLink> TakeLinks(string folder)
    {
        var links = new List<MailtoLink>();
        foreach (var file in new DirectoryInfo(folder).GetFiles("*" + LinkExtension).OrderBy(f => f.LastWriteTimeUtc))
            try
            {
                if (MailtoLink.Parse(File.ReadAllText(file.FullName)) is { } link)
                    links.Add(link);
                file.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log(folder, ex);
            }
        return links;
    }

    /// <summary>Beendet das Programm, tauscht es aus und startet die neue Version.</summary>
    public void ApplyUpdate(Updater updater)
    {
        updater.ApplyAfterExit(_args);
        Shutdown();
    }

    /// <summary>Startet das Programm neu, z. B. in einer anderen Sprache.</summary>
    public void Restart()
    {
        // Sonst hielte sich der neue Prozess für einen zweiten Doppelklick.
        _single!.Dispose();
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, _args));
        Shutdown();
    }

    private static void Log(string folder, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, LogName);
            if (File.Exists(path) && new FileInfo(path).Length > 1_000_000)
                File.Delete(path);
            File.AppendAllText(path, $"{DateTime.Now:s} {ex}\n\n");
        }
        catch (IOException)
        {
            // Ein nicht schreibbares Protokoll darf das Programm nicht beenden.
        }
    }
}
