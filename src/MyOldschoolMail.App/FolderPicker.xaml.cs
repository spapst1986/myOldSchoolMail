using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

public sealed record MoveTarget(MailFolderKind Folder, string Name)
{
    public string Icon => Folder.IsOwn() ? "folder" : "inbox";

    /// <summary>Was die Sprachausgabe vorliest.</summary>
    public override string ToString() => Name;
}

/// <summary>Fragt, in welchen Ordner eine E-Mail verschoben werden soll.</summary>
public partial class FolderPicker : Window
{
    private FolderPicker(MainWindow owner, IReadOnlyList<MoveTarget> targets)
    {
        InitializeComponent();
        Owner = owner;
        Root.LayoutTransform = new ScaleTransform(owner.State.Scale, owner.State.Scale);
        List.ItemsSource = targets;
        Loaded += (_, _) => List.Focus();
    }

    public static MoveTarget? Pick(MainWindow owner, IReadOnlyList<MoveTarget> targets)
    {
        var window = new FolderPicker(owner, targets);
        return window.ShowDialog() == true ? (MoveTarget)window.List.SelectedItem : null;
    }

    private void OnClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(List, source) is ListBoxItem { IsSelected: true })
            DialogResult = true;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || List.SelectedItem == null)
            return;
        e.Handled = true;
        DialogResult = true;
    }
}
