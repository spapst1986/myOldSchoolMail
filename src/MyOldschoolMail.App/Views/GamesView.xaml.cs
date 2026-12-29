using System.Windows;
using System.Windows.Controls;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App.Views;

public partial class GamesView : UserControl
{
    private readonly MainWindow _shell;

    public GamesView(MainWindow shell)
    {
        _shell = shell;
        InitializeComponent();
        var store = shell.State.Store;
        SudokuButton.Content = Texts.Get(store.LoadSudoku() != null ? "Sudoku_Continue" : "Games_Play");
        SchnapsenButton.Content = Texts.Get(store.LoadSchnapsen() != null ? "Sudoku_Continue" : "Games_Play");
        MahjongButton.Content = Texts.Get(store.LoadMahjong() != null ? "Sudoku_Continue" : "Games_Play");
    }

    private void OnSudoku(object sender, RoutedEventArgs e) => _shell.ShowSudoku();

    private void OnSchnapsen(object sender, RoutedEventArgs e) => _shell.ShowSchnapsen();

    private void OnMahjong(object sender, RoutedEventArgs e) => _shell.ShowMahjong();
}
