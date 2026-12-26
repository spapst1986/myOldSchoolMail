using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Threading;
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
        _files = new(draft.Attachments.Select(a => new AttachedFile(a)));
        BodyBox.ImageRejected += image => _files.Add(new(image));
        BodyBox.Load(draft.Rich ?? RichText.FromPlain(draft.Body));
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
                BodyBox.CaretPosition = BodyBox.Document.ContentStart;
            }
        };
    }

    private Draft Current()
    {
        var text = BodyBox.Read();
        return (_start ?? new Draft()) with
        {
            AccountId = ((Account)FromBox.SelectedItem).Id,
            To = ToBox.Text,
            Cc = CcBox.Text,
            Subject = SubjectBox.Text,
            Body = text.ToPlain(),
            Rich = text.IsPlain ? null : text,
            Attachments = [.. _files.Select(f => f.File)],
        };
    }

    private static bool SameContent(Draft a, Draft b) => a.To == b.To && a.Cc == b.Cc && a.Subject == b.Subject && a.Body == b.Body && a.Rich?.ToHtml() == b.Rich?.ToHtml()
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
        if (TooLarge(Current().Size + dialog.FileNames.Sum(f => new FileInfo(f).Length), "Problem_Title"))
            return;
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

    private static bool TooLarge(long size, string title)
    {
        if (size <= MailComposer.MaxAttachmentBytes)
            return false;
        MessageWindow.Show(Texts.Get(title), Texts.Get("Compose_TooLarge", Ui.Size(size), Ui.Size(MailComposer.MaxAttachmentBytes)), "triangle-alert");
        return true;
    }

    private void OnRemoveAttachment(object sender, RoutedEventArgs e) =>
        _files.Remove((AttachedFile)((FrameworkElement)sender).DataContext);

    // ---- Formatieren ----

    private void OnBodySelection(object sender, RoutedEventArgs e)
    {
        var text = BodyBox.Selection;
        BoldButton.IsChecked = text.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight weight && weight.ToOpenTypeWeight() >= 600;
        ItalicButton.IsChecked = text.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle style && style != FontStyles.Normal;
        UnderlineButton.IsChecked = text.GetPropertyValue(Inline.TextDecorationsProperty) is TextDecorationCollection { Count: > 0 };
        ListButton.IsChecked = text.Start.Paragraph?.Parent is ListItem;
        var isImage = BodyBox.SelectedImage != null;
        // Verdeckt statt entfernt, damit der Text beim Umschalten nicht springt.
        FormatBar.Visibility = isImage ? Visibility.Hidden : Visibility.Visible;
        ImageBar.Show(isImage);
    }

    /// <summary>
    /// Zuerst zurück in den Text: Ein Format ohne markierten Text gilt für das, was man als Nächstes tippt, und ginge beim Wechsel verloren.
    /// </summary>
    private void Apply(Action format)
    {
        BodyBox.Focus();
        format();
        OnBodySelection(BodyBox, new RoutedEventArgs());
    }

    private void OnBold(object sender, RoutedEventArgs e) => Apply(() => EditingCommands.ToggleBold.Execute(null, BodyBox));
    private void OnItalic(object sender, RoutedEventArgs e) => Apply(() => EditingCommands.ToggleItalic.Execute(null, BodyBox));
    private void OnUnderline(object sender, RoutedEventArgs e) => Apply(() => EditingCommands.ToggleUnderline.Execute(null, BodyBox));
    private void OnList(object sender, RoutedEventArgs e) => Apply(() => EditingCommands.ToggleBullets.Execute(null, BodyBox));

    private void OnSize(object sender, RoutedEventArgs e) => Choose((UIElement)sender,
        new[] { (TextSize.Small, "Size_Small"), (TextSize.Normal, "Size_Normal"), (TextSize.Large, "Size_Large"), (TextSize.Huge, "Size_Huge") }.Select(s =>
            (new MenuItem { Header = Texts.Get(s.Item2), FontSize = MailEditor.FontSizeOf(s.Item1) },
                TextElement.FontSizeProperty, (object)MailEditor.FontSizeOf(s.Item1))));

    private void OnColor(object sender, RoutedEventArgs e) => Choose((UIElement)sender,
        new[] { (TextColor.Ink, "Color_Black"), (TextColor.Red, "Color_Red"), (TextColor.Blue, "Color_Blue"), (TextColor.Green, "Color_Green") }.Select(c =>
            (new MenuItem { Header = Texts.Get(c.Item2), FontSize = 21, FontWeight = FontWeights.SemiBold, Foreground = BodyBox.BrushOf(c.Item1) },
                TextElement.ForegroundProperty, (object)BodyBox.BrushOf(c.Item1))));

    private void Choose(UIElement button, IEnumerable<(MenuItem Item, DependencyProperty Property, object Value)> choices)
    {
        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        foreach (var (item, property, value) in choices)
        {
            item.Padding = new Thickness(6, 8, 24, 8);
            // Erst wenn das Menü zu ist und den Fokus nicht mehr verschiebt.
            item.Click += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Apply(() => BodyBox.Selection.ApplyPropertyValue(property, value)));
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void OnInsertImage(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Filter = $"{Texts.Get("Format_ImageFiles")}|{Pictures.FileTypes}" };
        if (dialog.ShowDialog(_shell) != true)
            return;
        List<string> bad = [];
        Apply(() => bad = BodyBox.InsertFiles(dialog.FileNames));
        if (bad.Count > 0)
            MessageWindow.Show(Texts.Get("Problem_Title"), Texts.Get("Format_ImageBad", string.Join(", ", bad)), "triangle-alert");
    }

    private void OnImageSmaller(object sender, RoutedEventArgs e) => Apply(() => BodyBox.ResizeImage(larger: false));
    private void OnImageLarger(object sender, RoutedEventArgs e) => Apply(() => BodyBox.ResizeImage(larger: true));
    private void OnImageRemove(object sender, RoutedEventArgs e) => Apply(BodyBox.RemoveImage);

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
        if (TooLarge(draft.Size, "Compose_NotSentTitle"))
            return;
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
