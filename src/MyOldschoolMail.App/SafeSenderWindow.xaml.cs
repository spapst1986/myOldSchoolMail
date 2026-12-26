using System.Windows;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Eine Bank oder einen anderen sicheren Absender eintippen.</summary>
public partial class SafeSenderWindow : Window
{
    private SafeDomain? _entry;

    private SafeSenderWindow(MainWindow owner, bool isBank)
    {
        InitializeComponent();
        Owner = owner;
        MaxHeight = SystemParameters.WorkArea.Height;
        Root.LayoutTransform = new ScaleTransform(owner.State.Scale, owner.State.Scale);
        Title = Heading.Text = Texts.Get(isBank ? "Bank_Add" : "Safe_Add");
        BankBox.IsChecked = isBank;
        Loaded += (_, _) => NameBox.Focus();
    }

    public static SafeDomain? Enter(MainWindow owner, bool isBank)
    {
        var window = new SafeSenderWindow(owner, isBank);
        return window.ShowDialog() == true ? window._entry : null;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var problem = SafeDomain.Parse(AddressBox.Text, out var domain);
        if (problem != DomainProblem.None)
        {
            ErrorText.Text = problem switch
            {
                DomainProblem.FreeMail => Texts.Get("Safe_FreeMail", domain),
                DomainProblem.TooWide => Texts.Get("Safe_TooWide", domain),
                _ => Texts.Get("Safe_Invalid"),
            };
            ErrorText.Show(true);
            AddressBox.Focus();
            return;
        }
        ErrorText.Show(false);
        if (SenderCheck.Imitates(domain) is { } known
            && !MessageWindow.Ask(Texts.Get("Safe_ImitatesTitle"), Texts.Get("Safe_Imitates", domain, known), Texts.Get("Safe_ImitatesYes"), danger: true))
            return;
        var name = NameBox.Text.Trim();
        _entry = new(domain, name == "" ? domain : name, BankBox.IsChecked == true);
        DialogResult = true;
    }
}
