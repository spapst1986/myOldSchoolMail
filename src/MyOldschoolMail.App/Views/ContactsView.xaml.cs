using System.Windows;
using System.Windows.Controls;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

public partial class ContactsView : UserControl
{
    private readonly MainWindow _shell;
    private Contact _editing = new(0, "", "");

    public ContactsView(MainWindow shell)
    {
        _shell = shell;
        InitializeComponent();
        Refresh();
    }

    private Contact? Selected => List.SelectedItem as Contact;

    private void Refresh()
    {
        var contacts = _shell.State.Store.GetContacts();
        List.ItemsSource = contacts;
        EmptyText.Show(contacts.Count == 0);
        OnSelect(this, null);
    }

    private void OnSelect(object sender, SelectionChangedEventArgs? e)
    {
        foreach (var b in new[] { WriteButton, EditButton, DeleteButton })
            b.IsEnabled = Selected != null;
    }

    private void OnWrite(object sender, RoutedEventArgs e)
    {
        if (Selected is { } c)
            _shell.Compose(new Draft { To = MailComposer.Format(c.Name, c.Address) });
    }

    private void OnNew(object sender, RoutedEventArgs e) => Edit(new(0, "", ""));

    private void OnEdit(object sender, RoutedEventArgs e) => Edit(Selected!);

    private void Edit(Contact contact)
    {
        _editing = contact;
        NameBox.Text = contact.Name;
        AddressBox.Text = contact.Address;
        Editor.Show(true);
        NameBox.Focus();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Editor.Show(false);

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var address = AddressBox.Text.Trim();
        if (!MailComposer.IsAddress(address))
        {
            MessageWindow.Show(Texts.Get("Problem_Title"), Texts.Get("Compose_BadAddress", address), "triangle-alert");
            AddressBox.Focus();
            return;
        }
        _shell.State.Store.SaveContact(_editing with { Name = NameBox.Text, Address = address });
        Editor.Show(false);
        Refresh();
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } c || !MessageWindow.Ask(Texts.Get("Contacts_DeleteTitle"),
                Texts.Get("Contacts_DeleteText", MailComposer.Format(c.Name, c.Address)), Texts.Get("Delete"), danger: true))
            return;
        _shell.State.Store.DeleteContact(c.Id);
        Refresh();
    }
}
