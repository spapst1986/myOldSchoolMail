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
        VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _args = e.Args;
        Texts.SetLanguage(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

        // --daten <Ordner>: andere Daten verwenden, z. B. zum Ausprobieren.
        var folder = e.Args is ["--daten", var custom, ..]
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "myOldschoolMail");

        // Ein zweiter Doppelklick holt das offene Fenster nach vorne.
        var name = "myOldschoolMail-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(folder.ToLowerInvariant())))[..16];
        _single = new Mutex(true, name, out var first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, name + "-zeigen");
        if (!first)
        {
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
        ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) => Dispatcher.BeginInvoke(() =>
        {
            if (window.WindowState == WindowState.Minimized)
                window.WindowState = WindowState.Maximized;
            window.Activate();
        }), null, -1, false);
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
