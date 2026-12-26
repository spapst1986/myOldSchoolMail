using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.App;

/// <summary>
/// Schreibfeld für die E-Mail. Es lässt nur zu, was <see cref="RichText"/> kennt, damit beim Empfänger ankommt, was man hier sieht.
/// </summary>
public sealed class MailEditor : RichTextBox
{
    /// <summary>Breiten, die „Kleiner“ und „Größer“ der Reihe nach einstellen.</summary>
    private static readonly int[] ImageWidths = [80, 160, 240, 320, 480, 640, 800];

    private const int StartWidth = 480;

    /// <summary>Tastenkürzel von Windows für Formate, die beim Senden verloren gingen.</summary>
    private static readonly ICommand[] Unsupported =
    [
        EditingCommands.ToggleNumbering, EditingCommands.AlignLeft, EditingCommands.AlignCenter, EditingCommands.AlignRight, EditingCommands.AlignJustify,
        EditingCommands.IncreaseIndentation, EditingCommands.ToggleSubscript, EditingCommands.ToggleSuperscript,
        EditingCommands.IncreaseFontSize, EditingCommands.DecreaseFontSize,
    ];

    /// <summary>
    /// Alle je eingefügten Bilder nach ihrer Kennung, die im Text im <see cref="FrameworkElement.Tag"/> steht. Gezeigt werden sie
    /// als Verweis auf <see cref="_sources"/>: Ein direkt gesetztes Bild ersetzt „Rückgängig“ durch ein leeres Feld, von einem Verweis
    /// bleiben Kennung und Breite, und <see cref="OnTextChanged"/> setzt ihn wieder ein.
    /// </summary>
    private readonly Dictionary<string, Attachment> _files = [];
    private readonly ResourceDictionary _sources = [];

    /// <summary>Bilder, die Windows nicht anzeigen kann (etwa aus einem fremden Entwurf); sie sollen Anhänge werden.</summary>
    public event Action<Attachment>? ImageRejected;

    public MailEditor()
    {
        AcceptsTab = false;
        // Ein verrutschter Mausgriff soll keinen Text verschieben.
        AllowDrop = false;
        CommandManager.AddPreviewCanExecuteHandler(this, OnCanExecute);
        CommandManager.AddPreviewExecutedHandler(this, OnExecuted);
    }

    // ---- Laden und auslesen ----

    public static double FontSizeOf(TextSize size) => size switch { TextSize.Small => 17, TextSize.Large => 28, TextSize.Huge => 38, _ => 21 };

    private static TextSize SizeOf(double size) => size < 19 ? TextSize.Small : size < 24 ? TextSize.Normal : size < 33 ? TextSize.Large : TextSize.Huge;

    public void Load(RichText text) => Document = Build(text);

    private FlowDocument Build(RichText text)
    {
        var document = NewDocument();
        List? list = null;
        foreach (var line in text.Lines)
        {
            var paragraph = new Paragraph();
            foreach (var part in line.Parts)
            {
                if (part is RichRun run)
                    paragraph.Inlines.Add(Build(run));
                else if (part is RichImage image)
                {
                    if (Pictures.Decode(image.File.Data) is { } source)
                        paragraph.Inlines.Add(new InlineUIContainer(Picture(source, image)));
                    else
                        ImageRejected?.Invoke(image.File);
                }
            }
            if (!line.IsBullet)
            {
                list = null;
                document.Blocks.Add(paragraph);
                continue;
            }
            if (list == null)
                document.Blocks.Add(list = new List { MarkerStyle = TextMarkerStyle.Disc });
            list.ListItems.Add(new ListItem(paragraph));
        }
        if (document.Blocks.Count == 0)
            document.Blocks.Add(new Paragraph());
        return document;
    }

    private FlowDocument NewDocument()
    {
        var document = new FlowDocument { FontFamily = FontFamily, FontSize = FontSize, Foreground = Foreground, Language = Language, PagePadding = new Thickness(0), TextAlignment = TextAlignment.Left };
        // Ohne Abstände, damit eine Zeile hier auch eine Zeile in der E-Mail ist.
        var none = new Setter(Block.MarginProperty, new Thickness(0));
        document.Resources.MergedDictionaries.Add(_sources);
        document.Resources.Add(typeof(Paragraph), new Style(typeof(Paragraph)) { Setters = { none } });
        document.Resources.Add(typeof(List), new Style(typeof(List)) { Setters = { none, new Setter(Block.PaddingProperty, new Thickness(32, 0, 0, 0)) } });
        return document;
    }

    private Run Build(RichRun part)
    {
        var run = new Run(part.Text);
        var f = part.Format;
        if (f.Bold)
            run.FontWeight = FontWeights.Bold;
        if (f.Italic)
            run.FontStyle = FontStyles.Italic;
        if (f.Underline)
            run.TextDecorations = TextDecorations.Underline;
        if (f.Size != TextSize.Normal)
            run.FontSize = FontSizeOf(f.Size);
        if (f.Color != TextColor.Ink)
            run.Foreground = BrushOf(f.Color);
        return run;
    }

    public Brush BrushOf(TextColor color) => (Brush)FindResource(color.ToString());

    private Image Picture(BitmapSource source, RichImage part)
    {
        var image = new Image { Width = part.Width > 0 ? part.Width : Math.Min(StartWidth, source.PixelWidth), Stretch = Stretch.Uniform, Margin = new Thickness(2) };
        Remember(image, source, part);
        return image;
    }

    private void Remember(Image image, BitmapSource source, RichImage part)
    {
        _files[part.ContentId] = part.File;
        if (!_sources.Contains(part.ContentId))
            _sources.Add(part.ContentId, source);
        image.Tag = part.ContentId;
        image.SetResourceReference(Image.SourceProperty, part.ContentId);
    }

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        if (e.UndoAction is UndoAction.Undo or UndoAction.Redo)
            foreach (var (_, image) in AllImages())
                if (image is { Source: null, Tag: string id })
                    image.SetResourceReference(Image.SourceProperty, id);
        base.OnTextChanged(e);
    }

    public RichText Read() => Read(Document, SizeOf);

    private RichText Read(FlowDocument document, Func<double, TextSize> size)
    {
        var lines = new List<RichLine>();
        ReadBlocks(document.Blocks, false, lines, size);
        return new(lines);
    }

    private void ReadBlocks(IEnumerable<Block> blocks, bool bullet, List<RichLine> lines, Func<double, TextSize> size)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case Paragraph paragraph:
                    var parts = new List<RichPart>();
                    ReadInlines(paragraph.Inlines, false, parts, size, () =>
                    {
                        lines.Add(new([.. parts], bullet));
                        parts.Clear();
                    });
                    lines.Add(new([.. parts], bullet));
                    break;
                case List list:
                    foreach (var item in list.ListItems)
                        ReadBlocks(item.Blocks, true, lines, size);
                    break;
                case Section section:
                    ReadBlocks(section.Blocks, bullet, lines, size);
                    break;
                case Table table:
                    foreach (var cell in table.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells))
                        ReadBlocks(cell.Blocks, bullet, lines, size);
                    break;
                case BlockUIContainer { Child: Image image } when ToPart(image) is { } part:
                    lines.Add(new([part], bullet));
                    break;
            }
        }
    }

    private void ReadInlines(InlineCollection inlines, bool underline, List<RichPart> parts, Func<double, TextSize> size, Action endLine)
    {
        foreach (var inline in inlines)
        {
            var underlined = underline || inline.TextDecorations?.Any(d => d.Location == TextDecorationLocation.Underline) == true;
            switch (inline)
            {
                case Run { Text: not "" } run:
                    var format = new TextFormat(run.FontWeight.ToOpenTypeWeight() >= 600, run.FontStyle != FontStyles.Normal, underlined, size(run.FontSize), ColorOf(run.Foreground));
                    if (parts is [.., RichRun last] && last.Format == format)
                        parts[^1] = last with { Text = last.Text + run.Text };
                    else
                        parts.Add(new RichRun(run.Text, format));
                    break;
                case Span span:
                    ReadInlines(span.Inlines, underlined, parts, size, endLine);
                    break;
                case LineBreak:
                    endLine();
                    break;
                case InlineUIContainer { Child: Image image } when ToPart(image) is { } part:
                    parts.Add(part);
                    break;
            }
        }
    }

    private static TextColor ColorOf(Brush brush) => brush is SolidColorBrush { Color: var c }
        ? Enum.GetValues<TextColor>().FirstOrDefault(x => RichText.Hex(x) == $"#{c.R:X2}{c.G:X2}{c.B:X2}") : TextColor.Ink;

    private RichImage? ToPart(Image image)
    {
        var width = double.IsNaN(image.Width) ? Math.Min(StartWidth, image.Source?.Width ?? StartWidth) : image.Width;
        // Bilder aus der Zwischenablage haben noch keine Datei.
        var file = image.Tag is string id && _files.TryGetValue(id, out var known) ? known
            : image.Source is BitmapSource source ? Pictures.Encode(source, Texts.Get("Image")) : null;
        return file == null ? null : new RichImage(file, Math.Max(1, (int)Math.Round(width)));
    }

    // ---- Einfügen ----

    private void OnCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        if (e.Command != ApplicationCommands.Paste)
            return;
        e.CanExecute = true;
        e.Handled = true;
    }

    private void OnExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Command == ApplicationCommands.Paste)
            Paste();
        else if (!Unsupported.Contains(e.Command))
            return;
        e.Handled = true;
    }

    /// <summary>Übernimmt Text samt erlaubter Formatierung, kopierte Bilder und im Explorer kopierte Bilddateien.</summary>
    private new void Paste()
    {
        try
        {
            if (Clipboard.GetDataObject() is not { } data)
                return;
            if (Formatted(data) is { } text)
                Insert(text);
            else if (data.GetData(DataFormats.UnicodeText) is string { Length: > 0 } plain)
            {
                Selection.Text = plain;
                CaretPosition = Selection.End;
            }
            else if (data.GetData(DataFormats.FileDrop) is string[] files)
                InsertFiles(files);
            else if (Pictures.FromClipboard(data) is { } bitmap)
                Insert([Pictures.Encode(bitmap, Texts.Get("Image"))]);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or IOException or ArgumentException)
        {
            // Die Zwischenablage gehört gerade einem anderen Programm oder enthält Unlesbares.
        }
    }

    private RichText? Formatted(IDataObject data)
    {
        // Eigenes kommt mit den Schriftgrößen dieses Felds, Text aus Word und Ähnlichem mit den üblichen.
        foreach (var (format, size) in new (string, Func<double, TextSize>)[] { (DataFormats.XamlPackage, SizeOf), (DataFormats.Rtf, RichText.SizeOf) })
        {
            using var stream = data.GetDataPresent(format) ? data.GetData(format) switch
            {
                Stream s => s,
                string s => new MemoryStream(System.Text.Encoding.Latin1.GetBytes(s)),
                _ => null,
            } : null;
            if (stream == null)
                continue;
            try
            {
                var document = NewDocument();
                new TextRange(document.ContentStart, document.ContentEnd).Load(stream, format);
                return Read(document, size);
            }
            catch (Exception ex) when (ex is ArgumentException or System.Windows.Markup.XamlParseException or IOException or NotSupportedException)
            {
                // Dann eben ohne Formatierung.
            }
        }
        return null;
    }

    private void Insert(RichText text)
    {
        // Ein kopiertes Stück bringt am Ende oft eine leere Zeile mit.
        if (text.Lines is [_, .., { Parts.Count: 0 }])
            text = new([.. text.Lines.SkipLast(1)]);
        var document = Build(text);
        using var stream = new MemoryStream();
        // Innerhalb einer Zeile bleibt es bei dieser Zeile.
        var range = text.Lines is [{ IsBullet: false }] && document.Blocks.FirstBlock is Paragraph only
            ? new TextRange(only.ContentStart, only.ContentEnd) : new TextRange(document.ContentStart, document.ContentEnd);
        range.Save(stream, DataFormats.XamlPackage);
        stream.Position = 0;
        Selection.Load(stream, DataFormats.XamlPackage);
        // Die Kennungen gehen dabei verloren, die Reihenfolge bleibt.
        var parts = text.Lines.SelectMany(l => l.Parts).OfType<RichImage>().Where(p => _files.ContainsKey(p.ContentId));
        foreach (var ((_, image), part) in AllImages().Where(i => i.Image.Tag == null).Zip(parts).ToList())
            Remember(image, (BitmapSource)_sources[part.ContentId], part);
        CaretPosition = Selection.End;
    }

    /// <returns>Dateien, die sich nicht als Bild lesen lassen.</returns>
    public List<string> InsertFiles(IEnumerable<string> paths)
    {
        var images = new List<Attachment>();
        var bad = new List<string>();
        foreach (var path in paths)
        {
            if (Pictures.FromFile(path) is { } image)
                images.Add(image);
            else
                bad.Add(Path.GetFileName(path));
        }
        Insert(images);
        return bad;
    }

    private void Insert(IReadOnlyList<Attachment> images)
    {
        if (images.Count == 0)
            return;
        BeginChange();
        try
        {
            if (!Selection.IsEmpty)
                Selection.Text = "";
            foreach (var image in images)
            {
                if (Pictures.Decode(image.Data) is not { } source)
                    continue;
                var position = CaretPosition.GetInsertionPosition(LogicalDirection.Forward);
                // Mehrere Bilder stehen untereinander, auch wenn sie schmal sind.
                if (image != images[0])
                    position = position.InsertParagraphBreak();
                var container = new InlineUIContainer(Picture(source, new RichImage(image, 0)), position);
                CaretPosition = container.ElementEnd;
            }
        }
        finally
        {
            EndChange();
        }
    }

    // ---- Bild auswählen ----

    private IEnumerable<(TextElement Container, Image Image)> AllImages()
    {
        for (var p = Document.ContentStart; p != null; p = p.GetNextContextPosition(LogicalDirection.Forward))
        {
            if (p.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.ElementStart)
                continue;
            if (p.GetAdjacentElement(LogicalDirection.Forward) is InlineUIContainer { Child: Image image } container)
                yield return (container, image);
        }
    }

    /// <summary>Das Bild, wenn genau eines markiert ist.</summary>
    public Image? SelectedImage
    {
        get
        {
            if (Selection.IsEmpty || Selection.Text.Trim() != "")
                return null;
            var found = AllImages().Where(i => Selection.Start.CompareTo(i.Container.ContentStart) <= 0 && Selection.End.CompareTo(i.Container.ContentEnd) >= 0).Take(2).ToList();
            return found.Count == 1 ? found[0].Image : null;
        }
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        foreach (var (container, image) in AllImages())
        {
            var p = e.GetPosition(image);
            if (p.X < 0 || p.Y < 0 || p.X > image.ActualWidth || p.Y > image.ActualHeight)
                continue;
            Focus();
            Selection.Select(container.ElementStart, container.ElementEnd);
            e.Handled = true;
            return;
        }
        base.OnPreviewMouseLeftButtonDown(e);
    }

    public void ResizeImage(bool larger)
    {
        if (SelectedImage is not { } image)
            return;
        image.Width = larger ? ImageWidths.FirstOrDefault(w => w > image.Width, ImageWidths[^1]) : ImageWidths.LastOrDefault(w => w < image.Width, ImageWidths[0]);
    }

    public void RemoveImage()
    {
        if (SelectedImage != null)
            Selection.Text = "";
    }
}
