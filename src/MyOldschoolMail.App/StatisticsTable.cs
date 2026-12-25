using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyOldschoolMail.App;

/// <summary>Einfache Tabelle: erste Spalte links, Zahlen rechts, erste und auf Wunsch letzte Zeile fett.</summary>
public sealed class StatisticsTable : Grid
{
    public void Show(IReadOnlyList<string[]> rows, bool total)
    {
        Children.Clear();
        RowDefinitions.Clear();
        ColumnDefinitions.Clear();
        for (var i = 0; i < rows[0].Length; i++)
            ColumnDefinitions.Add(new() { Width = new(i == 0 ? 1.3 : 1, GridUnitType.Star) });
        for (var r = 0; r < rows.Count; r++)
        {
            RowDefinitions.Add(new());
            var bold = r == 0 || total && r == rows.Count - 1;
            for (var i = 0; i < rows[r].Length; i++)
            {
                var cell = new Border
                {
                    BorderBrush = (Brush)FindResource("Border"),
                    BorderThickness = new(0, 0, 0, 1),
                    Padding = new(4, 9, 4, 9),
                    Child = new TextBlock
                    {
                        Text = rows[r][i],
                        FontSize = 18,
                        FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                        TextWrapping = i == 0 ? TextWrapping.Wrap : TextWrapping.NoWrap,
                        HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                    },
                };
                SetRow(cell, r);
                SetColumn(cell, i);
                Children.Add(cell);
            }
        }
    }
}
