using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Eigene Bilder für die Schnapskarten, einzeln oder aus einem Ordner.</summary>
public partial class CardPicturesWindow : Window
{
    private static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp"];
    private readonly MailStore _store;
    private readonly bool _german;

    public CardPicturesWindow(MainWindow owner, bool german)
    {
        _store = owner.State.Store;
        _german = german;
        InitializeComponent();
        Owner = owner;
        Height = Math.Min(760, SystemParameters.WorkArea.Height * 0.94);
        Root.LayoutTransform = new ScaleTransform(owner.State.Scale, owner.State.Scale);
        ShowCards();
    }

    private void ShowCards()
    {
        List.Children.Clear();
        for (var suit = 0; suit < Cards.Suits; suit++)
            for (var rank = Cards.Ace; rank >= Cards.Unter; rank--)
            {
                var card = Cards.Of(suit, rank);
                var name = CardFace.CardName(card, _german);
                var button = new Button { Content = new CardFace(104) { Card = card, German = _german }, Padding = new(6), Margin = new(0, 0, 10, 10), ToolTip = name };
                AutomationProperties.SetName(button, name);
                button.Click += (_, _) => Pick(card);
                List.Children.Add(button);
            }
        ClearButton.IsEnabled = CardPictures.Any(_german);
    }

    private void Pick(int card)
    {
        var dialog = new OpenFileDialog
        {
            Title = CardFace.CardName(card, _german),
            Filter = Texts.Get("CardPictures_Filter") + "|" + string.Join(';', Extensions.Select(e => "*" + e)),
        };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            CardPictures.Set(_store, _german, card, dialog.FileName);
        }
        catch (Exception ex) when (CardPictures.IsBadPicture(ex))
        {
            MessageWindow.Show(Texts.Get("Problem_Title"), Texts.Get("CardPictures_Bad", Path.GetFileName(dialog.FileName)), "triangle-alert");
        }
        ShowCards();
    }

    private void OnFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (dialog.ShowDialog(this) != true)
            return;
        var found = new HashSet<int>();
        try
        {
            foreach (var file in Directory.GetFiles(dialog.FolderName).Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())).Order())
                if (CardFileName.Parse(file, _german) is { } card && !found.Contains(card))
                    try
                    {
                        CardPictures.Set(_store, _german, card, file);
                        found.Add(card);
                    }
                    catch (Exception ex) when (CardPictures.IsBadPicture(ex))
                    {
                        // Kein lesbares Bild; die Zahl in der Meldung zeigt, dass etwas fehlt.
                    }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Der Ordner lässt sich nicht lesen, also wurde nichts gefunden.
        }
        ShowCards();
        MessageWindow.Show(Texts.Get("CardPictures_Title"), Texts.Get(found.Count == 0 ? "CardPictures_NoneFound" : "CardPictures_Found", found.Count));
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        if (!MessageWindow.Ask(Texts.Get("CardPictures_Clear"), Texts.Get("CardPictures_ClearText"), Texts.Get("CardPictures_Clear")))
            return;
        CardPictures.Clear(_store, _german);
        ShowCards();
    }
}
