using System.Windows;
using System.Windows.Controls;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

/// <param name="Address">Nur bei mehreren Konten, sonst leer.</param>
public sealed record FolderRow(OwnFolder Folder, string Address)
{
    public string Name => Folder.Name;
    public int Unread => Folder.Unread;
    public Visibility UnreadVisibility => Unread > 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility AddressVisibility => Address != "" ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Was die Sprachausgabe vorliest.</summary>
    public string Spoken => string.Join(", ", new[] { Name, Address, Unread > 0 ? $"{Unread} {Texts.Get("List_Unread")}" : "" }.Where(s => s != ""));
}

/// <summary>
/// Die eigenen Ordner auf einer Seite statt in der Leiste links: Wer viele hat, fände dort sonst nichts anderes mehr.
/// </summary>
public partial class FoldersView : UserControl
{
    private readonly MainWindow _shell;
    private List<FolderRow> _rows = [];

    public FoldersView(MainWindow shell)
    {
        _shell = shell;
        InitializeComponent();
        Refresh();
    }

    public void Refresh()
    {
        var accounts = _shell.State.Store.GetAccounts();
        var rows = _shell.State.Store.GetOwnFolders()
            .Select(f => new FolderRow(f, accounts.Count > 1 ? accounts.First(a => a.Id == f.AccountId).Address : "")).ToList();
        // Der Abgleich meldet sich alle paar Minuten; ohne Änderung bleibt die Tastaturauswahl stehen.
        if (rows.SequenceEqual(_rows))
            return;
        List.ItemsSource = _rows = rows;
    }

    private void OnFolder(object sender, RoutedEventArgs e) => _shell.ShowFolder(((FolderRow)((FrameworkElement)sender).DataContext).Folder.Id);
}
