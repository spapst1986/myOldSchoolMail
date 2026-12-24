using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Meldungen und Rückfragen in großer Schrift; das Windows-Meldungsfenster ist zu klein.</summary>
public partial class MessageWindow : Window
{
    private MessageWindow(string title, string text, string icon, string yes, string? no, bool danger)
    {
        InitializeComponent();
        Heading.Text = title;
        Message.Text = text;
        Symbol.Kind = icon;
        AutomationProperties.SetName(this, title + ". " + text);
        if (danger || icon == "triangle-alert")
            Symbol.Foreground = (Brush)FindResource("Red");
        Yes.Content = yes;
        if (danger)
            Yes.Style = (Style)FindResource("FilledRed");
        No.Content = no;
        No.Show(no != null);
        // Bei gefährlichen Schritten liegt die Eingabetaste auf „Abbrechen“.
        if (danger)
            No.IsDefault = true;
        else
            Yes.IsDefault = true;
        if (no == null)
            Yes.IsCancel = true;
        Loaded += (_, _) => (danger ? No : Yes).Focus();
    }

    private void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;

    public static void Show(string title, string text, string icon = "info") =>
        Open(new MessageWindow(title, text, icon, Texts.Get("Ok"), null, false));

    public static bool Ask(string title, string text, string yes, bool danger = false) =>
        Open(new MessageWindow(title, text, danger ? "triangle-alert" : "info", yes, Texts.Get("Cancel"), danger));

    private static bool Open(MessageWindow window)
    {
        if (Application.Current.MainWindow is { IsLoaded: true } main)
        {
            window.Owner = main;
            if (main is MainWindow m)
                window.Root.LayoutTransform = new ScaleTransform(m.State.Scale, m.State.Scale);
        }
        else
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return window.ShowDialog() == true;
    }
}
