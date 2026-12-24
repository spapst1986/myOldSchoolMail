using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using MimeKit;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>
/// Zeigt den Inhalt einer E-Mail: reinen Text direkt, HTML im Microsoft-Edge-Baustein (WebView2) ohne Skripte.
/// Fehlt WebView2 auf dem Rechner, erscheint auch HTML als Text.
/// </summary>
public sealed partial class MessageBody : Grid
{
    private readonly FlowDocumentScrollViewer _text = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        IsToolBarVisible = false,
        Focusable = true,
    };
    private WebView2? _web;
    private Task<bool>? _webReady;
    private HtmlView? _view;
    private bool _allowImages;
    private int _version;
    private double _scale = 1;

    public event Action<MailLink>? LinkClicked;
    public event Action? ImagesBlocked;

    public double Scale
    {
        get => _scale;
        set
        {
            _scale = value;
            if (_web?.CoreWebView2 != null)
                _web.ZoomFactor = value;
        }
    }

    public MessageBody()
    {
        Background = Brushes.White;
        Children.Add(_text);
    }

    public void Clear()
    {
        _version++;
        _view = null;
        _text.Document = null;
        _web?.Show(false);
    }

    public async void Show(MimeMessage message, bool allowImages)
    {
        Clear();
        var version = _version;
        if (string.IsNullOrWhiteSpace(message.HtmlBody) || !await (_webReady ??= StartWebAsync()))
        {
            if (version != _version)
                return;
            _text.Document = TextDocument(message, 20);
            _text.Show(true);
            return;
        }
        // Während WebView2 startete, wurde vielleicht schon eine andere E-Mail gewählt.
        if (version != _version)
            return;
        _allowImages = allowImages;
        _view = HtmlView.Create(message, allowImages);
        if (_view.HasBlockedImages)
            ImagesBlocked?.Invoke();
        _text.Show(false);
        var web = _web!;
        web.Show(true);
        web.ZoomFactor = _scale;
        web.CoreWebView2.Navigate(HtmlView.Origin + "mail/" + version);
    }

    private async Task<bool> StartWebAsync()
    {
        try
        {
            _web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.White };
            Children.Add(_web);
            var data = Path.Combine(((MainWindow)Application.Current.MainWindow).State.Folder, "WebView2");
            await _web.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, data));
            var core = _web.CoreWebView2!;
            core.Settings.IsScriptEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.IsWebMessageEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnRequest;
            core.NavigationStarting += OnNavigate;
            core.NewWindowRequested += (_, e) => { e.Handled = true; Follow(e.Uri); };
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            return true;
        }
        catch (Exception)
        {
            // Jeder Fehler hier heißt: WebView2 ist nicht nutzbar. Die Textansicht funktioniert immer.
            if (_web != null)
                Children.Remove(_web);
            _web = null;
            return false;
        }
    }

    private void OnRequest(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var environment = _web!.CoreWebView2!.Environment;
        if (!e.Request.Uri.StartsWith(HtmlView.Origin, StringComparison.Ordinal))
        {
            if (!_allowImages || e.ResourceContext != CoreWebView2WebResourceContext.Image)
                e.Response = environment.CreateWebResourceResponse(null, 403, "Blocked", "");
            return;
        }
        var path = e.Request.Uri[HtmlView.Origin.Length..];
        if (_view is { } view && path.StartsWith("mail/"))
            e.Response = environment.CreateWebResourceResponse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(view.Html)), 200, "OK",
                "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
        else if (_view != null && path.StartsWith("bild/") && int.TryParse(path[5..], out var n) && n < _view.Images.Count)
            e.Response = environment.CreateWebResourceResponse(new MemoryStream(_view.Images[n].Data), 200, "OK",
                $"Content-Type: {_view.Images[n].ContentType}\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store");
        else
            e.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", "");
    }

    private void OnNavigate(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (e.Uri == HtmlView.Origin + "mail/" + _version || e.Uri.StartsWith(HtmlView.Origin + "mail/" + _version + "#"))
            return;
        e.Cancel = true;
        Follow(e.Uri);
    }

    private void Follow(string uri)
    {
        const string prefix = HtmlView.Origin + "link/";
        if (_view != null && uri.StartsWith(prefix) && int.TryParse(uri[prefix.Length..], out var n) && n < _view.Links.Count)
        {
            var link = _view.Links[n];
            // Nicht aus dem Ereignis heraus ein Fenster öffnen, das blockiert WebView2.
            Dispatcher.BeginInvoke(() => LinkClicked?.Invoke(link));
        }
    }

    // ---- Textansicht ----

    private FlowDocument TextDocument(MimeMessage message, double size)
    {
        var text = MessageText.PlainText(message);
        if (text == "")
            text = Texts.Get("Reader_NoText");
        var document = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = size,
            LineHeight = size * 1.45,
            PagePadding = new Thickness(20, 16, 20, 16),
            TextAlignment = TextAlignment.Left,
            Foreground = (Brush)FindResource("Ink"),
        };
        foreach (var block in text.Split("\n\n"))
        {
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, size * 0.7) };
            var quoted = block.TrimStart().StartsWith('>');
            if (quoted)
                paragraph.Foreground = (Brush)FindResource("Soft");
            AddWithLinks(paragraph.Inlines, block);
            document.Blocks.Add(paragraph);
        }
        return document;
    }

    private void AddWithLinks(InlineCollection inlines, string text)
    {
        var from = 0;
        foreach (Match m in LinkInText().Matches(text))
        {
            var shown = m.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', '"', '\'');
            var target = shown.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + shown
                : shown.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? shown : "mailto:" + shown;
            if (!Uri.TryCreate(target, UriKind.Absolute, out var uri))
                continue;
            inlines.Add(new Run(text[from..m.Index]));
            var link = new Hyperlink(new Run(shown)) { Foreground = (Brush)FindResource("Blue"), Focusable = true };
            link.Click += (_, _) => LinkClicked?.Invoke(new MailLink(uri, false));
            inlines.Add(link);
            from = m.Index + shown.Length;
        }
        inlines.Add(new Run(text[from..]));
    }

    [GeneratedRegex(@"\b(https?://|www\.)[^\s<>""]+|\b[\w.+-]+@[\w-]+(\.[\w-]+)+", RegexOptions.IgnoreCase)]
    private static partial Regex LinkInText();

    // ---- Drucken ----

    public void Print(MimeMessage message)
    {
        if (_view != null && _web?.CoreWebView2 is { } core)
        {
            core.ShowPrintUI(CoreWebView2PrintDialogKind.System);
            return;
        }
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
            return;
        var document = TextDocument(message, 16);
        var header = new Paragraph { Margin = new Thickness(0, 0, 0, 16), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 8) };
        header.Inlines.Add(new Bold(new Run(MessageText.OneLine(message.Subject))));
        foreach (var line in new[]
                 {
                     Texts.Get("From") + " " + message.From,
                     Texts.Get("To") + " " + message.To,
                     message.Date.ToLocalTime().ToString("f", Texts.German),
                 })
        {
            header.Inlines.Add(new LineBreak());
            header.Inlines.Add(new Run(line));
        }
        document.Blocks.InsertBefore(document.Blocks.FirstBlock, header);
        document.PageWidth = dialog.PrintableAreaWidth;
        document.PageHeight = dialog.PrintableAreaHeight;
        document.ColumnWidth = double.PositiveInfinity;
        document.PagePadding = new Thickness(60);
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, MessageText.OneLine(message.Subject));
    }
}
