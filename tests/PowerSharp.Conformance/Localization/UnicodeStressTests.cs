// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Pdf.Tests.Text;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Xps;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Localization;

/// <summary>
/// The texts of corpus/localization/unicode-stress/manifest.json in decks of each format: they come back code unit by code unit, are drawn, and are in the text of the exports (T35.14.04, NFR-NFR-233).
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("NFR-NFR-233")]
public sealed class UnicodeStressTests
{
    private static readonly string[] s_formats = ["Pptx", "Ppt", "Odp"];

    private static readonly string[] s_categories = ["supplementary", "combining", "emoji", "bidi", "cjk"];

    private static readonly Lazy<Dictionary<string, StressText>> s_texts = new(Load);

    private static readonly RenderOptions s_rendering = new() { Fonts = TestFonts.Options };

    public static IEnumerable<string> Texts()
    {
        return s_texts.Value.Keys;
    }

    public static IEnumerable<(string Text, string Format)> TextsAndFormats()
    {
        return s_texts.Value.Keys.SelectMany(static id => s_formats.Select(format => (id, format)));
    }

    /// <summary>Exports one deck so that loading the fonts and compiling the exporters do not count against the time limit of the first text.</summary>
    [ClassInitialize]
    public static void ExportOnce(TestContext context)
    {
        using Presentation deck = Deck(new StressText("latin", "en-US", "warm up"));
        _ = PdfText(deck);
        _ = SvgText(deck);
        _ = XpsText(deck);
        deck.Slides[0].RenderToImage(render: s_rendering).Dispose();
    }

    [TestMethod]
    public void TheManifest_HasEveryKindOfText()
    {
        Assert.IsEmpty(s_categories.Except(s_texts.Value.Values.Select(static text => text.Category)));
        Assert.IsTrue(s_texts.Value.Values.Any(static text => text.Text.Contains("e\u0301", StringComparison.Ordinal)), "Nothing would show a normalization.");
    }

    [TestMethod]
    [DynamicData(nameof(TextsAndFormats))]
    public void SaveAndLoad_KeepsEveryCodeUnit(string text, string format)
    {
        StressText expected = s_texts.Value[text];
        DocumentFormat target = Enum.Parse<DocumentFormat>(format);
        using Presentation deck = Deck(expected);

        // Twice, so that what a loaded deck writes is tested too.
        byte[] saved = Save(deck, target);
        for (int i = 0; i < 2; i++)
        {
            using var loaded = Presentation.Load(saved, new LoadOptions { Format = target });
            foreach ((string place, string? actual) in Places(loaded))
            {
                Assert.AreEqual(Codes(expected.Text), Codes(actual ?? string.Empty), place);
            }

            saved = Save(loaded, target);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Texts))]
    public void Pdf_HasTheText(string text)
    {
        StressText expected = s_texts.Value[text];
        using Presentation deck = TextBoxOnly(expected);
        string actual = Visible(PdfText(deck));

        // The runs of a line stand in the order they are drawn in, each with its text in logical order (FR-PDF-193), so mixed directions are compared without the order.
        bool isMixed = text is "bidi-mixed" or "bidi-isolates";
        Assert.AreEqual(Codes(isMixed ? Sorted(Visible(expected.Text)) : Visible(expected.Text)), Codes(isMixed ? Sorted(actual) : actual));
    }

    // SVG and XPS place the characters as they are drawn, so the order of a right-to-left run is not compared.
    [TestMethod]
    [DynamicData(nameof(Texts))]
    public void SvgAndXps_HaveEveryCharacter(string text)
    {
        using Presentation deck = TextBoxOnly(s_texts.Value[text]);
        string expected = Codes(Sorted(Visible(s_texts.Value[text].Text)));

        Assert.AreEqual(expected, Codes(Sorted(Visible(SvgText(deck)))), "SVG");
        Assert.AreEqual(expected, Codes(Sorted(Visible(XpsText(deck)))), "XPS");
    }

    [TestMethod]
    [DynamicData(nameof(Texts))]
    public void Image_ShowsTheText(string text)
    {
        using Presentation deck = TextBoxOnly(s_texts.Value[text]);
        using Presentation blank = TextBoxOnly(new StressText("latin", "en-US", " "));
        using RenderedImage drawn = deck.Slides[0].RenderToImage(render: s_rendering);
        using RenderedImage undrawn = blank.Slides[0].RenderToImage(render: s_rendering);
        (RasterImage image, RasterImage empty) = (drawn.Pixels, undrawn.Pixels);

        bool differs = false;
        for (int y = 0; y < image.Height && !differs; y++)
        {
            differs = !image.GetRowSpan(y).SequenceEqual(empty.GetRowSpan(y));
        }

        Assert.IsTrue(differs, "Nothing was drawn.");
    }

    // The text where formats store text in different ways: a shape, a run between two others, a table, the notes and an attribute.
    private static Presentation Deck(StressText text)
    {
        Presentation deck = TextBoxOnly(text);
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        AutoShape split = shapes.AddTextBox(Bounds(150));
        Paragraph paragraph = split.TextBody!.Paragraphs[0];
        _ = paragraph.AppendRun("<", new RunProperties { Bold = true });
        _ = paragraph.AppendRun(text.Text, new RunProperties { Language = text.Language });
        _ = paragraph.AppendRun(">", new RunProperties { Italic = true });
        Table table = shapes.AddTable(1, 1, Bounds(280));
        table[0, 0].TextBody!.SetText(text.Text);
        shapes[0].AltText = text.Text;
        deck.Slides[0].EnsureNotes().Text = text.Text;
        return deck;
    }

    private static Presentation TextBoxOnly(StressText text)
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts.First(static layout => layout.LayoutType == SlideLayoutType.Blank));
        AutoShape box = slide.Shapes.Shapes.AddTextBox(Bounds(20));
        _ = box.TextBody!.Paragraphs[0].AppendRun(text.Text, new RunProperties { Language = text.Language });
        return deck;
    }

    private static Rect2D Bounds(double top)
    {
        return new Rect2D(Length.FromPoints(20), Length.FromPoints(top), Length.FromPoints(900), Length.FromPoints(100));
    }

    private static IEnumerable<(string Place, string? Text)> Places(Presentation deck)
    {
        AutoShape[] boxes = [.. deck.Slides[0].Shapes.Shapes.OfType<AutoShape>()];
        yield return ("shape", TextOf(boxes[0].TextBody));
        yield return ("run", TextOf(boxes[1].TextBody)[1..^1]);
        yield return ("table", TextOf(deck.Slides[0].Shapes.Shapes.OfType<Table>().Single()[0, 0].TextBody));
        yield return ("alternative text", boxes[0].AltText);
        yield return ("notes", deck.Slides[0].Notes!.Text);
    }

    private static string TextOf(TextBody? body)
    {
        return string.Join('\n', body!.Paragraphs.Select(static paragraph => paragraph.Text));
    }

    private static byte[] Save(Presentation deck, DocumentFormat format)
    {
        using var output = new MemoryStream();
        deck.Save(output, format);
        return output.ToArray();
    }

    private static string PdfText(Presentation deck)
    {
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, new PdfExportOptions { Rendering = s_rendering, Compression = new PdfCompressionOptions { ObjectStreams = false } });
        return PdfTextExtractor.Extract(output.ToArray()).Single().Text;
    }

    private static string SvgText(Presentation deck)
    {
        XNamespace svg = "http://www.w3.org/2000/svg";
        string document = deck.Slides[0].ToSvgString(new SvgExportOptions { Rendering = s_rendering, Text = SvgTextMode.Text });
        return string.Concat(XDocument.Parse(document, LoadOptionsOfXml).Descendants(svg + "text").Select(static element => element.Value));
    }

    private static string XpsText(Presentation deck)
    {
        using var output = new MemoryStream();
        _ = deck.SaveAsXps(output, new XpsExportOptions { Rendering = s_rendering });
        output.Position = 0;
        using var package = new ZipArchive(output);
        using Stream page = package.Entries.Single(static entry => entry.FullName.EndsWith(".fpage", StringComparison.Ordinal)).Open();
        return string.Concat(XDocument.Load(page).Descendants().Select(static element => (string?)element.Attribute("UnicodeString")).Select(static text => text?.StartsWith("{}", StringComparison.Ordinal) == true ? text[2..] : text));
    }

    private const System.Xml.Linq.LoadOptions LoadOptionsOfXml = System.Xml.Linq.LoadOptions.PreserveWhitespace;

    // White space and characters without a picture of their own may be left out of a page; everything else may not.
    private static string Visible(string text)
    {
        return string.Concat(text.EnumerateRunes().Where(static rune => !Rune.IsWhiteSpace(rune) && !Rune.IsControl(rune) && !IsIgnorable(rune.Value)));
    }

    // The default-ignorable characters of the Unicode Standard that the corpus uses.
    private static bool IsIgnorable(int code)
    {
        return code is >= 0x200B and <= 0x200F or >= 0x2060 and <= 0x206F or >= 0xFE00 and <= 0xFE0F or >= 0xE0000 and <= 0xE0FFF;
    }

    private static string Sorted(string text)
    {
        return string.Concat(text.EnumerateRunes().OrderBy(static rune => rune.Value));
    }

    private static string Codes(string text)
    {
        return string.Join(' ', text.EnumerateRunes().Select(static rune => rune.Value.ToString("X4", System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static Dictionary<string, StressText> Load()
    {
        string path = Path.Combine(CorpusApi.Default.RepositoryRoot, "corpus", "localization", "unicode-stress", "manifest.json");
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(path));
        return manifest.RootElement.GetProperty("texts").EnumerateArray().ToDictionary(
            static text => text.GetProperty("id").GetString()!,
            static text => new StressText(text.GetProperty("category").GetString()!, text.GetProperty("language").GetString()!, text.GetProperty("text").GetString()!),
            StringComparer.Ordinal);
    }

    private sealed record StressText(string Category, string Language, string Text);
}
