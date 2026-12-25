using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using MimeKit;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

public sealed record AttachedFile(Attachment File)
{
    public string Label { get; } = $"{File.Name}  ({Ui.Size(File.Data.Length)})";
}

public partial class ComposeView : UserControl
{
    private readonly MainWindow _shell;
    private readonly Draft _start;
    private readonly ObservableCollection<AttachedFile> _files;
    private bool _done;

    public bool IsSending { get; private set; }

    public ComposeView(MainWindow shell, Draft draft)
    {
        _shell = shell;
        InitializeComponent();
        var accounts = shell.State.Store.GetAccounts();
        FromBox.ItemsSource = accounts;
        FromBox.SelectedItem = accounts.FirstOrDefault(a => a.Id == draft.AccountId) ?? accounts[0];
        FromLabel.Show(accounts.Count > 1);
        FromBox.Show(accounts.Count > 1);
        ToBox.Text = draft.To;
        CcBox.Text = draft.Cc;
        SubjectBox.Text = draft.Subject;
        BodyBox.Text = draft.Body.Replace("\n", "\r\n");
        _files = new(draft.Attachments.Select(a => new AttachedFile(a)));
        AttachmentList.ItemsSource = _files;
        ShowCc(draft.Cc != "");
        // Was beim Öffnen dasteht, ist noch nichts Geschriebenes.
        _start = Current() with { DraftRowId = draft.DraftRowId, InReplyTo = draft.InReplyTo, References = draft.References };
        Loaded += (_, _) =>
        {
            if (draft.To == "")
                ToBox.Focus();
            else
            {
                BodyBox.Focus();
                BodyBox.CaretIndex = 0;
            }
        };
    }

    private Draft Current() => (_start ?? new Draft()) with
    {
        AccountId = ((Account)FromBox.SelectedItem).Id,
        To = ToBox.Text,
        Cc = CcBox.Text,
        Subject = SubjectBox.Text,
        Body = BodyBox.Text.Replace("\r\n", "\n"),
        Attachments = [.. _files.Select(f => f.File)],
    };

    private static bool SameContent(Draft a, Draft b) => a.To == b.To && a.Cc == b.Cc && a.Subject == b.Subject && a.Body == b.Body
        && a.AccountId == b.AccountId && a.Attachments.SequenceEqual(b.Attachments);

    /// <summary>Beim Verlassen geht nichts verloren: Angefangenes landet ohne Rückfrage in den Entwürfen.</summary>
    public void Leave()
    {
        if (_done)
            return;
        _done = true;
        var draft = Current();
        if (draft.IsEmpty || SameContent(draft, _start))
            return;
        _shell.State.Composer.SaveDraft(draft);
        _shell.State.FetchSoon();
        _shell.Notice(Texts.Get("Compose_DraftSaved"));
    }

    private void OnBack(object sender, RoutedEventArgs e) => _shell.ShowMail();

    private void OnDiscard(object sender, RoutedEventArgs e)
    {
        var draft = Current();
        if ((!SameContent(draft, _start) || _start.DraftRowId != 0) && !draft.IsEmpty
            && !MessageWindow.Ask(Texts.Get("Compose_DiscardTitle"), Texts.Get("Compose_DiscardText"), Texts.Get("Compose_Discard"), danger: true))
            return;
        if (_start.DraftRowId != 0)
        {
            _shell.State.Store.DeleteForever(_start.DraftRowId);
            _shell.State.FetchSoon();
        }
        _done = true;
        _shell.ShowMail();
    }

    // ---- Empfänger ----

    private void ShowCc(bool show)
    {
        foreach (var e in new UIElement[] { CcLabel, CcBox, CcPick })
            e.Show(show);
        CcAdd.Visibility = show ? Visibility.Hidden : Visibility.Visible;
    }

    private void OnAddCc(object sender, RoutedEventArgs e)
    {
        ShowCc(true);
        CcBox.Focus();
    }

    private void OnPickTo(object sender, RoutedEventArgs e) => Pick(ToBox);
    private void OnPickCc(object sender, RoutedEventArgs e) => Pick(CcBox);

    private void Pick(TextBox box)
    {
        if (ContactPicker.Pick(_shell) is not { } contact)
            return;
        var text = box.Text.Trim().TrimEnd(';', ',');
        box.Text = (text == "" ? "" : text + "; ") + MailComposer.Format(contact.Name, contact.Address);
        box.CaretIndex = box.Text.Length;
        box.Focus();
    }

    // ---- Anhänge ----

    private void OnAttach(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true };
        if (dialog.ShowDialog(_shell) != true)
            return;
        // Erst die Größe prüfen: ein Video von mehreren Gigabyte soll nicht in den Speicher geladen werden.
        var size = _files.Sum(f => (long)f.File.Data.Length) + dialog.FileNames.Sum(f => new FileInfo(f).Length);
        if (size > MailComposer.MaxAttachmentBytes)
        {
            MessageWindow.Show(Texts.Get("Problem_Title"),
                Texts.Get("Compose_TooLarge", Ui.Size(size), Ui.Size(MailComposer.MaxAttachmentBytes)), "triangle-alert");
            return;
        }
        try
        {
            foreach (var path in dialog.FileNames)
                _files.Add(new(new Attachment(Path.GetFileName(path), MimeTypes.GetMimeType(path), File.ReadAllBytes(path))));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _shell.ShowProblem(ex);
        }
    }

    private void OnRemoveAttachment(object sender, RoutedEventArgs e) =>
        _files.Remove((AttachedFile)((FrameworkElement)sender).DataContext);

    // ---- Senden ----

    private async void OnSend(object sender, RoutedEventArgs e)
    {
        var draft = Current();
        var to = MailComposer.ParseAddresses(draft.To, out var badTo);
        MailComposer.ParseAddresses(draft.Cc, out var badCc);
        if ((badTo ?? badCc) is { } bad)
        {
            MessageWindow.Show(Texts.Get("Compose_NotSentTitle"), Texts.Get("Compose_BadAddress", bad), "triangle-alert");
            (badTo != null ? ToBox : CcBox).Focus();
            return;
        }
        if (to.Count == 0)
        {
            MessageWindow.Show(Texts.Get("Compose_NotSentTitle"), Texts.Get("Compose_NoRecipient"));
            ToBox.Focus();
            return;
        }
        if (draft.Attachments.Sum(a => (long)a.Data.Length) is var size && size > MailComposer.MaxAttachmentBytes)
        {
            MessageWindow.Show(Texts.Get("Compose_NotSentTitle"),
                Texts.Get("Compose_TooLarge", Ui.Size(size), Ui.Size(MailComposer.MaxAttachmentBytes)), "triangle-alert");
            return;
        }
        if (string.IsNullOrWhiteSpace(draft.Subject)
            && !MessageWindow.Ask(Texts.Get("Compose_NoSubjectTitle"), Texts.Get("Compose_NoSubjectText"), Texts.Get("Compose_Send")))
        {
            SubjectBox.Focus();
            return;
        }

        IsSending = true;
        Form.IsEnabled = false;
        SendingBar.Show(true);
        try
        {
            var state = _shell.State;
            var secret = await state.SecretForAsync((Account)FromBox.SelectedItem);
            await Task.Run(() => state.Composer.SendAsync(draft, secret));
            _done = true;
        }
        catch (Exception ex)
        {
            _shell.ShowProblem(ex, Texts.Get("Compose_NotSentTitle"));
        }
        finally
        {
            IsSending = false;
            Form.IsEnabled = true;
            SendingBar.Show(false);
        }
        if (!_done)
            return;
        _shell.ShowMail();
        _shell.Notice(Texts.Get("Compose_Sent"));
        _shell.State.FetchSoon();
    }
}
