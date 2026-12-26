using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using MimeKit;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

public sealed record MailRow(MessageInfo Info)
{
    private bool Outgoing => Info.Folder is MailFolderKind.Sent or MailFolderKind.Drafts;

    public string Person => Outgoing
        ? Info.To != "" ? Info.To : Texts.Get("List_NoRecipient")
        : Info.FromName != "" ? Info.FromName : Info.FromAddress != "" ? Info.FromAddress : Texts.Get("List_NoSender");

    public string Subject => Info.Subject != "" ? Info.Subject : Texts.Get("List_NoSubject");
    public string Preview => Info.Preview;
    public FontWeight Weight => Info.IsRead ? FontWeights.Normal : FontWeights.Bold;
    public Visibility DotVisibility => Info.IsRead ? Visibility.Collapsed : Visibility.Visible;
    public Visibility ClipVisibility => Info.HasAttachments ? Visibility.Visible : Visibility.Collapsed;

    public string Date
    {
        get
        {
            var d = Info.Date.LocalDateTime;
            return d.Date == DateTime.Today ? Texts.Date(d, "HH:mm")
                : d.Date == DateTime.Today.AddDays(-1) ? Texts.Get("List_Yesterday")
                : d.Year == DateTime.Today.Year ? Texts.Date(d, "d. MMM")
                : Texts.Date(d, "dd.MM.yyyy");
        }
    }

    /// <summary>Was die Sprachausgabe vorliest.</summary>
    public string Spoken => string.Join(", ", new[] { Info.IsRead ? "" : Texts.Get("List_Unread"), Person, Subject, Date }.Where(s => s != ""));
}

public sealed record AttachmentRow(string Name, MimeEntity Part)
{
    public string Label { get; } = $"{Name}  ({Ui.Size(Part is MimePart { Content.Stream.Length: var n } p
        ? p.ContentTransferEncoding == ContentEncoding.Base64 ? n * 3 / 4 : n : 0)})";
}

public partial class MailView : UserControl
{
    private const int PageSize = 100;
    private const double WideFrom = 1080;
    private readonly MainWindow _shell;
    private readonly ObservableCollection<MailRow> _rows = [];
    private int _limit = PageSize;
    private bool _updating;
    private MessageInfo? _open;

    public MailFolderKind Folder { get; private set; }

    private MailStore Store => _shell.State.Store;

    public MailView(MainWindow shell)
    {
        _shell = shell;
        InitializeComponent();
        List.ItemsSource = _rows;
        Body.LinkClicked += OnLink;
        Body.ImagesBlocked += () => ImagesBar.Show(true);
    }

    public void Open(MailFolderKind folder)
    {
        Folder = folder;
        var own = Store.GetOwnFolders().FirstOrDefault(f => f.Id == folder);
        FolderBar.Show(own != null);
        FolderName.Text = own?.Name;
        FolderName.ToolTip = own?.Name;
        _limit = PageSize;
        if (SearchBox.Text != "")
            SearchBox.Text = "";
        _rows.Clear();
        ShowMessage(null);
        Refresh();
        if (_rows.Count > 0)
            List.ScrollIntoView(_rows[0]);
    }

    /// <summary>Gleicht die Liste an, ohne dass sie beim Lesen springt.</summary>
    public void Refresh()
    {
        var fresh = Store.ListMessages(Folder, SearchBox.Text, _limit).Select(i => new MailRow(i)).ToList();
        _updating = true;
        for (var i = 0; i < fresh.Count; i++)
        {
            var at = -1;
            for (var j = i; j < _rows.Count; j++)
                if (_rows[j].Info.Id == fresh[i].Info.Id)
                {
                    at = j;
                    break;
                }
            if (at < 0)
                _rows.Insert(i, fresh[i]);
            else
            {
                for (; at > i; at--)
                    _rows.RemoveAt(i);
                if (_rows[i] != fresh[i])
                    _rows[i] = fresh[i];
            }
        }
        while (_rows.Count > fresh.Count)
            _rows.RemoveAt(_rows.Count - 1);
        List.SelectedItem = _open == null ? null : _rows.FirstOrDefault(r => r.Info.Id == _open.Id);
        _updating = false;

        MoreButton.Show(fresh.Count == _limit);
        EmptyText.Text = Texts.Get(SearchBox.Text == "" ? "List_Empty" : "List_NothingFound");
        EmptyText.Show(fresh.Count == 0);
        // Auf einem anderen Gerät gelöscht oder verschoben.
        if (_open != null && Store.GetInfo(_open.Id)?.Folder != Folder)
            ShowMessage(null);
        UpdateBar();
    }

    /// <summary>Bei wenig Platz ist entweder die Liste oder die E-Mail zu sehen, nie beides gequetscht.</summary>
    public void UpdateLayoutMode()
    {
        var wide = _shell.EffectiveWidth >= WideFrom;
        ListPane.Show(wide || _open == null);
        ReaderPane.Show(wide || _open != null);
        ListColumn.Width = wide ? new GridLength(_shell.EffectiveWidth >= 1500 ? 480 : 400) : _open == null ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ReaderColumn.Width = wide || _open != null ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        BackButton.Show(!wide && _open != null);
        NewButton.Show(wide || _open == null);
        FetchButton.Show(wide || _open == null);
        BarLine.Show(wide);
        BlockButton.Content = Texts.Get(wide ? "Bar_Block" : "Bar_BlockShort");
        Body.Scale = _shell.State.Scale;
        UpdateBar();
    }

    private void UpdateBar()
    {
        var open = _open != null;
        var narrowList = BackButton.Visibility != Visibility.Visible && ReaderPane.Visibility != Visibility.Visible;
        var draft = Folder == MailFolderKind.Drafts;
        EditButton.Show(draft && !narrowList);
        foreach (var b in new[] { ReplyButton, ForwardButton })
            b.Show(!draft && !narrowList && Folder is not (MailFolderKind.Junk or MailFolderKind.Trash));
        ReplyAllButton.Show(ReplyButton.Visibility == Visibility.Visible && _others);
        PrintButton.Show(!draft && !narrowList && Folder != MailFolderKind.Junk);
        RestoreButton.Show(Folder == MailFolderKind.Trash && !narrowList);
        NotJunkButton.Show(Folder == MailFolderKind.Junk && !narrowList);
        JunkButton.Show((Folder == MailFolderKind.Inbox || Folder.IsOwn()) && !narrowList);
        BlockButton.Show(JunkButton.Visibility == Visibility.Visible);
        MoveButton.Show((Folder is MailFolderKind.Inbox or MailFolderKind.Sent || Folder.IsOwn()) && !narrowList && Store.GetOwnFolders().Count > 0);
        MoveButton.IsEnabled = open && MoveTargets().Any(t => t.Folder != Folder);
        DeleteButton.Show(!narrowList);
        EmptyButton.Show(Folder is MailFolderKind.Trash or MailFolderKind.Junk && (narrowList || BackButton.Visibility != Visibility.Visible));
        EmptyButton.IsEnabled = _rows.Count > 0 && SearchBox.Text == "";
        foreach (var b in new[] { EditButton, ReplyButton, ReplyAllButton, ForwardButton, PrintButton, RestoreButton, NotJunkButton, JunkButton, DeleteButton })
            b.IsEnabled = open;
        // Die eigene Adresse wird gern gefälscht; gesperrt träfe es auch E-Mails an sich selbst.
        BlockButton.IsEnabled = open && _open!.FromAddress != "" && !_fromMe;
    }

    // ---- E-Mail anzeigen ----

    private bool _others;
    private bool _fromMe;
    private bool _doubtful;
    private string? _bank;

    private void ShowMessage(MessageInfo? info)
    {
        _open = info;
        _others = false;
        foreach (var part in new UIElement[] { Header, Body })
            part.Show(info != null);
        PickHint.Show(info == null);
        JunkWarning.Show(info?.Folder == MailFolderKind.Junk);
        SenderBar.Show(false);
        _doubtful = false;
        ImagesBar.Show(false);
        AttachmentScroll.Show(false);
        if (info == null)
            Body.Clear();
        else if (Store.GetMessage(info.Id) is { } message)
        {
            var row = new MailRow(info);
            SubjectText.Text = row.Subject;
            FromLabel.Text = Texts.Get("From");
            FromText.Text = info.FromName != "" ? info.FromName : info.FromAddress;
            FromAddress.Text = info.FromName != "" ? $"<{info.FromAddress}>" : "";
            ToText.Text = Texts.Get("To") + " " + info.To;
            DateText.Text = Texts.Date(info.Date, "ddd, d. MMMM yyyy, HH:mm");
            var attachments = MessageText.Attachments(message).Select(p => new AttachmentRow(MessageText.AttachmentName(p), p)).ToList();
            AttachmentList.ItemsSource = attachments;
            AttachmentScroll.Show(attachments.Count > 0);
            AttachmentScroll.ScrollToTop();
            var own = Store.GetAccounts().Select(a => a.Address).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _others = message.To.Mailboxes.Concat(message.Cc.Mailboxes).Any(m => !own.Contains(m.Address));
            if (info.Folder == MailFolderKind.Sent)
                _others = message.Cc.Count > 0;
            _fromMe = own.Contains(info.FromAddress);
            if ((info.Folder is MailFolderKind.Inbox or MailFolderKind.Trash || info.Folder.IsOwn())
                && SenderCheck.Check(message, Store.GetContacts(), own, Store.GetSenderRule(info.FromAddress), Store.GetSafeDomains(),
                    Store.GetAccounts().FirstOrDefault(a => a.Id == info.AccountId)?.Incoming.Host ?? "") is { } note)
                ShowSender(note);
            Body.Show(message, allowImages: false);
        }
        UpdateLayoutMode();
    }

    private void ShowSender(SenderNote note)
    {
        _doubtful = note.Level >= SenderLevel.OtherBank;
        var (title, icon, color, tint) = note.Level switch
        {
            SenderLevel.Confirmed => (Texts.Get("Sender_YourBank", note.Bank!), "shield-check", "Green", "GreenTint"),
            SenderLevel.Unchecked => (Texts.Get("Sender_UncheckedTitle"), "info", "Soft", "Tint"),
            SenderLevel.OtherBank => (Texts.Get("Sender_OtherBankTitle", note.Bank!), "triangle-alert", "Amber", "AmberTint"),
            _ => (Texts.Get("Sender_Title"), "triangle-alert", "Red", "RedTint"),
        };
        SenderTitle.Text = title;
        SenderText.Text = note.Text;
        SenderIcon.Kind = icon;
        SenderIcon.Foreground = (Brush)FindResource(color);
        SenderBar.Background = (Brush)FindResource(tint);
        TrustButton.Show(note.CanTrust);
        _bank = note.Bank;
        CustomerButton.Show(note.Level == SenderLevel.OtherBank);
        BanksButton.Show(note is { Level: SenderLevel.False, Bank: not null } && !Store.GetSafeDomains().Any(d => d.IsBank));
        SenderBar.Show(true);
    }

    private void OnSelect(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || List.SelectedItem is not MailRow row)
            return;
        if (!row.Info.IsRead)
        {
            Store.SetRead(row.Info.Id, true);
            _shell.State.FetchSoon();
        }
        ShowMessage(row.Info with { IsRead = true });
        // Den fetten Text erst nach dem Klick ändern, sonst verliert die Liste die Auswahl.
        Dispatcher.BeginInvoke(() => _shell.State.NotifyMailChanged());
    }

    private void OnShowImages(object sender, RoutedEventArgs e)
    {
        if (_open == null || Store.GetMessage(_open.Id) is not { } message)
            return;
        ImagesBar.Show(false);
        Body.Show(message, allowImages: true);
    }

    private void OnLink(MailLink link)
    {
        if (link.Target.Scheme == "mailto")
        {
            var address = Uri.UnescapeDataString(link.Target.AbsoluteUri["mailto:".Length..].Split('?')[0]);
            if (_open != null)
                _shell.ComposeNew(address, _open.AccountId);
            return;
        }
        var url = link.Target.AbsoluteUri;
        var target = link.Target.Host + "\n\n" + (url.Length > 200 ? url[..200] + " …" : url);
        var suspicious = link.IsMisleading || Folder == MailFolderKind.Junk || _doubtful;
        if (MessageWindow.Ask(Texts.Get("Link_Title"), Texts.Get(link.IsMisleading ? "Link_Misleading" : "Link_Text", target) + "\n\n" + Texts.Get("Link_Tip"),
                Texts.Get(suspicious ? "Link_OpenAnyway" : "Link_Open"), suspicious))
            AppState.OpenPage(url);
    }

    // ---- Anhänge ----

    private void OnOpenAttachment(object sender, RoutedEventArgs e)
    {
        var row = (AttachmentRow)((FrameworkElement)sender).DataContext;
        if (Refuse(row))
            return;
        try
        {
            Process.Start(new ProcessStartInfo(AppState.WriteTemp(row.Name, MessageText.Content(row.Part))) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            _shell.ShowProblem(ex);
        }
    }

    private void OnSaveAttachment(object sender, RoutedEventArgs e)
    {
        var row = (AttachmentRow)((FrameworkElement)sender).DataContext;
        if (Refuse(row))
            return;
        var dialog = new SaveFileDialog { FileName = row.Name, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        if (dialog.ShowDialog(_shell) != true)
            return;
        try
        {
            AppState.WriteFromInternet(dialog.FileName, MessageText.Content(row.Part));
            _shell.Notice(Texts.Get("Reader_Saved", Path.GetFileName(dialog.FileName)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _shell.ShowProblem(ex);
        }
    }

    private static bool Refuse(AttachmentRow row)
    {
        if (!MessageText.IsDangerous(row.Name))
            return false;
        MessageWindow.Show(Texts.Get("Problem_Title"), Texts.Get("Reader_Dangerous", row.Name), "triangle-alert");
        return true;
    }

    // ---- Werkzeugleiste ----

    private void OnBack(object sender, RoutedEventArgs e) => CloseMessage();

    private void CloseMessage()
    {
        ShowMessage(null);
        Refresh();
    }

    private void OnNew(object sender, RoutedEventArgs e) => _shell.ComposeNew();
    private void OnFetch(object sender, RoutedEventArgs e) => _ = _shell.State.FetchAsync();
    private void OnEdit(object sender, RoutedEventArgs e) => _shell.Compose(_shell.State.Composer.OpenDraft(_open!.Id));
    private void OnReply(object sender, RoutedEventArgs e) => _shell.Compose(_shell.State.Composer.Reply(_open!.Id, false));
    private void OnReplyAll(object sender, RoutedEventArgs e) => _shell.Compose(_shell.State.Composer.Reply(_open!.Id, true));
    private void OnForward(object sender, RoutedEventArgs e) => _shell.Compose(_shell.State.Composer.Forward(_open!.Id));

    private void OnPrint(object sender, RoutedEventArgs e)
    {
        if (_open != null && Store.GetMessage(_open.Id) is { } message)
            Body.Print(_shell, message);
    }

    private void OnRestore(object sender, RoutedEventArgs e) => MoveOpen(MailFolderKind.Inbox);

    private void OnNotJunk(object sender, RoutedEventArgs e)
    {
        var address = _open!.FromAddress;
        // Sonst käme die nächste E-Mail wieder hierher.
        var blocked = Store.GetSenderRule(address) == SenderRule.Blocked;
        if (blocked)
            Store.SetSenderRule(address, null);
        MoveOpen(MailFolderKind.Inbox);
        if (blocked)
            _shell.Notice(Texts.Get("Sender_Unblocked", address));
    }

    private void OnFolders(object sender, RoutedEventArgs e) => _shell.ShowFolders();

    /// <summary>Nur Ordner desselben Kontos, denn verschoben wird auf dem Server.</summary>
    private List<MoveTarget> MoveTargets() =>
    [
        .. Folder == MailFolderKind.Sent ? [] : new[] { new MoveTarget(MailFolderKind.Inbox, Texts.Get("Folder_Inbox")) },
        .. Store.GetOwnFolders().Where(f => f.AccountId == _open?.AccountId).Select(f => new MoveTarget(f.Id, f.Name)),
    ];

    private void OnMove(object sender, RoutedEventArgs e)
    {
        var id = _open?.Id;
        var target = FolderPicker.Pick(_shell, [.. MoveTargets().Where(t => t.Folder != Folder)]);
        // Während der Frage kann der Abgleich die E-Mail oder den Ordner entfernt haben.
        if (target != null && _open?.Id == id && MoveTargets().Contains(target))
            MoveOpen(target.Folder, Texts.Get("Move_Done", target.Name));
    }

    private void OnJunk(object sender, RoutedEventArgs e) => MoveOpen(MailFolderKind.Junk, Texts.Get("Junk_Moved"));

    private void OnBlock(object sender, RoutedEventArgs e)
    {
        var address = _open!.FromAddress;
        var before = Store.GetSenderRule(address);
        Store.SetSenderRule(address, SenderRule.Blocked);
        MoveOpen(MailFolderKind.Junk, Texts.Get("Sender_Blocked", address), () => Store.SetSenderRule(address, before));
    }

    private void OnTrust(object sender, RoutedEventArgs e)
    {
        Store.SetSenderRule(_open!.FromAddress, SenderRule.Trusted);
        ShowMessage(_open);
    }

    private void OnCustomer(object sender, RoutedEventArgs e)
    {
        var id = _open!.Id;
        if (SenderCheck.KnownBanks.FirstOrDefault(b => b.Name == _bank) is not { } bank
            || !MessageWindow.Ask(Texts.Get("Bank_AddTitle"), Texts.Get("Bank_AddText", bank.Name), Texts.Get("Bank_AddYes")))
            return;
        Store.SaveSafeDomain(bank);
        // Während der Frage kann der Abgleich die E-Mail entfernt haben.
        if (_open?.Id == id)
            ShowMessage(_open);
    }

    private void OnEnterBanks(object sender, RoutedEventArgs e) => _shell.ShowBanks();

    private void OnDelete(object sender, RoutedEventArgs e) => DeleteOpen();

    /// <param name="notice">Meldung mit „Rückgängig“; null = keine.</param>
    private void MoveOpen(MailFolderKind target, string? notice = null, Action? undo = null)
    {
        if (_open is not { } info)
            return;
        Store.Move(info.Id, target);
        AfterChange();
        if (notice == null)
            return;
        _shell.Notice(notice, Texts.Get("Trash_Undo"), () =>
        {
            undo?.Invoke();
            Store.Move(info.Id, info.Folder);
            AfterChange();
        });
    }

    private void DeleteOpen()
    {
        if (_open is not { } info)
            return;
        if (Folder != MailFolderKind.Trash)
        {
            MoveOpen(MailFolderKind.Trash, Texts.Get("Trash_Moved"));
            return;
        }
        if (!MessageWindow.Ask(Texts.Get("Trash_ForeverTitle"), Texts.Get("Trash_ForeverText"), Texts.Get("Trash_ForeverYes"), danger: true))
            return;
        Store.DeleteForever(info.Id);
        AfterChange();
    }

    private void OnEmpty(object sender, RoutedEventArgs e)
    {
        if (!MessageWindow.Ask(Texts.Get("Trash_ForeverTitle"), Texts.Get("Trash_EmptyText", Store.Count(Folder)), Texts.Get("Trash_ForeverYes"), danger: true))
            return;
        Store.EmptyFolder(Folder);
        AfterChange();
    }

    private void AfterChange()
    {
        ShowMessage(null);
        _shell.State.NotifyMailChanged();
        _shell.State.FetchSoon();
    }

    // ---- Suche ----

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Show(SearchBox.Text == "");
        ClearSearch.Show(SearchBox.Text != "");
        _limit = PageSize;
        if (IsLoaded)
            Refresh();
    }

    private void OnClearSearch(object sender, RoutedEventArgs e) => SearchBox.Text = "";

    private void OnMore(object sender, RoutedEventArgs e)
    {
        _limit += PageSize;
        Refresh();
    }

    public bool HandleKey(KeyEventArgs e)
    {
        if (e.OriginalSource is TextBox)
            return false;
        switch (e.Key)
        {
            case Key.Delete when _open != null:
                DeleteOpen();
                return true;
            case Key.Escape when BackButton.Visibility == Visibility.Visible:
                CloseMessage();
                return true;
            case Key.P when _open != null && Keyboard.Modifiers == ModifierKeys.Control:
                OnPrint(this, new RoutedEventArgs());
                return true;
            default:
                return false;
        }
    }
}
