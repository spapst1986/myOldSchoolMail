using System.IO;
using System.Windows;
using System.Windows.Markup;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

public partial class App : Application
{
    private Mutex? _single;
    private EventWaitHandle? _showSignal;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = Texts.German;
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = Texts.German;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(Texts.German.IetfLanguageTag)));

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
            MessageWindow.Show(Texts.Get("Problem_Title"), Texts.Get("Err_Unexpected", args.Exception.Message), "triangle-alert");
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

    private static void Log(string folder, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "fehler.log");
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
