using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Wie der Spieltisch aussieht. Die Bilder rechnet tools/make-tables.py.</summary>
public static class TableStyle
{
    /// <param name="small">Für die Auswahl reicht ein kleines Bild.</param>
    public static Brush Surface(SchnapsenTable table, bool small = false) => table switch
    {
        SchnapsenTable.Wood => Picture("holz", small),
        SchnapsenTable.LightMarble => Picture("marmor-hell", small),
        SchnapsenTable.DarkMarble => Picture("marmor-dunkel", small),
        SchnapsenTable.Green => Color("Green"),
        SchnapsenTable.Blue => Color("TableBlue"),
        SchnapsenTable.Red => Color("TableRed"),
        SchnapsenTable.Violet => Color("TableViolet"),
        SchnapsenTable.Brown => Color("TableBrown"),
        SchnapsenTable.Gray => Color("TableGray"),
        _ => Picture("filz", small),
    };

    /// <summary>Die Schrift direkt auf dem Tisch.</summary>
    public static Brush Ink(SchnapsenTable table) => table == SchnapsenTable.LightMarble ? Color("Ink") : Brushes.White;

    public static string Name(SchnapsenTable table) => Texts.Get(table switch
    {
        SchnapsenTable.Wood => "Schnapsen_TableWood",
        SchnapsenTable.LightMarble => "Schnapsen_TableLightMarble",
        SchnapsenTable.DarkMarble => "Schnapsen_TableDarkMarble",
        SchnapsenTable.Green => "Schnapsen_TableGreen",
        SchnapsenTable.Blue => "Schnapsen_TableBlue",
        SchnapsenTable.Red => "Schnapsen_TableRed",
        SchnapsenTable.Violet => "Schnapsen_TableViolet",
        SchnapsenTable.Brown => "Schnapsen_TableBrown",
        SchnapsenTable.Gray => "Schnapsen_TableGray",
        _ => "Schnapsen_TableFelt",
    });

    private static Brush Color(string key) => (Brush)Application.Current.FindResource(key);

    private static ImageBrush Picture(string name, bool small)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri($"pack://application:,,,/Tables/{name}.jpg");
        if (small)
            image.DecodePixelWidth = 320;
        image.EndInit();
        image.Freeze();
        return new ImageBrush(image) { Stretch = Stretch.UniformToFill };
    }
}
