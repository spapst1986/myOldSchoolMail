using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <param name="Bank">null = die Bank steht nicht in der Liste und ist einzutippen.</param>
public sealed record BankChoice(SafeDomain? Bank);

/// <summary>Fragt, bei welcher Bank der Benutzer Kunde ist.</summary>
public partial class BankPicker : Window
{
    private SafeDomain? _bank;

    private BankPicker(MainWindow owner, IReadOnlyList<SafeDomain> banks)
    {
        InitializeComponent();
        Owner = owner;
        Root.LayoutTransform = new ScaleTransform(owner.State.Scale, owner.State.Scale);
        List.ItemsSource = banks;
        Loaded += (_, _) => List.Focus();
    }

    public static BankChoice? Pick(MainWindow owner, IReadOnlyList<SafeDomain> banks)
    {
        var window = new BankPicker(owner, banks);
        return window.ShowDialog() == true ? new(window._bank) : null;
    }

    private void Choose()
    {
        _bank = (SafeDomain)List.SelectedItem;
        DialogResult = true;
    }

    private void OnOther(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(List, source) is ListBoxItem { IsSelected: true })
            Choose();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || List.SelectedItem == null)
            return;
        e.Handled = true;
        Choose();
    }
}
