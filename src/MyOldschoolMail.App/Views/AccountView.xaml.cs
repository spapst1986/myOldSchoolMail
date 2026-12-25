using System.Windows;
using System.Windows.Controls;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

/// <summary>Konto einrichten oder ändern. Gespeichert wird erst, wenn Empfang und Versand geprüft sind.</summary>
public partial class AccountView : UserControl
{
    private readonly MainWindow _shell;
    private readonly Account? _existing;
    private CancellationTokenSource? _waiting;

    public AccountView(MainWindow shell, Account? existing)
    {
        _shell = shell;
        _existing = existing;
        InitializeComponent();
        var first = shell.State.Store.GetAccounts().Count == 0;
        Heading.Text = Texts.Get(existing != null ? "Account_Edit" : first ? "Account_Welcome" : "Account_New");
        Intro.Show(existing == null);
        CancelButton.Show(!first);
        RestoreButton.Show(first);
        // Ohne Konto fehlt die Navigation und damit dieser Punkt.
        ReportButton.Show(first);
        if (existing != null)
        {
            NameBox.Text = existing.DisplayName;
            AddressBox.Text = existing.Address;
            // Adresse und Art gehören zu den schon geladenen E-Mails; dafür richtet man ein neues Konto ein.
            AddressBox.IsEnabled = false;
            KindPanel.Show(false);
            More.Show(false);
            MorePanel.Show(true);
            PasswordLabel.Text = Texts.Get("Account_PasswordKeep");
            Pop.IsChecked = existing.Kind == IncomingKind.Pop;
            LeaveBox.IsChecked = existing.LeaveOnServer;
            Period12.IsChecked = existing.SyncMonths == 12;
            Period36.IsChecked = existing.SyncMonths == 36;
            Period0.IsChecked = existing.SyncMonths == 0;
            ShowServers(existing);
        }
        // Beim Weggehen darf keine Anmeldung im Hintergrund offen bleiben.
        Unloaded += (_, _) => _waiting?.Cancel();
        Loaded += (_, _) => (existing == null || IsMicrosoft ? (Control)NameBox : PasswordBox).Focus();
    }

    private string Password
    {
        get => ShowPassword.IsChecked == true ? PlainBox.Text : PasswordBox.Password;
    }

    private bool IsMicrosoft => _existing?.SignIn == SignInKind.Microsoft || (_existing == null && Providers.NeedsMicrosoftSignIn(AddressBox.Text));

    /// <summary>Erklärt je nach Anbieter gleich beim Eintippen, welches Passwort gebraucht wird.</summary>
    private void OnAddress(object sender, TextChangedEventArgs e)
    {
        var guide = Providers.FindGuide(AddressBox.Text);
        GuideText.Text = IsMicrosoft ? Texts.Get("Account_MicrosoftHint") : guide != null ? Texts.Get(guide.TextKey) : "";
        GuideBox.Show(GuideText.Text != "");
        GuideButton.Show(guide?.Url != null);
        Intro.Show(_existing == null && GuideText.Text == "");
        PasswordPanel.Show(!IsMicrosoft);
        // Bei Microsoft stehen die Server fest.
        Manual.Show(!IsMicrosoft);
        Servers.Show(!IsMicrosoft && Manual.IsChecked == true);
        if (_existing == null)
            PasswordLabel.Text = Texts.Get(guide?.IsAppPassword == true ? "Account_AppPassword" : "Account_Password");
    }

    private void OnGuide(object sender, RoutedEventArgs e)
    {
        if (Providers.FindGuide(AddressBox.Text)?.Url is { } url)
            AppState.OpenPage(url);
    }

    private void OnShowPassword(object sender, RoutedEventArgs e)
    {
        var show = ShowPassword.IsChecked == true;
        if (show)
            PlainBox.Text = PasswordBox.Password;
        else
        {
            PasswordBox.Password = PlainBox.Text;
            PlainBox.Text = "";
        }
        PlainBox.Show(show);
        PasswordBox.Show(!show);
    }

    private void OnMore(object sender, RoutedEventArgs e) => MorePanel.Show(More.IsChecked == true);

    private void OnKind(object sender, RoutedEventArgs e)
    {
        if (LeaveBox == null || PeriodPanel == null || Pop == null)
            return; // noch beim Aufbau der Seite
        LeaveBox.Show(Pop.IsChecked == true);
        PeriodPanel.Show(Pop.IsChecked != true);
        if (Manual.IsChecked == true && _existing == null && FindOffline() is { } guess)
            ShowServers(guess);
    }

    private Account Typed() => (_existing ?? new Account()) with
    {
        DisplayName = NameBox.Text.Trim(),
        Address = AddressBox.Text.Trim(),
        Kind = Pop.IsChecked == true ? IncomingKind.Pop : IncomingKind.Imap,
        LeaveOnServer = LeaveBox.IsChecked == true,
        SyncMonths = Period0.IsChecked == true ? 0 : Period36.IsChecked == true ? 36 : 12,
    };

    private Account? FindOffline() => Providers.FindKnown(AddressBox.Text)?.Apply(Typed(), Typed().Kind);

    private void OnManual(object sender, RoutedEventArgs e)
    {
        Servers.Show(Manual.IsChecked == true);
        if (Manual.IsChecked == true && InHost.Text == "" && FindOffline() is { } guess)
            ShowServers(guess);
    }

    private void ShowServers(Account a)
    {
        InHost.Text = a.Incoming.Host;
        InPort.Text = a.Incoming.Port.ToString();
        InEncryption.SelectedIndex = (int)a.Incoming.Encryption;
        OutHost.Text = a.Outgoing.Host;
        OutPort.Text = a.Outgoing.Port.ToString();
        OutEncryption.SelectedIndex = (int)a.Outgoing.Encryption;
        UserBox.Text = a.UserName;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => _shell.ShowSettings();

    private void OnReport(object sender, RoutedEventArgs e) => _shell.Report();

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        if (await SettingsView.RestoreAsync(_shell))
        {
            // Passwörter sind nicht Teil der Sicherung und auf einem neuen PC neu einzugeben.
            var unreadable = _shell.State.Store.GetAccounts().FirstOrDefault(a => _shell.State.Vault.Unprotect(a.ProtectedPassword) == null);
            if (unreadable != null)
                _shell.ShowAccount(unreadable);
            else
                _shell.ShowMail();
        }
    }

    private async void OnGo(object sender, RoutedEventArgs e)
    {
        var state = _shell.State;
        var account = Typed();
        if (IsMicrosoft)
        {
            await GoMicrosoftAsync(account);
            return;
        }
        var keptPassword = _existing != null && Password == "" ? state.Vault.Unprotect(_existing.ProtectedPassword) : null;
        var password = keptPassword ?? Providers.CleanPassword(account.Address, Password);
        if (account.DisplayName == "" || password == "" || !MailComposer.IsAddress(account.Address))
        {
            Complain(account.Address != "" && !MailComposer.IsAddress(account.Address)
                ? Texts.Get("Compose_BadAddress", account.Address) : Texts.Get("Account_NeedAll"));
            return;
        }
        if (_existing == null && state.Store.GetAccounts().Any(a => a.Address.Equals(account.Address, StringComparison.OrdinalIgnoreCase)))
        {
            Complain(Texts.Get("Account_Exists"));
            return;
        }
        Form.IsEnabled = Actions.IsEnabled = false;
        Checking.Show(true);
        try
        {
            var wanted = account.Kind;
            if (Manual.IsChecked == true)
            {
                if (Server(InHost, InPort, InEncryption) is not { } incoming || Server(OutHost, OutPort, OutEncryption) is not { } outgoing || UserBox.Text.Trim() == "")
                {
                    Complain(Texts.Get("Account_NeedServer"));
                    return;
                }
                account = account with { Incoming = incoming, Outgoing = outgoing, UserName = UserBox.Text.Trim() };
            }
            else if (_existing == null)
                account = (await Providers.FindAsync(account.Address, state.Http)).Apply(account, account.Kind);
            try
            {
                await Task.Run(() => MailSync.TestAsync(account, password));
            }
            catch (MailProblem p)
            {
                // Die Serverdaten zeigen, damit jemand mit den Unterlagen des Anbieters weiterkommt.
                ShowServers(account);
                if (p.Kind is ProblemKind.NoConnection or ProblemKind.Certificate or ProblemKind.Server)
                {
                    More.IsChecked = Manual.IsChecked = true;
                    MorePanel.Show(true);
                    Servers.Show(true);
                }
                Complain(p.Message);
                return;
            }
            state.Store.SaveAccount(account with { ProtectedPassword = state.Vault.Protect(password) });
            if (account.Kind != wanted)
                MessageWindow.Show(Texts.Get("AppName"), Texts.Get("Account_KindChanged"));
        }
        finally
        {
            Form.IsEnabled = Actions.IsEnabled = true;
            Checking.Show(false);
        }
        _shell.ShowFolder(MailFolderKind.Inbox);
        _ = state.FetchAsync();
    }

    // ---- Microsoft ----

    private async Task GoMicrosoftAsync(Account account)
    {
        var state = _shell.State;
        if (account.DisplayName == "" || !MailComposer.IsAddress(account.Address))
        {
            Complain(account.DisplayName == "" ? Texts.Get("Account_NeedName") : Texts.Get("Compose_BadAddress", account.Address));
            return;
        }
        if (_existing == null && state.Store.GetAccounts().Any(a => a.Address.Equals(account.Address, StringComparison.OrdinalIgnoreCase)))
        {
            Complain(Texts.Get("Account_Exists"));
            return;
        }
        if (!state.Microsoft.IsConfigured)
        {
            Complain(Texts.Get("Err_MicrosoftNotReady"));
            return;
        }
        if (_existing == null)
            account = Providers.FindKnown(account.Address)!.Apply(account, account.Kind);
        using var stop = _waiting = new CancellationTokenSource();
        try
        {
            var login = await SignInAsync(account, stop.Token);
            if (login == null)
                return;
            account = account with { UserName = login.SignedInAs, ProtectedPassword = state.Vault.Protect(login.RefreshToken) };
            ShowWaiting(false);
            Form.IsEnabled = Actions.IsEnabled = false;
            Checking.Show(true);
            await Task.Run(() => MailSync.TestAsync(account, login.AccessToken, stop.Token));
            stop.Token.ThrowIfCancellationRequested();
            state.RememberLogin(state.Store.SaveAccount(account).Id, login);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            ShowWaiting(false);
            _shell.ShowProblem(ex);
            return;
        }
        finally
        {
            _waiting = null;
            ShowWaiting(false);
            Form.IsEnabled = Actions.IsEnabled = true;
            Checking.Show(false);
        }
        _shell.ShowFolder(MailFolderKind.Inbox);
        _ = state.FetchAsync();
    }

    /// <summary>Wer nur Name oder Zeitraum ändert, muss sich nicht neu anmelden, solange der alte Schlüssel gilt.</summary>
    private async Task<MicrosoftLogin?> SignInAsync(Account account, CancellationToken ct)
    {
        var microsoft = _shell.State.Microsoft;
        if (_existing != null && _shell.State.Vault.Unprotect(_existing.ProtectedPassword) is { } key)
        {
            try
            {
                return await microsoft.RenewAsync(_existing.UserName, key, ct);
            }
            catch (MailProblem p) when (p.Kind == ProblemKind.Password)
            {
                // Abgelaufen oder widerrufen: dann eben über den Browser.
            }
        }
        ShowWaiting(true);
        var login = await microsoft.SignInAsync(account.Address, uri => AppState.OpenPage(uri.AbsoluteUri), ct);
        _shell.Activate();
        return login.SignedInAs.Equals(account.Address, StringComparison.OrdinalIgnoreCase)
            || MessageWindow.Ask(Texts.Get("Account_New"), Texts.Get("Err_MicrosoftOther", login.SignedInAs, account.Address), Texts.Get("Yes"))
            ? login : null;
    }

    private void ShowWaiting(bool show)
    {
        Waiting.Show(show);
        Form.Show(!show);
        Actions.Show(!show);
    }

    private void OnStopWaiting(object sender, RoutedEventArgs e) => _waiting?.Cancel();

    private static ServerAddress? Server(TextBox host, TextBox port, ComboBox encryption) =>
        host.Text.Trim() != "" && int.TryParse(port.Text, out var p) && p is > 0 and < 65536 && encryption.SelectedIndex >= 0
            ? new(host.Text.Trim(), p, (Encryption)encryption.SelectedIndex)
            : null;

    private static void Complain(string text) => MessageWindow.Show(Texts.Get("Problem_Title"), text, "triangle-alert");
}
