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
        state.MailChanged += () => { UpdateCounts(); _mail?.Refresh(); };
        state.StatusChanged += UpdateStatus;
        state.SettingsChanged += ApplySettings;
        _noticeTimer.Tick += (_, _) => HideNotice();
        ApplySettings();
        UpdateCounts();
        if (state.Store.GetAccounts().Count == 0)
            ShowAccount(null);
        else
            ShowFolder(MailFolderKind.Inbox);
        Loaded += (_, _) => state.Start();
    }

    private void ApplySettings()
    {
        Root.LayoutTransform = new ScaleTransform(State.Scale, State.Scale);
        NavCalendar.Show(State.CalendarEnabled);
        _mail?.UpdateLayoutMode();
    }

    private void UpdateCounts()
    {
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
        foreach (var other in _folders.Keys.Concat([NavContacts, NavCalendar, NavSettings]))
            other.IsChecked = other == nav;
        _nav = nav;
        Page.Content = page;
    }

    public void ShowFolder(MailFolderKind folder)
    {
        _mail ??= new MailView(this);
        _mail.Open(folder);
        SetPage(_mail, _folders.First(f => f.Value == folder).Key);
        UpdateCounts();
    }

    public void ShowMail() => ShowFolder(_mail?.Folder ?? MailFolderKind.Inbox);

    public void Compose(Draft? draft = null)
    {
        if (State.Store.GetAccounts() is not [var first, ..])
            return;
        SetPage(new ComposeView(this, draft ?? new Draft { AccountId = first.Id }), null);
    }

    public void ShowSettings() => SetPage(new SettingsView(this), NavSettings);

    public void ShowAccount(Account? account) => SetPage(new AccountView(this, account), account == null ? null : NavSettings);

    private void OnNav(object sender, RoutedEventArgs e)
    {
        var nav = (RadioButton)sender;
        if (_folders.TryGetValue(nav, out var folder))
            ShowFolder(folder);
        else if (nav == NavContacts)
            SetPage(new ContactsView(this), nav);
        else if (nav == NavCalendar)
            SetPage(new CalendarView(this), nav);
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
            Compose();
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
