using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;

namespace MyOldschoolMail.App;

/// <param name="Pages">Die ersten Seiten als Bilder.</param>
/// <param name="Total">So viele Seiten werden gedruckt.</param>
/// <param name="Pdf">Statt der Bilder eine PDF-Datei, die Edge anzeigt.</param>
public sealed record PrintPreview(IReadOnlyList<ImageSource> Pages, int Total, string? Pdf = null);

public enum PrintResult
{
    Sent,
    PrinterUnavailable,

    /// <summary>Weiter geht es im Druckfenster von Windows.</summary>
    WindowsDialog,
}

/// <summary>Etwas zum Drucken: zuerst als Seitenansicht, dann auf Papier.</summary>
public abstract class PrintJob(string title)
{
    /// <summary>Jede Seite ist ein großes Bild im Speicher.</summary>
    protected const int MaxPreviewPages = 20;
    protected const int PreviewWidth = 1200;

    protected string Title { get; } = title;

    public abstract Task<PrintPreview> PreviewAsync(Size size);

    public abstract Task<PrintResult> PrintAsync(PrintQueue queue, int copies);
}

/// <summary>Text-E-Mails und Sudokus.</summary>
public sealed class DocumentPrintJob(string title, Func<Size, IDocumentPaginatorSource> create) : PrintJob(title)
{
    public override Task<PrintPreview> PreviewAsync(Size size)
    {
        var paginator = create(size).DocumentPaginator;
        paginator.ComputePageCount();
        var pages = new List<ImageSource>();
        for (var i = 0; i < Math.Min(paginator.PageCount, MaxPreviewPages); i++)
        {
            using var page = paginator.GetPage(i);
            var zoom = PreviewWidth / size.Width;
            var image = new RenderTargetBitmap(PreviewWidth, (int)(size.Height * zoom), 96 * zoom, 96 * zoom, PixelFormats.Pbgra32);
            image.Render(page.Visual);
            image.Freeze();
            pages.Add(image);
        }
        return Task.FromResult(new PrintPreview(pages, paginator.PageCount));
    }

    public override Task<PrintResult> PrintAsync(PrintQueue queue, int copies)
    {
        var dialog = new PrintDialog { PrintQueue = queue };
        dialog.PrintTicket.CopyCount = copies;
        var size = new Size(dialog.PrintableAreaWidth, dialog.PrintableAreaHeight);
        dialog.PrintDocument(create(size).DocumentPaginator, Title);
        return Task.FromResult(PrintResult.Sent);
    }
}

/// <summary>Gestaltete E-Mails druckt Edge; die Seitenansicht ist dasselbe als PDF-Datei.</summary>
public sealed class WebPrintJob(string title, CoreWebView2 core) : PrintJob(title)
{
    public CoreWebView2Environment Environment => core.Environment;

    private CoreWebView2PrintSettings Settings()
    {
        var settings = core.Environment.CreatePrintSettings();
        settings.ShouldPrintHeaderAndFooter = false;
        settings.ShouldPrintBackgrounds = true;
        return settings;
    }

    public override async Task<PrintPreview> PreviewAsync(Size size)
    {
        var settings = Settings();
        settings.PageWidth = size.Width / 96;
        settings.PageHeight = size.Height / 96;
        var file = AppState.TempFile("Seitenansicht.pdf");
        if (!await core.PrintToPdfAsync(file, settings))
            throw new IOException();
        return new([], 0, file);
    }

    public override async Task<PrintResult> PrintAsync(PrintQueue queue, int copies)
    {
        var settings = Settings();
        settings.PrinterName = queue.FullName;
        settings.Copies = copies;
        try
        {
            switch (await core.PrintAsync(settings))
            {
                case CoreWebView2PrintStatus.Succeeded:
                    return PrintResult.Sent;
                case CoreWebView2PrintStatus.PrinterUnavailable:
                    return PrintResult.PrinterUnavailable;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or System.Runtime.InteropServices.COMException)
        {
            // Etwa weil Edge mit den Angaben des Druckers nichts anfangen kann.
        }
        core.ShowPrintUI(CoreWebView2PrintDialogKind.System);
        return PrintResult.WindowsDialog;
    }
}
