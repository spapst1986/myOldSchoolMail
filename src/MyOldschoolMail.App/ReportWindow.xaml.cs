using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Fehler melden: Der Benutzer sieht alles, was in der Meldung steht, bevor sich GitHub öffnet.</summary>
public partial class ReportWindow : Window
{
    private readonly BitmapSource _shot;

    public ReportWindow(MainWindow owner)
    {
        // Das Bild entsteht vor dem Öffnen und zeigt die Seite, auf der etwas nicht stimmt.
        _shot = Capture(owner);
        Owner = owner;
        InitializeComponent();
        var scale = owner.State.Scale;
        Root.LayoutTransform = new ScaleTransform(scale, scale);
        Root.MaxHeight = (SystemParameters.WorkArea.Height - 90) / scale;
        Root.Width = Math.Min(Root.Width, (SystemParameters.WorkArea.Width - 100) / scale);
        Shot.Source = _shot;
        DetailsBox.Text = Details(owner.State);
        Loaded += (_, _) => WhatBox.Focus();
        // Mit dem Bild wird das Fenster höher; die Schaltflächen dürfen nicht aus dem Bildschirm rutschen.
        SizeChanged += (_, _) => Top = Math.Max(SystemParameters.WorkArea.Top, Math.Min(Top, SystemParameters.WorkArea.Bottom - ActualHeight));
    }

    private static string Details(AppState state)
    {
        var lines = new List<string>
        {
            $"myOldSchoolMail {AboutWindow.Version}{(StorePackage.IsActive ? " (Microsoft Store)" : "")}, {Texts.Language}, {RuntimeInformation.OSDescription.Trim()}",
        };
        if (state.Problem is { } problem)
            lines.Add(BugReport.Redact(problem.Message));
        try
        {
            if (BugReport.LastError(Path.Combine(state.Folder, App.LogName)) is { } error)
                lines.Add(error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Dann eben ohne Protokoll.
        }
        return string.Join("\n", lines);
    }

    private static BitmapSource Capture(MainWindow window)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        var content = (FrameworkElement)window.Content;
        var area = new Rect(0, 0, window.ActualWidth, window.ActualHeight);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, area);
            dc.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, area);
        }
        var bitmap = new RenderTargetBitmap(Math.Max(1, (int)(area.Width * dpi.DpiScaleX)), Math.Max(1, (int)(area.Height * dpi.DpiScaleY)),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private void OnShot(object sender, RoutedEventArgs e) => ShotPanel.Show(ShotBox.IsChecked == true);

    private void OnGo(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(WhatBox.Text))
        {
            MessageWindow.Show(Texts.Get("Report_Title"), Texts.Get("Report_NeedText"));
            WhatBox.Focus();
            return;
        }
        var withShot = ShotBox.IsChecked == true;
        try
        {
            if (withShot)
                Clipboard.SetImage(_shot);
        }
        catch (ExternalException)
        {
            // Ein anderes Programm hält gerade die Zwischenablage fest.
            MessageWindow.Show(Texts.Get("Report_Title"), Texts.Get("Report_NoClipboard"), "triangle-alert");
            return;
        }
        AppState.OpenPage(BugReport.Url(WhatBox.Text, DetailsBox.Text, withShot).AbsoluteUri);
        DialogResult = true;
    }
}
