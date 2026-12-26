// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Conversion;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Conversion;

/// <summary>A file that a conversion reads.</summary>
/// <param name="Name">The ID in the corpus, or <c>built</c>, with the format that it was converted to when the corpus has no file of the format.</param>
/// <param name="Content">The bytes.</param>
internal sealed record ConversionInput(string Name, byte[] Content);

/// <summary>The small corpus of the conversion tests (T34.12.02): a deck that is built here, so that it exists everywhere, and small files of the corpus, in each of the document formats.</summary>
internal static class ConversionDecks
{
    /// <summary>The words on the slides of the built deck, one for each slide; the second slide is hidden.</summary>
    public static readonly string[] Words = ["Alpha", "Bravo", "Charlie"];

    /// <summary>The name of the built deck.</summary>
    public const string Built = "built";

    // Slide shows and templates of the binary format have the content of a presentation; templates and flat files of OpenDocument are made from packages.
    private static readonly Dictionary<ExportFormat, string[]> s_files = new()
    {
        [ExportFormat.Pptx] = ["variant-pptx", "table-row-growth", "smartart-row", "ole-embedded", "svg-picture", "math-structures-3", "comments-threaded-legacy", "conformance-text-strict"],
        [ExportFormat.Pptm] = ["variant-pptm"],
        [ExportFormat.Ppsx] = ["variant-ppsx"],
        [ExportFormat.Ppsm] = ["variant-ppsm"],
        [ExportFormat.Potx] = ["variant-potx"],
        [ExportFormat.Potm] = ["variant-potm"],
        [ExportFormat.PptxFlatXml] = ["flatopc-rich-xml"],
        [ExportFormat.Ppt] = ["ppt-review", "ppt-media", "ppt-ole", "ppt-links"],
        [ExportFormat.Pps] = ["ppt-browse"],
        [ExportFormat.Pot] = ["ppt-basic"],
        [ExportFormat.Odp] = ["odp-tables", "odp-pictures-objects", "odp-notes-comments-settings", "odp-enhanced-paths"],
        [ExportFormat.Otp] = ["odp-tables"],
        [ExportFormat.Fodp] = ["odp-pictures-objects"],
    };

    private static readonly Dictionary<ExportFormat, Lazy<ConversionInput[]>> s_inputs = s_files.Keys.ToDictionary(static format => format, static format => new Lazy<ConversionInput[]>(() => Read(format)));

    /// <summary>Gets the formats that hold a whole presentation.</summary>
    public static IReadOnlyList<ExportFormat> Formats { get; } = [.. Enum.GetValues<ExportFormat>().Where(static format => ExportFormats.GetKind(format) == ExportFormatKind.Document)];

    /// <summary>Gets the inputs of a format. Files of the corpus that are not in the cache are left out.</summary>
    /// <param name="format">A document format.</param>
    /// <returns>The built deck, then the files.</returns>
    public static IReadOnlyList<ConversionInput> Inputs(ExportFormat format)
    {
        return s_inputs[format].Value;
    }

    /// <summary>Builds the deck: a title and a list, a table, a chart, a picture, a group, a diagram, a link, notes, a comment, sections and a hidden slide.</summary>
    /// <returns>The deck.</returns>
    public static Presentation Build()
    {
        var deck = Presentation.Create(new CreateOptions { TimeProvider = new TestClock() });
        deck.Properties.Core.Title = "Conversion";
        SlideLayout blank = deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.Blank);
        SlideLayout content = deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.SingleObject);

        Slide first = deck.Slides.Add(content);
        AutoShape[] placeholders = [.. first.Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.Placeholder is not null)];
        placeholders[0].TextBody!.SetText(Words[0]);
        placeholders[1].TextBody!.SetText("One\nTwo");
        AutoShape link = first.Shapes.Shapes.AddTextBox(Box(8, 6.2, 3, 0.6), "Link");
        link.ClickAction = Hyperlink.ToUrl("https://example.org/");
        _ = first.EnsureNotes();
        first.Notes!.Text = "Notes of the first slide";
        _ = first.Comments.Add(deck.CommentAuthors.Add("Reviewer", "R"), "Look", new CommentOptions { Created = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero) });

        Slide second = deck.Slides.Add(blank);
        second.Hidden = true;
        _ = second.Shapes.Shapes.AddTextBox(Box(1, 0.4, 5, 0.8), Words[1]);
        Table table = second.Shapes.Shapes.AddTable(3, 3, BuiltInTableStyle.MediumStyle2Accent1);
        table[0, 0].TextBody!.SetText("Region");
        table[1, 1].TextBody!.SetText("12");

        Slide third = deck.Slides.Add(blank);
        _ = third.Shapes.Shapes.AddTextBox(Box(1, 0.3, 5, 0.8), Words[2]);
        _ = third.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, Box(0.5, 1.3, 5, 3));
        PictureFrame picture = third.Shapes.Shapes.AddPicture(deck.Images.Add(TestPng.Write(Picture())).Reference, Box(6, 1.3, 2, 1.5), PictureFit.Stretch);
        picture.AltText = "A gradient";
        AutoShape round = third.Shapes.Shapes.AddAutoShape(PresetShape.RoundRectangle, Box(6, 3.2, 1.5, 1), "Round");
        AutoShape star = third.Shapes.Shapes.AddAutoShape(PresetShape.Star5, Box(8, 3.2, 1.5, 1));
        _ = third.Shapes.Group([round, star]);
        _ = third.Shapes.Shapes.AddSmartArt(Box(1, 4.6, 6, 2.2), SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = [new SmartArtNodeSpec("Plan"), new SmartArtNodeSpec("Do"), new SmartArtNodeSpec("Check")] });
        _ = deck.Sections.Add("Begin", first);
        _ = deck.Sections.Add("End", third);
        return deck;
    }

    internal static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromInches(x), Length.FromInches(y), Length.FromInches(width), Length.FromInches(height));
    }

    internal static byte[] Save(Presentation presentation, DocumentFormat format)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }

    private static ConversionInput[] Read(ExportFormat format)
    {
        var inputs = new List<ConversionInput>();
        using (Presentation deck = Build())
        {
            inputs.Add(new ConversionInput(Built, Convert(deck, format)));
        }

        foreach (string name in s_files[format])
        {
            CorpusFile file = CorpusApi.Default.Get("team-authored/" + name);
            if (!file.IsCached)
            {
                continue;
            }

            byte[] content = file.ReadAllBytes();
            if (format is ExportFormat.Otp or ExportFormat.Fodp)
            {
                using var presentation = Presentation.Load(content);
                content = Convert(presentation, format);
            }

            inputs.Add(new ConversionInput(name, content));
        }

        return [.. inputs];
    }

    private static byte[] Convert(Presentation presentation, ExportFormat format)
    {
        using var output = new MemoryStream();
        _ = Converter.Convert(presentation, output, format);
        return output.ToArray();
    }

    private static RgbaImage Picture()
    {
        var image = new RgbaImage(80, 60);
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                image[x, y] = ((byte)(x * 3), (byte)(y * 4), 120, 255);
            }
        }

        return image;
    }
}
