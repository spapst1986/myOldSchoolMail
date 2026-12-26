using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Bereitet Bilder für den Text einer E-Mail auf: verkleinert, richtig gedreht und in einem Format, das jeder Empfänger sieht.</summary>
public static class Pictures
{
    /// <summary>Reicht für die volle Breite eines Bildschirms; ein Foto wird damit einige hundert KB groß statt mehrerer MB.</summary>
    private const int MaxSide = 1600;

    private const int MaxOriginalBytes = 600 * 1024;

    public const string FileTypes = "*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff;*.webp;*.heic";

    /// <summary>null, wenn Windows das Bild nicht lesen kann.</summary>
    public static BitmapSource? Decode(byte[] data)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(data);
            image.EndInit();
            image.Freeze();
            // Die Angabe „Punkte pro Zoll“ in der Datei soll die Größe nicht bestimmen.
            return image.DpiX == 96 && image.DpiY == 96 ? image : At96(image);
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            return null;
        }
    }

    private static BitmapSource At96(BitmapSource image)
    {
        var stride = (image.PixelWidth * image.Format.BitsPerPixel + 7) / 8;
        var pixels = new byte[stride * image.PixelHeight];
        image.CopyPixels(pixels, stride, 0);
        var result = BitmapSource.Create(image.PixelWidth, image.PixelHeight, 96, 96, image.Format, image.Palette, pixels, stride);
        result.Freeze();
        return result;
    }

    public static Attachment? FromFile(string path)
    {
        try
        {
            var data = File.ReadAllBytes(path);
            var frame = BitmapDecoder.Create(new MemoryStream(data), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            var name = Path.GetFileName(path);
            var orientation = JpegOrientation.Read(data);
            var type = Path.GetExtension(path).ToLowerInvariant() switch { ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".gif" => "image/gif", _ => null };
            if (type != null && orientation == 1 && data.Length <= MaxOriginalBytes && Math.Max(frame.PixelWidth, frame.PixelHeight) <= MaxSide)
                return new Attachment(name, type, data);
            return Encode(Upright(Shrink(frame), orientation), Path.GetFileNameWithoutExtension(name));
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            return null;
        }
    }

    private static bool IsUnreadable(Exception ex) => ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException
        or InvalidOperationException or OverflowException or System.Runtime.InteropServices.COMException;

    /// <summary>Dreht und spiegelt nach der EXIF-Angabe 1 bis 8.</summary>
    private static BitmapSource Upright(BitmapSource source, int orientation)
    {
        if (orientation == 1)
            return source;
        var bgr = new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
        var (w, h) = (bgr.PixelWidth, bgr.PixelHeight);
        var from = new int[w * h];
        bgr.CopyPixels(from, w * 4, 0);
        var (width, height) = orientation >= 5 ? (h, w) : (w, h);
        var to = new int[w * h];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var (fx, fy) = orientation switch
                {
                    2 => (w - 1 - x, y),
                    3 => (w - 1 - x, h - 1 - y),
                    4 => (x, h - 1 - y),
                    5 => (y, x),
                    6 => (y, h - 1 - x),
                    7 => (w - 1 - y, h - 1 - x),
                    _ => (w - 1 - y, x),
                };
                to[y * width + x] = from[fy * w + fx];
            }
        return BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, to, width * 4);
    }

    private static BitmapSource Shrink(BitmapSource source)
    {
        var factor = (double)MaxSide / Math.Max(source.PixelWidth, source.PixelHeight);
        return factor < 1 ? new TransformedBitmap(source, new ScaleTransform(factor, factor)) : source;
    }

    public static BitmapSource? FromClipboard(IDataObject data)
    {
        // Browser und das Snipping Tool legen ein sauberes PNG dazu; dem einfachen Bitmap fehlt oft die Deckkraft.
        if (data.GetDataPresent("PNG") && data.GetData("PNG") is MemoryStream png && Decode(png.ToArray()) is { } image)
            return image;
        return data.GetDataPresent(DataFormats.Bitmap) && data.GetData(DataFormats.Bitmap) is BitmapSource bitmap
            ? new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0) : null;
    }

    /// <param name="name">Name ohne Endung.</param>
    public static Attachment Encode(BitmapSource source, string name)
    {
        source = Shrink(source);
        var png = Save(new PngBitmapEncoder(), source);
        // Fotos sind als JPEG viel kleiner. Durchsichtige Stellen kann JPEG nicht, solche Bilder bleiben PNG.
        if (png.Length <= 200 * 1024 || HasTransparency(source))
            return new Attachment(name + ".png", "image/png", png);
        return new Attachment(name + ".jpg", "image/jpeg", Save(new JpegBitmapEncoder { QualityLevel = 88 }, new FormatConvertedBitmap(source, PixelFormats.Bgr24, null, 0)));
    }

    private static bool HasTransparency(BitmapSource source)
    {
        var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
        bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
        for (var i = 3; i < pixels.Length; i += 4)
            if (pixels[i] != 255)
                return true;
        return false;
    }

    private static byte[] Save(BitmapEncoder encoder, BitmapSource source)
    {
        encoder.Frames.Add(BitmapFrame.Create(source, null, null, null));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
