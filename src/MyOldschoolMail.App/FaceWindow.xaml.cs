using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Auswahl des Bildes für einen Mitspieler.</summary>
public partial class FaceWindow : Window
{
    private readonly MailStore _store;
    private readonly int _player;

    /// <summary>Gilt nur, wenn das Fenster mit true zurückkommt.</summary>
    public string Face { get; private set; }

    public FaceWindow(MainWindow owner, int player, string name, string face)
    {
        (_store, _player, Face) = (owner.State.Store, player, face);
        InitializeComponent();
        Owner = owner;
        Title = Heading.Text = Texts.Get("Face_Title", name);
        Height = Math.Min(640, SystemParameters.WorkArea.Height * 0.94);
        Root.LayoutTransform = new ScaleTransform(owner.State.Scale, owner.State.Scale);
        // Ein einmal geladenes eigenes Bild bleibt wählbar.
        foreach (var (choice, text) in PlayerPictures.Get(player) != null ? [(SchnapsenOptions.OwnFace, "Face_Mine"), .. PlayerFace.All] : PlayerFace.All)
        {
            var button = new Button { Content = new PlayerFace(player, choice, 116), Padding = new(6), Margin = new(0, 0, 10, 10) };
            if (choice == face)
                button.Background = (Brush)FindResource("Blue");
            AutomationProperties.SetName(button, Texts.Get(text));
            button.Click += (_, _) => Choose(choice);
            List.Children.Add(button);
        }
    }

    private void Choose(string face)
    {
        Face = face;
        DialogResult = true;
    }

    private void OnOwn(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = Title, Filter = Texts.Get("CardPictures_Filter") + "|" + Pictures.FileTypes };
        if (dialog.ShowDialog(this) != true)
            return;
        try
        {
            PlayerPictures.Set(_store, _player, dialog.FileName);
        }
        catch (Exception ex) when (CardPictures.IsBadPicture(ex))
        {
            MessageWindow.Show(Texts.Get("Problem_Title"), Texts.Get("CardPictures_Bad", Path.GetFileName(dialog.FileName)), "triangle-alert");
            return;
        }
        Choose(SchnapsenOptions.OwnFace);
    }
}
