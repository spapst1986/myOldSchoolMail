using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MyOldschoolMail.App.Views;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

public partial class MainWindow : Window
{
    private readonly Dictionary<RadioButton, MailFolderKind> _folders;
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(12) };
    private readonly Updater _updater = new();
    private bool _updateFound;
    private Action? _noticeAction;
    private MailView? _mail;
    private RadioButton? _nav;

    public AppState State { get; }

    /// <summary>Verfügbare Breite nach Abzug der Vergrößerung.</summary>
    public double EffectiveWidth => ActualWidth / State.Scale;

    public MainWindow(AppState state)
    {
        State = state;
        InitializeComponent();
        _folders = new()
        {
            [NavInbox] = MailFolderKind.Inbox,
            [NavSent] = MailFolderKind.Sent,
            [NavDrafts] = MailFolderKind.Drafts,
            [NavJunk] = MailFolderKind.Junk,
            [NavTrash] = MailFolderKind.Trash,
        };
        // Der Bildschirm ist bei manchen Laptops kleiner als die übliche Fenstergröße.
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        state.MailChanged += OnMailChanged;
        state.StatusChanged += UpdateStatus;
        state.SettingsChanged += ApplySettings;
        _noticeTimer.Tick += (_, _) => HideNotice();
        ApplySettings();
        UpdateCounts();
        if (state.Store.GetAccounts().Count == 0)
            ShowAccount(null);
        else
            ShowFolder(MailFolderKind.Inbox);
        Loaded += (_, _) =>
        {
            state.Start();
            _ = FindUpdateAsync();
        };
    }

    private void ApplySettings()
    {
        Root.LayoutTransform = new ScaleTransform(State.Scale, State.Scale);
        NavCalendar.Show(State.CalendarEnabled);
        NavGames.Show(State.GamesEnabled);
        _mail?.UpdateLayoutMode();
    }

    private void OnMailChanged()
    {
        UpdateCounts();
        if (Page.Content is FoldersView folders)
            folders.Refresh();
        // Der offene Ordner kann auf einem anderen Gerät gelöscht worden sein.
        if (_mail?.Folder is { } open && open.IsOwn() && State.Store.GetOwnFolders().All(f => f.Id != open))
        {
            if (Page.Content == _mail)
                ShowFolder(MailFolderKind.Inbox);
            else
                _mail.Open(MailFolderKind.Inbox);
        }
        else
            _mail?.Refresh();
    }

    private void UpdateCounts()
    {
        var own = State.Store.GetOwnFolders();
        NavFolders.Show(own.Count > 0);
        SetCount(NavFolders, own.Sum(f => f.Unread));
        SetCount(NavInbox, State.Store.CountUnread(MailFolderKind.Inbox));
        SetCount(NavDrafts, State.Store.Count(MailFolderKind.Drafts));

        static void SetCount(RadioButton nav, int count) => nav.Tag = count == 0 ? null : count > 999 ? "999+" : count.ToString();
    }

    private void UpdateStatus()
    {
        StatusText.Text = State.Status;
        StatusDetails.Show(State.Problem != null);
    }

    private void OnDetails(object sender, RoutedEventArgs e)
    {
        // Bei einem falschen Passwort führt die Meldung gleich zum richtigen Konto.
        if (State.Problem is MailProblem { Kind: ProblemKind.Password } p && State.ProblemAccount is { } account)
        {
            if (MessageWindow.Ask(Texts.Get("Problem_Title"), p.Message,
                    Texts.Get(account.SignIn == SignInKind.Microsoft ? "Problem_SignIn" : "Problem_EnterPassword")))
                ShowAccount(account);
            return;
        }
        ShowProblem(State.Problem);
    }

    public void ShowProblem(Exception? problem, string? title = null)
    {
        if (problem is MailProblem { Kind: ProblemKind.AccessOff })
        {
            if (MessageWindow.Ask(title ?? Texts.Get("Problem_Title"), problem.Message, Texts.Get("OpenPage")))
                AppState.OpenPage("https://outlook.live.com/mail/");
        }
        else if (problem != null)
            MessageWindow.Show(title ?? Texts.Get("Problem_Title"), problem.Message, "triangle-alert");
    }

    // ---- Seiten ----

    private void SetPage(UserControl page, RadioButton? nav)
    {
        if (Page.Content is ComposeView compose && !ReferenceEquals(compose, page))
            compose.Leave();
        // Ohne Konto und beim Schreiben lenkt die Navigation nur ab.
        Navigation.Show(page is not ComposeView && State.Store.GetAccounts().Count > 0);
        foreach (var other in _folders.Keys.Concat([NavFolders, NavContacts, NavCalendar, NavGames, NavSettings]))
            other.IsChecked = other == nav;
        _nav = nav;
        Page.Content = page;
        ShowUpdateBar();
    }

    public void ShowFolder(MailFolderKind folder)
    {
        _mail ??= new MailView(this);
        _mail.Open(folder);
        SetPage(_mail, folder.IsOwn() ? NavFolders : _folders.First(f => f.Value == folder).Key);
        UpdateCounts();
    }

    public void ShowMail() => ShowFolder(_mail?.Folder ?? MailFolderKind.Inbox);

    /// <summary>Eine neue, leere E-Mail.</summary>
    public void ComposeNew(string to = "", long? accountId = null)
    {
        if (State.Store.GetAccounts() is [var first, ..])
            Compose(State.Composer.New(accountId ?? first.Id, to));
    }

    /// <summary>Eine E-Mail-Adresse wurde in einem anderen Programm angeklickt.</summary>
    public void Compose(MailtoLink link)
    {
        // Während des Sendens bleibt die Seite stehen; danach klickt man eben noch einmal.
        if (Page.Content is not ComposeView { IsSending: true } && State.Store.GetAccounts() is [var first, ..])
            Compose(State.Composer.New(first.Id, link));
    }

    public void Compose(Draft draft)
    {
        if (State.Store.GetAccounts().Count > 0)
            SetPage(new ComposeView(this, draft), null);
    }

    public void ShowFolders() => SetPage(new FoldersView(this), NavFolders);

    public void ShowGames() => SetPage(new GamesView(this), NavGames);

    public void ShowSudoku() => SetPage(new SudokuView(this), NavGames);

    public void ShowSchnapsen() => SetPage(new SchnapsenView(this), NavGames);

    public void ShowMahjong() => SetPage(new MahjongView(this), NavGames);

    public void ShowSettings() => SetPage(new SettingsView(this), NavSettings);

    public void ShowBanks()
    {
        var page = new SettingsView(this);
        SetPage(page, NavSettings);
        Dispatcher.BeginInvoke(page.ScrollToBanks, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public void ShowAccount(Account? account) => SetPage(new AccountView(this, account), account == null ? null : NavSettings);

    private void OnNav(object sender, RoutedEventArgs e)
    {
        var nav = (RadioButton)sender;
        if (_folders.TryGetValue(nav, out var folder))
            ShowFolder(folder);
        else if (nav == NavFolders)
            ShowFolders();
        else if (nav == NavContacts)
            SetPage(new ContactsView(this), nav);
        else if (nav == NavCalendar)
            SetPage(new CalendarView(this), nav);
        else if (nav == NavGames)
            ShowGames();
        else
            ShowSettings();
    }

    private void OnReport(object sender, RoutedEventArgs e)
    {
        // Die Seite bleibt offen, damit das Bildschirmfoto den Fehler zeigt.
        NavReport.IsChecked = false;
        if (_nav != null)
            _nav.IsChecked = true;
        UpdateLayout();
        Report();
    }

    public void Report() => new ReportWindow(this).ShowDialog();

    // ---- Neue Version ----

    private async Task FindUpdateAsync()
    {
        if (await _updater.FindAsync() is not { } version)
            return;
        UpdateText.Text = Texts.Get("Update_Found", version);
        _updateFound = true;
        ShowUpdateBar();
    }

    // Beim Schreiben einer E-Mail stört die Zeile, danach kommt sie wieder.
    private void ShowUpdateBar() => UpdateBar.Show(_updateFound && Page.Content is not ComposeView);

    private void OnUpdateLater(object sender, RoutedEventArgs e)
    {
        _updateFound = false;
        ShowUpdateBar();
    }

    private async void OnUpdate(object sender, RoutedEventArgs e)
    {
        var found = UpdateText.Text;
        UpdateButtons.Show(false);
        UpdateText.Text = Texts.Get("Update_Loading", 0);
        try
        {
            await _updater.DownloadAsync(p => Dispatcher.BeginInvoke(() => UpdateText.Text = Texts.Get("Update_Loading", p)));
            // Wer inzwischen zu schreiben begonnen hat, entscheidet danach selbst; geladen ist dann schon alles.
            if (Page.Content is not ComposeView)
            {
                ((App)Application.Current).ApplyUpdate(_updater);
                return;
            }
        }
        catch (Exception ex)
        {
            MessageWindow.Show(Texts.Get("Problem_Title"), Texts.Get("Update_Failed", ex.Message), "triangle-alert");
        }
        await Dispatcher.InvokeAsync(() => UpdateText.Text = found);
        UpdateButtons.Show(true);
    }

    // ---- Hinweiszeile unten ----

    public void Notice(string text, string? actionText = null, Action? action = null)
    {
        NoticeText.Text = text;
        NoticeAction.Content = actionText;
        NoticeAction.Show(action != null);
        _noticeAction = action;
        NoticePanel.Show(true);
        _noticeTimer.Stop();
        _noticeTimer.Start();
    }

    private void HideNotice()
    {
        _noticeTimer.Stop();
        NoticePanel.Show(false);
    }

    private void OnNoticeAction(object sender, RoutedEventArgs e)
    {
        HideNotice();
        _noticeAction?.Invoke();
    }

    // ---- Fenster ----

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control && Page.Content is not (ComposeView or AccountView))
            ComposeNew();
        else if (e.Key == Key.F5 && State.Store.GetAccounts().Count > 0)
            _ = State.FetchAsync();
        else if (Page.Content is MailView mail && mail.HandleKey(e))
        {
        }
        else
            return;
        e.Handled = true;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => _mail?.UpdateLayoutMode();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (Page.Content is not ComposeView compose)
            return;
        if (compose.IsSending)
            e.Cancel = true;
        else
            compose.Leave();
    }
}
