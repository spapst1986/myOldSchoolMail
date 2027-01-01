using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>
/// Eigene Kartenbilder und Farbnamen des Benutzers. Sie liegen verkleinert in der Datenbank und sind damit auch in der Sicherung.
/// Mitgeliefert wird keines davon.
/// </summary>
public static class CardPictures
{
    /// <summary>Genug für die größte Karte bei größter Schrift und hoher Bildschirmauflösung.</summary>
    private const int Width = 360;
    private const int SuitWidth = 160;

    /// <summary>20 Karten, danach die vier Farbzeichen.</summary>
    private const int Count = CardFileName.Suits + Cards.Suits;
    private static readonly Dictionary<(bool German, int Card), ImageSource> Pictures = [];

    private static readonly Dictionary<(bool German, int Suit), string> Names = [];

    private static string NameKey(bool german, int suit) => $"suitname-{(german ? "g" : "f")}{suit}";

    /// <returns>Leer, wenn der übliche Name gilt.</returns>
    public static string SuitName(bool german, int suit) => Names.GetValueOrDefault((german, suit), "");

    public static void SetSuitName(MailStore store, bool german, int suit, string name)
    {
        Names[(german, suit)] = name.Trim();
        store.SetSetting(NameKey(german, suit), name.Trim());
    }

    private static string Key(bool german, int card) => $"cardpicture-{(german ? "g" : "f")}{card}";

    private static IEnumerable<(bool German, int Card)> All => from german in new[] { true, false } from card in Enumerable.Range(0, Count) select (german, card);

    public static ImageSource? Get(bool german, int card) => Pictures.GetValueOrDefault((german, card));

    public static bool Any(bool german) => Pictures.Keys.Any(k => k.German == german);

    public static void Load(MailStore store)
    {
        Pictures.Clear();
        foreach (var german in new[] { true, false })
            for (var suit = 0; suit < Cards.Suits; suit++)
                Names[(german, suit)] = store.GetSetting(NameKey(german, suit)) ?? "";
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
        // Farbzeichen stehen auf verschiedenen Hintergründen und behalten deshalb durchsichtige Stellen.
        var isSuit = card >= CardFileName.Suits;
        var small = Decode(File.ReadAllBytes(file), isSuit ? SuitWidth : Width);
        BitmapEncoder encoder = isSuit ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 88 };
        encoder.Frames.Add(BitmapFrame.Create(isSuit ? small : OnWhite(small)));
        using var data = new MemoryStream();
        encoder.Save(data);
        store.SetSetting(Key(german, card), Convert.ToBase64String(data.ToArray()));
        Pictures[(german, card)] = Decode(data.ToArray(), 0);
    }

    public static void Clear(MailStore store, bool german)
    {
        for (var card = 0; card < Count; card++)
            if (Pictures.Remove((german, card)))
                store.SetSetting(Key(german, card), "");
    }

    public static bool IsBadPicture(Exception ex) => ex is NotSupportedException or FileFormatException or FormatException or IOException or UnauthorizedAccessException
        or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException;

    internal static BitmapSource Decode(byte[] data, int width)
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
    internal static BitmapSource OnWhite(BitmapSource image)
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
