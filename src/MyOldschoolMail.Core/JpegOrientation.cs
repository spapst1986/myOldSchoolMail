using System.Buffers.Binary;

namespace MyOldschoolMail.Core;

/// <summary>Handys speichern hochkant aufgenommene Fotos quer und vermerken nur die Drehung (EXIF, Kennung 274).</summary>
public static class JpegOrientation
{
    /// <returns>1 (richtig herum) bis 8, wie im EXIF-Standard; 1 auch bei allem, was sich nicht lesen lässt.</returns>
    public static int Read(ReadOnlySpan<byte> file)
    {
        if (!file.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]))
            return 1;
        var at = 2;
        // Abschnitte bis zum Beginn der Bilddaten (FFDA) durchgehen.
        while (at + 4 <= file.Length && file[at] == 0xFF && file[at + 1] != 0xDA)
        {
            var length = BinaryPrimitives.ReadUInt16BigEndian(file[(at + 2)..]);
            if (length < 2 || at + 2 + length > file.Length)
                return 1;
            var content = file.Slice(at + 4, length - 2);
            if (file[at + 1] == 0xE1 && content.StartsWith("Exif\0\0"u8))
                return FromTiff(content[6..]);
            at += 2 + length;
        }
        return 1;
    }

    private static int FromTiff(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 8)
            return 1;
        var little = tiff[0] == 'I';
        ushort Short(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);
        var start = little ? BinaryPrimitives.ReadUInt32LittleEndian(tiff[4..]) : BinaryPrimitives.ReadUInt32BigEndian(tiff[4..]);
        if (start > tiff.Length - 2)
            return 1;
        var entries = tiff[(int)start..];
        var count = Short(entries);
        for (var i = 0; i < count && 2 + (i + 1) * 12 <= entries.Length; i++)
        {
            var entry = entries.Slice(2 + i * 12, 12);
            if (Short(entry) == 274)
                return Short(entry[8..]) is >= 1 and <= 8 and var value ? value : 1;
        }
        return 1;
    }
}
