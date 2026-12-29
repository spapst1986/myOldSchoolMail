using System.Windows;
using System.Windows.Media;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>Kleines Bild eines Legemusters ohne Bilder auf den Steinen. Je höher ein Stein liegt, desto heller ist er.</summary>
public sealed class MahjongPreview(MahjongLayout layout) : FrameworkElement
{
    private const double TileWidth = 60, TileHeight = 80, Depth = 9;

    protected override void OnRender(DrawingContext dc)
    {
        var top = layout.Places.Max(p => p.Z);
        var (width, height) = (layout.Columns * TileWidth + top * Depth, layout.Rows * TileHeight + top * Depth);
        var scale = Math.Min(ActualWidth / width, ActualHeight / height);
        dc.PushTransform(new TranslateTransform((ActualWidth - width * scale) / 2, (ActualHeight - height * scale) / 2));
        dc.PushTransform(new ScaleTransform(scale, scale));
        var (dark, light) = (((SolidColorBrush)FindResource("Amber")).Color, ((SolidColorBrush)FindResource("AmberTint")).Color);
        var edge = new Pen(new SolidColorBrush(dark), 5);
        foreach (var p in layout.Places)
        {
            // Unten ein mittlerer Ton, ganz oben der hellste. Vier Ebenen und mehr sind selten.
            var share = (float)Math.Min(1, 0.35 + p.Z * 0.22);
            var brush = new SolidColorBrush(dark * (1 - share) + light * share);
            dc.DrawRectangle(brush, edge, new(p.X * TileWidth / 2 + (top - p.Z) * Depth, p.Y * TileHeight / 2 + (top - p.Z) * Depth, TileWidth, TileHeight));
        }
        dc.Pop();
        dc.Pop();
    }
}
