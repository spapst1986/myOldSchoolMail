using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>
/// Seitenansicht mit Druckerwahl. Das Druckfenster von Windows 11 zeigt für Programme wie dieses keine Vorschau,
/// sondern nur „Diese App unterstützt keine Seitenansicht“.
/// </summary>
public partial class PrintWindow : Window
{
    private const int MaxCopies = 20;
    private static readonly Size A4 = new(793.7, 1122.5);

    private readonly MainWindow _shell;
    private readonly PrintJob _job;
    private int _copies = 1;
    private int _version;
    private WebView2? _pdf;
    private Task _previewing = Task.CompletedTask;

    private PrintWindow(MainWindow shell, PrintJob job)
    {
        _shell = shell;
        _job = job;
        InitializeComponent();
        Owner = shell;
        Width = Math.Min(1150, SystemParameters.WorkArea.Width * 0.94);
        Height = SystemParameters.WorkArea.Height * 0.94;
        // Nur die Bedienung wächst mit der Schriftgröße, die Seiten nutzen ohnehin den ganzen Platz.
        Panel.LayoutTransform = new ScaleTransform(shell.State.Scale, shell.State.Scale);
        ShowCopies();
        Loaded += (_, _) => FindPrinters();
        Closed += (_, _) => { _version++; ClosePdf(); };
    }

    public static void Show(MainWindow shell, PrintJob job)
    {
        if (new PrintWindow(shell, job).ShowDialog() == true)
            shell.Notice(Texts.Get("Print_Sent"));
    }

    private void FindPrinters()
    {
        try
        {
            using var server = new LocalPrintServer();
            var queues = server.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections])
                .OrderBy(q => q.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            PrinterBox.ItemsSource = queues;
            string? standard = null;
            try
            {
                standard = LocalPrintServer.GetDefaultPrintQueue()?.FullName;
            }
            catch (PrintSystemException)
            {
                // Es gibt nicht immer einen Standarddrucker.
            }
            PrinterBox.SelectedItem = queues.FirstOrDefault(q => q.FullName == standard) ?? queues.FirstOrDefault();
        }
        catch (Exception ex) when (ex is PrintSystemException or System.ComponentModel.Win32Exception)
        {
            PrinterBox.ItemsSource = null;
        }
        if (PrinterBox.SelectedItem != null)
            return;
        PrinterBox.Show(false);
        NoPrinter.Show(true);
        ShowPages(A4);
    }

    private void OnPrinter(object sender, SelectionChangedEventArgs e)
    {
        if (PrinterBox.SelectedItem is PrintQueue queue)
            ShowPages(PageSize(queue));
    }

    private static Size PageSize(PrintQueue queue)
    {
        try
        {
            var dialog = new PrintDialog { PrintQueue = queue };
            if (dialog.PrintableAreaWidth > 100 && dialog.PrintableAreaHeight > 100)
                return new(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
        }
        catch (PrintSystemException)
        {
            // Manche Druckertreiber verraten ihr Papier nicht.
        }
        return A4;
    }

    private async void ShowPages(Size size)
    {
        var version = ++_version;
        Info.Text = Texts.Get("Print_Preparing");
        Info.Show(true);
        Pages.ItemsSource = null;
        PagesText.Text = "";
        ClosePdf();
        PrintButton.IsEnabled = false;
        // Edge kann nur einen Auftrag nach dem anderen: Vorschau vor Vorschau und Vorschau vor dem Drucken.
        await _previewing.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (version != _version)
            return;
        try
        {
            var running = _job.PreviewAsync(size);
            _previewing = running;
            var preview = await running;
            if (version != _version)
                return;
            if (preview.Pdf != null)
                await ShowPdfAsync(preview.Pdf, version);
            if (version != _version)
                return;
            Pages.ItemsSource = preview.Pages;
            Info.Show(false);
            if (preview.Pdf == null)
                PagesText.Text = preview.Pages.Count < preview.Total
                ? Texts.Get("Print_Pages", preview.Pages.Count, preview.Total)
                : Texts.Get("Print_PageCount", preview.Total);
        }
        catch (Exception)
        {
            // Eine fehlende Vorschau darf das Drucken nicht verhindern.
            if (version == _version)
                NoPreview();
        }
        if (version == _version)
            PrintButton.IsEnabled = PrinterBox.SelectedItem != null;
    }

    private async Task ShowPdfAsync(string file, int version)
    {
        var web = _pdf = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.White };
        PdfPanel.Children.Add(web);
        PdfPanel.Show(true);
        await web.EnsureCoreWebView2Async(((WebPrintJob)_job).Environment);
        if (version != _version)
            return;
        var core = web.CoreWebView2!;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        var page = new Uri(file).AbsoluteUri + "#toolbar=0&view=FitH";
        // Links in der Seitenansicht führen nirgendwohin; die Warnung davor gibt es nur in der E-Mail.
        core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.Equals(page, StringComparison.OrdinalIgnoreCase);
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.DownloadStarting += (_, e) =>
        {
            // Edge kann so eingestellt sein, dass es PDF-Dateien nicht selbst anzeigt.
            e.Cancel = true;
            if (version == _version)
                NoPreview();
        };
        core.Navigate(page);
    }

    private void ClosePdf()
    {
        PdfPanel.Show(false);
        PdfPanel.Children.Clear();
        _pdf?.Dispose();
        _pdf = null;
    }

    private void NoPreview()
    {
        ClosePdf();
        Info.Text = Texts.Get("Print_NoPreview");
        Info.Show(true);
    }

    private void ShowCopies()
    {
        CopiesText.Text = _copies.ToString();
        LessButton.IsEnabled = _copies > 1;
        MoreButton.IsEnabled = _copies < MaxCopies;
    }

    private void OnLess(object sender, RoutedEventArgs e)
    {
        _copies--;
        ShowCopies();
    }

    private void OnMore(object sender, RoutedEventArgs e)
    {
        _copies++;
        ShowCopies();
    }

    private async void OnPrint(object sender, RoutedEventArgs e)
    {
        var queue = (PrintQueue)PrinterBox.SelectedItem;
        Root.IsEnabled = false;
        try
        {
            var result = await _job.PrintAsync(queue, _copies);
            if (result != PrintResult.PrinterUnavailable)
            {
                if (IsLoaded)
                    DialogResult = result == PrintResult.Sent;
                return;
            }
        }
        catch (Exception)
        {
            // Dieselbe Meldung wie unten; der Fehlertext von Windows hilft hier niemandem.
        }
        Root.IsEnabled = true;
        MessageWindow.Show(Texts.Get("Problem_Title"), Texts.Get("Print_Failed"), "triangle-alert");
    }
}
