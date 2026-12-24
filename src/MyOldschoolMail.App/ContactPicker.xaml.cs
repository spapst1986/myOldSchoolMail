using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

public partial class ContactPicker : Window
{
    private ContactPicker(MainWindow owner)
    {
        InitializeComponent();
        Owner = owner;
        Root.LayoutTransform = new ScaleTransform(owner.State.Scale, owner.State.Scale);
        // Ohne Namen steht die Adresse groß in der ersten Zeile.
        var contacts = owner.State.Store.GetContacts();
        List.ItemsSource = contacts.Select(c => c.Name == "" ? c with { Name = c.Address, Address = "" } : c).ToList();
        Empty.Show(contacts.Count == 0);
        Loaded += (_, _) => List.Focus();
    }

    public static Contact? Pick(MainWindow owner)
    {
        var window = new ContactPicker(owner);
        if (window.ShowDialog() != true)
            return null;
        var c = (Contact)window.List.SelectedItem;
        return c.Address == "" ? c with { Name = "", Address = c.Name } : c;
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
