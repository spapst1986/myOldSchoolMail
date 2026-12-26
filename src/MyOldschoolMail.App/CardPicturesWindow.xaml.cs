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

    /// <summary>Wechselt, wenn die Bilder aus einem Ordner zum anderen Blatt gehören.</summary>
    public CardDeck Deck { get; private set; }

    private bool German => Deck != CardDeck.French;

    public CardPicturesWindow(MainWindow owner, CardDeck deck)
    {
        _store = owner.State.Store;
        Deck = deck;
        InitializeComponent();
        Owner = owner;
        Height = Math.Min(760, SystemParameters.WorkArea.Height * 0.94);
        Root.LayoutTransform = new ScaleTransform(owner.State.Scale, owner.State.Scale);
        FrenchNames.Content = string.Join(", ", Common);
        ShowCards();
    }

    /// <summary>So nennen viele die Farben auch auf doppeldeutschen Karten.</summary>
    private static string[] Common => [Texts.Get("Schnapsen_SuitC0"), Texts.Get("Schnapsen_SuitF1"), Texts.Get("Schnapsen_SuitF2"), Texts.Get("Schnapsen_SuitF3")];

    private void OnFrenchNames(object sender, RoutedEventArgs e) => SetNames(Common);

    private void OnUsualNames(object sender, RoutedEventArgs e) => SetNames(["", "", "", ""]);

    private void SetNames(string[] names)
    {
        for (var suit = 0; suit < Cards.Suits; suit++)
            CardPictures.SetSuitName(_store, German, suit, names[suit]);
        ShowCards();
    }

    private static string[] NamesOf(bool german) => [.. Enumerable.Range(0, Cards.Suits).Select(s => CardFace.SuitName(s, german))];

    private void ShowCards()
    {
        List.Children.Clear();
        SuitList.Children.Clear();
        for (var suit = 0; suit < Cards.Suits; suit++)
        {
            var (symbol, number) = (CardFileName.Suits + suit, suit);
            var usual = CardFace.UsualSuitName(suit, German);
            var suitButton = new Button { Content = new Image { Source = CardFace.SuitImage(suit, German), Width = 40, Height = 40 }, Padding = new(8), ToolTip = Texts.Get("CardPictures_SuitPicture", usual) };
            AutomationProperties.SetName(suitButton, Texts.Get("CardPictures_SuitPicture", usual));
            suitButton.Click += (_, _) => Pick(symbol);
            var box = new TextBox { Text = NameOf(symbol), Width = 210, MaxLength = 20, Margin = new(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(box, Texts.Get("CardPictures_SuitName", usual));
            box.TextChanged += (_, _) => CardPictures.SetSuitName(_store, German, number, box.Text.Trim() == usual ? "" : box.Text);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 24, 10) };
            row.Children.Add(suitButton);
            row.Children.Add(box);
            SuitList.Children.Add(row);

            for (var rank = Cards.Ace; rank >= Cards.Unter; rank--)
            {
                var card = Cards.Of(suit, rank);
                var name = CardFace.CardName(card, Deck);
                var button = new Button { Content = new CardFace(104) { Card = card, Deck = Deck }, Padding = new(6), Margin = new(0, 0, 10, 10), ToolTip = name };
                AutomationProperties.SetName(button, name);
                button.Click += (_, _) => Pick(card);
                List.Children.Add(button);
            }
        }
        ClearButton.IsEnabled = CardPictures.Any(German);
    }

    private string NameOf(int card) => card >= CardFileName.Suits ? CardFace.SuitName(card - CardFileName.Suits, German) : CardFace.CardName(card, Deck);

    private void Pick(int card)
    {
        var dialog = new OpenFileDialog
        {
            Title = NameOf(card),
            Filter = Texts.Get("CardPictures_Filter") + "|" + string.Join(';', Extensions.Select(e => "*" + e)),
        };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            CardPictures.Set(_store, German, card, dialog.FileName);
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
            var files = Directory.GetFiles(dialog.FolderName).Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant())).Order().ToList();
            if (CardFileName.IsGerman(files, German, NamesOf) is var german && german != German)
                Deck = german ? CardDeck.German : CardDeck.French;
            var names = NamesOf(German);
            foreach (var file in files)
                if (CardFileName.Parse(file, German, names) is { } card && !found.Contains(card))
                    try
                    {
                        CardPictures.Set(_store, German, card, file);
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
        var suits = found.Count(c => c >= CardFileName.Suits);
        var text = found.Count == 0 ? Texts.Get("CardPictures_NoneFound") : found.Count == suits ? "" : Texts.Get("CardPictures_Found", found.Count - suits);
        if (suits > 0)
            text = (text + "\n" + Texts.Get("CardPictures_FoundSuits", suits)).Trim();
        MessageWindow.Show(Texts.Get("CardPictures_Title"), text);
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        if (!MessageWindow.Ask(Texts.Get("CardPictures_Clear"), Texts.Get("CardPictures_ClearText"), Texts.Get("CardPictures_Clear")))
            return;
        CardPictures.Clear(_store, German);
        ShowCards();
    }
}
