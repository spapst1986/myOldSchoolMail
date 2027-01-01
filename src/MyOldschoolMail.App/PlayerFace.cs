using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Das runde Bild eines Mitspielers.</summary>
public sealed class PlayerFace : FrameworkElement
{
    /// <summary>Die mitgelieferten Bilder und welcher Text sie beschreibt.</summary>
    public static IReadOnlyList<(string Face, string Text)> All { get; } =
    [
        ("w1", "Face_w1"), ("w2", "Face_w2"), ("w3", "Face_w3"), ("w4", "Face_w4"), ("w5", "Face_w5"),
        ("m1", "Face_m1"), ("m2", "Face_m2"), ("m3", "Face_m3"), ("m4", "Face_m4"), ("m5", "Face_m5"), ("n", "Face_n"),
    ];

    private readonly ImageSource _picture;

    /// <summary>Der Rand, golden für den, der an der Reihe ist.</summary>
    public Brush Edge { get; init; } = Brushes.White;

    public PlayerFace(int player, string face, double size)
    {
        (Width, Height) = (size, size);
        _picture = face == SchnapsenOptions.OwnFace && PlayerPictures.Get(player) is { } own ? own
            : new DrawingImage((Drawing)(Application.Current.TryFindResource("card-avatar-" + face) ?? Application.Current.FindResource("card-avatar-n")));
    }

    protected override void OnRender(DrawingContext dc)
    {
        var (center, radius) = (new Point(ActualWidth / 2, ActualHeight / 2), ActualWidth / 2);
        dc.DrawEllipse(Edge, null, center, radius, radius);
        dc.PushClip(new EllipseGeometry(center, radius - 3.5, radius - 3.5));
        dc.DrawImage(_picture, new(0, 0, ActualWidth, ActualHeight));
        dc.Pop();
    }
}

/// <summary>Eigene Bilder für die Mitspieler. Wie die Kartenbilder liegen sie verkleinert in der Datenbank und damit in der Sicherung.</summary>
public static class PlayerPictures
{
    private const int Size = 360;
    private static readonly ImageSource?[] Own = new ImageSource?[4];

    private static string Key(int player) => $"playerpicture-{player}";

    public static ImageSource? Get(int player) => Own[player];

    public static void Load(MailStore store)
    {
        for (var player = 0; player < Own.Length; player++)
            try
            {
                Own[player] = store.GetSetting(Key(player)) is { Length: > 0 } data ? CardPictures.Decode(Convert.FromBase64String(data), 0) : null;
            }
            catch (Exception ex) when (CardPictures.IsBadPicture(ex))
            {
                Own[player] = null;
            }
    }

    /// <exception cref="Exception">Siehe <see cref="CardPictures.IsBadPicture"/>.</exception>
    public static void Set(MailStore store, int player, string file)
    {
        var image = CardPictures.OnWhite(CardPictures.Decode(File.ReadAllBytes(file), Size));
        var side = Math.Min(image.PixelWidth, image.PixelHeight);
        // Auf hohen Fotos ist das Gesicht meist oberhalb der Mitte.
        var square = new CroppedBitmap(image, new((image.PixelWidth - side) / 2, (image.PixelHeight - side) / 3, side, side));
        var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
        encoder.Frames.Add(BitmapFrame.Create(square));
        using var data = new MemoryStream();
        encoder.Save(data);
        store.SetSetting(Key(player), Convert.ToBase64String(data.ToArray()));
        Own[player] = CardPictures.Decode(data.ToArray(), 0);
    }
}
