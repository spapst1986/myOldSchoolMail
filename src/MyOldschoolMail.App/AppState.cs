using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Verschlüsselt mit dem Windows-Benutzerkonto: auf einem anderen PC oder für andere Benutzer unlesbar.</summary>
public sealed class WindowsPasswordVault : IPasswordVault
{
    public string Protect(string password) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser));

    public string? Unprotect(string protectedPassword)
    {
        try
        {
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedPassword), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }
    }
}

/// <summary>Daten, Einstellungen und das Abholen im Hintergrund. Alle Ereignisse kommen im Oberflächen-Thread.</summary>
public sealed class AppState
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(3) };
    private readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromSeconds(4) };
    private readonly Dictionary<long, MicrosoftLogin> _microsoftLogins = [];
    private readonly SemaphoreSlim _renewing = new(1);
    private Task? _running;
    private bool _again;

    public string Folder { get; }
    public MailStore Store { get; private set; }
    public MailComposer Composer { get; private set; }
    public IPasswordVault Vault { get; } = new WindowsPasswordVault();
    public HttpClient Http { get; } = new() { Timeout = TimeSpan.FromSeconds(30) };
    public MicrosoftSignIn Microsoft { get; }

    /// <summary>E-Mails haben sich im Hintergrund geändert.</summary>
    public event Action? MailChanged;
    public event Action? StatusChanged;
    public event Action? SettingsChanged;

    public void NotifyMailChanged() => MailChanged?.Invoke();

    public string Status { get; private set; } = "";
    public Exception? Problem { get; private set; }
    public Account? ProblemAccount { get; private set; }

    public AppState(string folder)
    {
        Folder = folder;
        Store = new MailStore(Path.Combine(folder, "mail.db"));
        Composer = new MailComposer(Store);
        // Zum Ausprobieren lässt sich die Kennung der App-Registrierung auch neben die EXE legen.
        var idFile = Path.Combine(AppContext.BaseDirectory, "microsoft-id.txt");
        Microsoft = new MicrosoftSignIn(Http, File.Exists(idFile) ? File.ReadAllText(idFile).Trim() : MicrosoftSignIn.DefaultClientId);
        _timer.Tick += (_, _) => _ = FetchAsync();
        _soon.Tick += (_, _) => { _soon.Stop(); _ = FetchAsync(); };
    }

    public async void Start()
    {
        CleanTemp();
        _timer.Start();
        await FetchAsync();
        await AutoBackupAsync();
    }

    // ---- Einstellungen ----

    public int TextSize
    {
        get => int.TryParse(Store.GetSetting("textsize"), out var v) ? Math.Clamp(v, 0, 2) : 0;
        set { Store.SetSetting("textsize", value.ToString()); SettingsChanged?.Invoke(); }
    }

    public double Scale => TextSize switch { 1 => 1.15, 2 => 1.3, _ => 1 };

    /// <summary>„de“ oder „en“; ohne eigene Wahl gilt die Sprache von Windows. Wirkt nach einem Neustart.</summary>
    public string? Language
    {
        get => Store.GetSetting("language");
        set => Store.SetSetting("language", value!);
    }

    public bool CalendarEnabled
    {
        get => Store.GetSetting("calendar") == "1";
        set { Store.SetSetting("calendar", value ? "1" : "0"); SettingsChanged?.Invoke(); }
    }

    public bool GamesEnabled
    {
        get => Store.GetSetting("games") == "1";
        set { Store.SetSetting("games", value ? "1" : "0"); SettingsChanged?.Invoke(); }
    }

    /// <summary>Die zuletzt gewählte Stufe.</summary>
    public SudokuLevel SudokuLevel
    {
        get => int.TryParse(Store.GetSetting("sudokulevel"), out var v) ? (SudokuLevel)Math.Clamp(v, 0, 3) : SudokuLevel.Easy;
        set => Store.SetSetting("sudokulevel", ((int)value).ToString());
    }

    /// <summary>Fehler sofort zeigen statt erst am Ende.</summary>
    public bool SudokuCheckAtOnce
    {
        get => Store.GetSetting("sudokucheck") != "0";
        set => Store.SetSetting("sudokucheck", value ? "1" : "0");
    }

    /// <summary>Die zuletzt gewählte Stufe.</summary>
    public MahjongLevel MahjongLevel
    {
        get => int.TryParse(Store.GetSetting("mahjonglevel"), out var v) ? (MahjongLevel)Math.Clamp(v, 0, 2) : MahjongLevel.Easy;
        set => Store.SetSetting("mahjonglevel", ((int)value).ToString());
    }

    /// <summary>Das zuletzt gewählte Legemuster.</summary>
    public MahjongPattern MahjongPattern
    {
        get => int.TryParse(Store.GetSetting("mahjongpattern"), out var v) ? (MahjongPattern)v : MahjongPattern.Turtle;
        set => Store.SetSetting("mahjongpattern", ((int)value).ToString());
    }

    /// <summary>Steine, die man noch nicht nehmen kann, dunkler zeigen.</summary>
    public bool MahjongDim
    {
        get => Store.GetSetting("mahjongdim") != "0";
        set => Store.SetSetting("mahjongdim", value ? "1" : "0");
    }

    public SchnapsenOptions Schnapsen
    {
        get => SchnapsenOptions.Load(Store.GetSetting("schnapsen"));
        set => Store.SetSetting("schnapsen", value.Save());
    }

    public bool AutoBackup
    {
        get => Store.GetSetting("autobackup") != "0";
        set => Store.SetSetting("autobackup", value ? "1" : "0");
    }

    public string BackupFolder
    {
        get => Store.GetSetting("backupfolder") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "myOldSchoolMail Sicherung");
        set => Store.SetSetting("backupfolder", value);
    }

    // ---- Abholen ----

    /// <summary>Überträgt eine Änderung bald, aber gesammelt und erst nach der Zeit für „Rückgängig“.</summary>
    public void FetchSoon()
    {
        _soon.Stop();
        _soon.Start();
    }

    public Task FetchAsync()
    {
        if (_running is { IsCompleted: false })
        {
            _again = true;
            return _running;
        }
        return _running = RunAsync();

        async Task RunAsync()
        {
            do
            {
                _again = false;
                await FetchOnceAsync();
            }
            while (_again);
        }
    }

    private async Task FetchOnceAsync()
    {
        var accounts = Store.GetAccounts();
        if (accounts.Count == 0)
            return;
        Problem = null;
        SetStatus(Texts.Get("Status_Fetching"));
        Exception? problem = null;
        foreach (var account in accounts)
        {
            var progress = new Progress<(int Done, int Total)>(p =>
            {
                MailChanged?.Invoke();
                if (p.Done < p.Total)
                    SetStatus(Texts.Get("Status_FetchingCount", p.Done, p.Total));
            });
            try
            {
                var secret = await SecretForAsync(account);
                await Task.Run(() => new MailSync(Store).SyncAsync(account, secret, progress));
            }
            catch (Exception ex)
            {
                if (problem == null)
                    (problem, ProblemAccount) = (ex, account);
            }
            MailChanged?.Invoke();
        }
        Problem = problem;
        SetStatus(problem != null ? Texts.Get("Status_Failed") : Texts.Get("Status_Fetched", DateTime.Now.ToString("HH:mm")));
    }

    /// <summary>Das Passwort oder bei Microsoft ein gültiger Zugang, der bei Bedarf erneuert wird.</summary>
    public async Task<string> SecretForAsync(Account account)
    {
        var secret = Vault.Unprotect(account.ProtectedPassword);
        if (account.SignIn != SignInKind.Microsoft)
            return secret ?? throw new MailProblem(ProblemKind.Password, Texts.Get("Err_PasswordUnreadable", account.Address));

        // Abholen und Senden können gleichzeitig kommen; erneuert wird trotzdem nur einmal.
        await _renewing.WaitAsync();
        try
        {
            if (_microsoftLogins.TryGetValue(account.Id, out var login) && login.ValidUntil > DateTimeOffset.Now.AddMinutes(5))
                return login.AccessToken;
            // Der Schlüssel kann seit dem Laden des Kontos erneuert worden sein.
            var stored = Store.GetAccounts().FirstOrDefault(a => a.Id == account.Id)?.ProtectedPassword ?? account.ProtectedPassword;
            secret = Vault.Unprotect(stored) ?? throw new MailProblem(ProblemKind.Password, Texts.Get("Err_MicrosoftAgain", account.Address));
            login = await Microsoft.RenewAsync(account.UserName, secret);
            RememberLogin(account.Id, login);
            return login.AccessToken;
        }
        finally
        {
            _renewing.Release();
        }
    }

    public void RememberLogin(long accountId, MicrosoftLogin login)
    {
        _microsoftLogins[accountId] = login;
        Store.SetSecret(accountId, Vault.Protect(login.RefreshToken));
    }

    public static void OpenPage(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    public void SetStatus(string text)
    {
        Status = text;
        StatusChanged?.Invoke();
    }

    // ---- Sicherung ----

    public Task<BackupFile> BackupAsync()
    {
        var (store, folder) = (Store, BackupFolder);
        return Task.Run(() => BackupService.Create(store, folder, DateTime.Now));
    }

    private async Task AutoBackupAsync()
    {
        try
        {
            if (!AutoBackup || Store.GetAccounts().Count == 0 || BackupService.List(BackupFolder).Any(b => b.Created.Date == DateTime.Today))
                return;
            await BackupAsync();
        }
        catch (Exception ex)
        {
            Problem ??= new IOException(Texts.Get("Settings_BackupFailed", ex.Message), ex);
            SetStatus(Texts.Get("Settings_BackupAutoFailed"));
        }
    }

    public async Task RestoreAsync(string path)
    {
        _timer.Stop();
        _soon.Stop();
        try
        {
            _again = false;
            if (_running is { } running)
                await running;
            var (store, backupFolder) = (Store, BackupFolder);
            Store = await Task.Run(() => BackupService.Restore(store, path));
            _microsoftLogins.Clear();
            Composer = new MailComposer(Store);
            BackupFolder = backupFolder;
            Language = Texts.Language;
        }
        finally
        {
            _timer.Start();
        }
        SettingsChanged?.Invoke();
        MailChanged?.Invoke();
        _ = FetchAsync();
    }

    // ---- Anhänge ----

    private static string TempRoot => Path.Combine(Path.GetTempPath(), "myOldschoolMail");

    public static string TempFile(string name)
    {
        var folder = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, name);
    }

    public static string WriteTemp(string name, byte[] data)
    {
        var path = TempFile(name);
        WriteFromInternet(path, data);
        // Änderungen gingen beim Aufräumen verloren; schreibgeschützt fragt Word nach einem anderen Speicherort.
        File.SetAttributes(path, FileAttributes.ReadOnly);
        return path;
    }

    /// <summary>Kennzeichnet die Datei als „aus dem Internet“, damit Windows und Office sie geschützt öffnen.</summary>
    public static void WriteFromInternet(string path, byte[] data)
    {
        File.WriteAllBytes(path, data);
        try
        {
            File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException)
        {
            // Laufwerke mit FAT oder exFAT kennen diese Kennzeichnung nicht.
        }
    }

    private static void CleanTemp()
    {
        try
        {
            if (!Directory.Exists(TempRoot))
                return;
            foreach (var file in Directory.GetFiles(TempRoot, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(TempRoot, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Noch geöffnete Dateien bleiben bis zum nächsten Start.
        }
    }
}
