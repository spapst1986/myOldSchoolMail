using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>
/// Eigene Kartenbilder des Benutzers. Sie liegen verkleinert in der Datenbank und sind damit auch in der Sicherung.
/// Mitgeliefert wird keines davon.
/// </summary>
public static class CardPictures
{
    /// <summary>Genug für die größte Karte bei größter Schrift und hoher Bildschirmauflösung.</summary>
    private const int Width = 360;
    private static readonly Dictionary<(bool German, int Card), ImageSource> Pictures = [];

    private static string Key(bool german, int card) => $"cardpicture-{(german ? "g" : "f")}{card}";

    private static IEnumerable<(bool German, int Card)> All => from german in new[] { true, false } from card in Enumerable.Range(0, 20) select (german, card);

    public static ImageSource? Get(bool german, int card) => Pictures.GetValueOrDefault((german, card));

    public static bool Any(bool german) => Pictures.Keys.Any(k => k.German == german);

    public static void Load(MailStore store)
    {
        Pictures.Clear();
        foreach (var (german, card) in All)
            if (store.GetSetting(Key(german, card)) is { Length: > 0 } data)
                try
                {
                    Pictures[(german, card)] = Decode(Convert.FromBase64String(data), 0);
                }
                catch (Exception ex) when (IsBadPicture(ex))
                {
                    // Dann eben die mitgelieferte Karte.
                }
    }

    /// <exception cref="Exception">Siehe <see cref="IsBadPicture"/>.</exception>
    public static void Set(MailStore store, bool german, int card, string file)
    {
        var small = Decode(File.ReadAllBytes(file), Width);
        var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
        encoder.Frames.Add(BitmapFrame.Create(OnWhite(small)));
        using var data = new MemoryStream();
        encoder.Save(data);
        store.SetSetting(Key(german, card), Convert.ToBase64String(data.ToArray()));
        Pictures[(german, card)] = Decode(data.ToArray(), 0);
    }

    public static void Clear(MailStore store, bool german)
    {
        for (var card = 0; card < 20; card++)
            if (Pictures.Remove((german, card)))
                store.SetSetting(Key(german, card), "");
    }

    public static bool IsBadPicture(Exception ex) => ex is NotSupportedException or FileFormatException or FormatException or IOException or UnauthorizedAccessException
        or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException;

    private static BitmapSource Decode(byte[] data, int width)
    {
        // Handyfotos liegen oft quer in der Datei und tragen nur einen Vermerk, wie sie zu drehen sind.
        var turn = Rotation.Rotate0;
        try
        {
            var metadata = BitmapFrame.Create(new MemoryStream(data), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Metadata as BitmapMetadata;
            turn = metadata?.GetQuery("System.Photo.Orientation") switch { (ushort)3 => Rotation.Rotate180, (ushort)6 => Rotation.Rotate90, (ushort)8 => Rotation.Rotate270, _ => turn };
        }
        catch (Exception ex) when (IsBadPicture(ex) || ex is InvalidOperationException)
        {
            // Nicht jedes Bildformat kann solche Vermerke haben.
        }
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(data);
        image.Rotation = turn;
        if (width > 0)
        {
            if (turn is Rotation.Rotate90 or Rotation.Rotate270)
                image.DecodePixelHeight = width;
            else
                image.DecodePixelWidth = width;
        }
        image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>JPEG kennt keine durchsichtigen Stellen, ohne Unterlage würden sie schwarz.</summary>
    private static BitmapSource OnWhite(BitmapSource image)
    {
        var visual = new DrawingVisual();
        var area = new Rect(0, 0, image.PixelWidth, image.PixelHeight);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, area);
            dc.DrawImage(image, area);
        }
        var result = new RenderTargetBitmap(image.PixelWidth, image.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        return result;
    }
}
