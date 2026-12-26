using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

public sealed record SafeRow(SafeDomain Entry)
{
    public string Icon => Entry.IsBank ? "landmark" : "shield-check";
    public string Details => Entry.IsBank ? Texts.Get("Safe_IsBank", Entry.Domain) : Entry.Domain;
}

public partial class SettingsView : UserControl
{
    private readonly MainWindow _shell;

    private AppState State => _shell.State;

    public SettingsView(MainWindow shell)
    {
        _shell = shell;
        InitializeComponent();
        Refresh();
        // Nach dem Umstellen kommt der Benutzer aus den Windows-Einstellungen zurück.
        void OnActivated(object? sender, EventArgs e) => ShowDefault();
        Loaded += (_, _) => shell.Activated += OnActivated;
        Unloaded += (_, _) => shell.Activated -= OnActivated;
    }

    private void Refresh()
    {
        new[] { Size0, Size1, Size2 }[State.TextSize].IsChecked = true;
        (Texts.Language == "de" ? GermanBox : EnglishBox).IsChecked = true;
        Accounts.ItemsSource = State.Store.GetAccounts();
        SignatureBox.Text = State.Composer.Signature.Replace("\n", "\r\n");
        ShowDefault();
        ShowBlocked();
        ShowSafe();
        CalendarBox.IsChecked = State.CalendarEnabled;
        GamesBox.IsChecked = State.GamesEnabled;
        AutoBox.IsChecked = State.AutoBackup;
        VersionText.Text = Texts.Get("AppName") + " · " + Texts.Get("Settings_Version", AboutWindow.Version);
        ShowBackup();
    }

    private void ShowBackup()
    {
        FolderText.Text = Texts.Get("Settings_BackupFolder", State.BackupFolder);
        try
        {
            LastText.Text = BackupService.List(State.BackupFolder) is [var last, ..]
                ? Texts.Get("Settings_BackupLast", Texts.Date(last.Created, "f") + ", " + Ui.Size(last.Size))
                : Texts.Get("Settings_BackupNever");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LastText.Text = Texts.Get("Settings_BackupNever");
        }
    }

    private void OnSize(object sender, RoutedEventArgs e) => State.TextSize = sender == Size0 ? 0 : sender == Size1 ? 1 : 2;

    private void OnLanguage(object sender, RoutedEventArgs e)
    {
        var language = sender == GermanBox ? "de" : "en";
        if (language == Texts.Language)
            return;
        State.Language = language;
        ((App)Application.Current).Restart();
    }

    private void OnAbout(object sender, RoutedEventArgs e) => new AboutWindow(_shell).ShowDialog();

    private void OnCalendar(object sender, RoutedEventArgs e) => State.CalendarEnabled = CalendarBox.IsChecked == true;

    private void OnGames(object sender, RoutedEventArgs e) => State.GamesEnabled = GamesBox.IsChecked == true;

    // ---- Konten ----

    private void OnAdd(object sender, RoutedEventArgs e) => _shell.ShowAccount(null);

    private void OnEdit(object sender, RoutedEventArgs e) => _shell.ShowAccount((Account)((FrameworkElement)sender).DataContext);

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        var account = (Account)((FrameworkElement)sender).DataContext;
        if (!MessageWindow.Ask(Texts.Get("Settings_RemoveTitle"), Texts.Get("Settings_RemoveText", account.Address), Texts.Get("Settings_Remove"), danger: true))
            return;
        State.Store.DeleteAccount(account.Id);
        State.NotifyMailChanged();
        if (State.Store.GetAccounts().Count == 0)
            _shell.ShowAccount(null);
        else
            Refresh();
    }

    // ---- Standard-E-Mail-Programm ----

    private void ShowDefault()
    {
        var isDefault = DefaultMailApp.IsDefault;
        DefaultText.Text = Texts.Get(isDefault ? "Settings_DefaultIs" : "Settings_DefaultText");
        DefaultButton.Show(!isDefault);
    }

    private void OnDefault(object sender, RoutedEventArgs e)
    {
        if (!MessageWindow.Ask(Texts.Get("Settings_Default"), Texts.Get(DefaultMailApp.HasOwnPage ? "Settings_DefaultSteps11" : "Settings_DefaultSteps10"),
                Texts.Get("Settings_DefaultOpen")))
            return;
        try
        {
            DefaultMailApp.Register();
            DefaultMailApp.OpenWindowsSettings();
        }
        catch (Exception ex) when (DefaultMailApp.IsLocked(ex) || ex is System.ComponentModel.Win32Exception)
        {
            _shell.ShowProblem(ex);
        }
    }

    // ---- Unterschrift ----

    private void OnSignature(object sender, TextChangedEventArgs e)
    {
        // Beim Laden der Seite ist noch nichts geändert.
        if (IsLoaded)
            State.Composer.Signature = SignatureBox.Text;
    }

    // ---- Gesperrte Absender ----

    private void ShowBlocked()
    {
        var blocked = State.Store.GetSenders(SenderRule.Blocked);
        Blocked.ItemsSource = blocked;
        NoneBlocked.Show(blocked.Count == 0);
    }

    private void OnUnblock(object sender, RoutedEventArgs e)
    {
        State.Store.SetSenderRule((string)((FrameworkElement)sender).DataContext, null);
        ShowBlocked();
    }

    // ---- Sichere Absender ----

    public void ScrollToBanks() => SafeCard.BringIntoView();

    private void ShowSafe() => Safe.ItemsSource = State.Store.GetSafeDomains().Select(d => new SafeRow(d)).ToList();

    private void OnRemoveSafe(object sender, RoutedEventArgs e)
    {
        State.Store.DeleteSafeDomain(((SafeRow)((FrameworkElement)sender).DataContext).Entry.Domain);
        ShowSafe();
    }

    private void OnAddBank(object sender, RoutedEventArgs e)
    {
        var saved = State.Store.GetSafeDomains();
        if (BankPicker.Pick(_shell, [.. SenderCheck.KnownBanks.Where(b => !saved.Any(s => s.IsBank && s.Domain == b.Domain))]) is not { } choice)
            return;
        Save(choice.Bank ?? SafeSenderWindow.Enter(_shell, isBank: true));
    }

    private void OnAddSafe(object sender, RoutedEventArgs e) => Save(SafeSenderWindow.Enter(_shell, isBank: false));

    private void Save(SafeDomain? entry)
    {
        if (entry == null)
            return;
        State.Store.SaveSafeDomain(entry);
        ShowSafe();
    }

    // ---- Sicherung ----

    private void OnAuto(object sender, RoutedEventArgs e) => State.AutoBackup = AutoBox.IsChecked == true;

    private void OnFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(_shell) != true)
            return;
        State.BackupFolder = dialog.FolderName;
        ShowBackup();
    }

    private async void OnBackup(object sender, RoutedEventArgs e)
    {
        BackupButtons.IsEnabled = false;
        LastText.Text = Texts.Get("Settings_BackupRunning");
        try
        {
            await State.BackupAsync();
            _shell.Notice(Texts.Get("Settings_BackupDone"));
        }
        catch (Exception ex)
        {
            MessageWindow.Show(Texts.Get("Problem_Title"), Texts.Get("Settings_BackupFailed", ex.Message), "triangle-alert");
        }
        BackupButtons.IsEnabled = true;
        ShowBackup();
    }

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        BackupButtons.IsEnabled = false;
        if (await RestoreAsync(_shell))
            Refresh();
        BackupButtons.IsEnabled = true;
    }

    public static async Task<bool> RestoreAsync(MainWindow shell)
    {
        var folder = shell.State.BackupFolder;
        var dialog = new OpenFileDialog { Filter = Texts.Get("Settings_BackupFilter") };
        if (Directory.Exists(folder))
            dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(shell) != true || !MessageWindow.Ask(Texts.Get("Settings_RestoreTitle"), Texts.Get("Settings_RestoreText"),
                Texts.Get("Settings_BackupRestore"), danger: true))
            return false;
        try
        {
            await shell.State.RestoreAsync(dialog.FileName);
            shell.Notice(Texts.Get("Settings_RestoreDone"));
            return true;
        }
        catch (Exception ex)
        {
            shell.ShowProblem(ex);
            return false;
        }
    }
}
