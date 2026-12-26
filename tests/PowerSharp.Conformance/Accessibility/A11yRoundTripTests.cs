// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Conformance.Determinism;
using PowerSharp.Conformance.Robustness;
using PowerSharp.Conversion;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Web;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Accessibility;

/// <summary>
/// What a screen reader needs survives (T35.13.03): alternative texts and their titles, the marks of decorative shapes, the titles of the slides, the order of the shapes and the languages of the
/// text come back from PPTX, PPT and ODP files, and are in the PDF and HTML exports.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("NFR-NFR-213")]
public sealed partial class A11yRoundTripTests
{
    private const int Parts = 6;

    private static readonly string[] s_alternatives = ["A star that stands for success", "Diagram: from A to B", "Sales of two regions"];
    private static readonly string[] s_languages = ["fr-FR", "de-DE"];
    private static readonly string[] s_roles = ["Table", "TH", "Figure"];

    public static IEnumerable<object[]> PartNumbers => Enumerable.Range(0, Parts).Select(static part => new object[] { part });

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Ppt)]
    [DataRow(DocumentFormat.Odp)]
    public void BuiltDeck_KeepsEverything(DocumentFormat format)
    {
        using Presentation deck = Build();
        string before = Read(deck);

        using Presentation once = Reload(deck, format, null);
        using Presentation twice = Reload(once, format, null);

        Assert.AreEqual(before, Read(once));
        Assert.AreEqual(before, Read(twice));
    }

    /// <summary>A deck that goes through all three formats is still the same to a screen reader.</summary>
    [TestMethod]
    public void BuiltDeck_KeepsEverything_ThroughAllFormats()
    {
        using Presentation deck = Build();
        using Presentation ppt = Reload(deck, DocumentFormat.Ppt, null);
        using Presentation odp = Reload(ppt, DocumentFormat.Odp, null);
        using Presentation pptx = Reload(odp, DocumentFormat.Pptx, null);

        Assert.AreEqual(Read(deck), Read(pptx));
    }

    /// <summary>Every deck of the corpus keeps what it has when it is saved in its own format.</summary>
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [DynamicData(nameof(PartNumbers))]
    [Timeout(TestTimeouts.Slow)]
    public void CorpusDecks_KeepEverything_InTheirOwnFormat(int part)
    {
        Check(part, static file => [FormatOf(file)], static (deck, _) => Read(deck), FirstDifference);
    }

    /// <summary>
    /// The decks of the corpus keep the title of each slide and every alternative text in the other formats too, in the same order. A frame that the other format does not have is a picture or a
    /// group there: what each shape is does not count here, and neither do the alternative texts that the shapes of a drawing have beside those of the deck.
    /// </summary>
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [DynamicData(nameof(PartNumbers))]
    [Timeout(TestTimeouts.Slow)]
    public void CorpusDecks_KeepTitlesAndAlternativeTexts_InOtherFormats(int part)
    {
        Check(part, static file => ((DocumentFormat[])[DocumentFormat.Pptx, DocumentFormat.Ppt, DocumentFormat.Odp]).Where(format => format != FormatOf(file)), static (deck, format) => Read(deck, isShort: true, format), FirstMissing);
    }

    [TestMethod]
    [Requirement("NFR-NFR-215")]
    public void PdfExport_HasEverything()
    {
        using Presentation deck = Build();
        using var output = new MemoryStream();

        _ = deck.SaveAsPdf(output, new PdfExportOptions { Rendering = Rendering(), Compression = new PdfCompressionOptions { ObjectStreams = false, ContentStreams = PdfStreamCompression.None } });

        string text = Encoding.Latin1.GetString(output.ToArray());
        Assert.Contains("/StructTreeRoot", text);
        Assert.Contains("/MarkInfo", text);
        Assert.Contains("/Lang", text);
        string[] alternatives = [.. PdfAlternative().Matches(text).Select(static match => PdfText(match.Groups[1].Value))];
        CollectionAssert.IsSubsetOf(s_alternatives, alternatives, string.Join('\n', alternatives));
        Assert.IsFalse(alternatives.Contains("not read", StringComparer.Ordinal), "The decorative shape is a figure.");
        string[] languages = [.. PdfLanguage().Matches(text).Select(static match => PdfText(match.Groups[1].Value)).Distinct()];
        CollectionAssert.IsSubsetOf(s_languages, languages, string.Join('\n', languages));
        string[] roles = [.. PdfRole().Matches(text).Select(static match => match.Groups[1].Value)];
        Assert.IsTrue(roles.Any(static role => role is "H1" or "H" or "Title"), string.Join(' ', roles));
        CollectionAssert.IsSubsetOf(s_roles, roles);
    }

    [TestMethod]
    [Requirement("NFR-NFR-215")]
    [DataRow(ExportFormat.Html)]
    [DataRow(ExportFormat.Html5)]
    public void HtmlExports_HaveEverything(ExportFormat format)
    {
        using Presentation deck = Build();
        using var output = new MemoryStream();

        _ = Converter.Convert(deck, output, format, new ConvertOptions { Rendering = Rendering() });

        string text = Encoding.UTF8.GetString(output.ToArray());
        foreach (string expected in (string[])["A star that stands for success", "Diagram: from A to B", "Sales of two regions", "lang=\"fr-FR\"", "lang=\"de-DE\"", "scope=\"col\""])
        {
            Assert.IsTrue(text.Contains(expected, StringComparison.Ordinal), expected + " is not in the page.");
        }

        Assert.IsFalse(text.Contains("not read", StringComparison.Ordinal), "The text of the decorative shape is in the page.");
        Assert.MatchesRegex(TitleHeading(), text);

        // The order of reading is that of the shapes, not that of their places.
        int second = text.IndexOf("Read second", StringComparison.Ordinal);
        int third = text.IndexOf("Read third", StringComparison.Ordinal);
        Assert.IsTrue(second > 0 && third > second, "The order of the shapes changed.");
    }

    private void Check(int part, Func<CorpusFile, IEnumerable<DocumentFormat>> targets, Func<Presentation, DocumentFormat, string> read, Func<string, string, string?> compare)
    {
        CorpusFile[] files = [.. RobustnessDecks.Valid.Where((_, index) => index % Parts == part)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The decks of the corpus are not in the cache; run: " + Corpus.FetchCommand);
        }

        var problems = new List<string>();
        int count = 0;
        foreach (CorpusFile file in files)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            Presentation deck;
            try
            {
                deck = Presentation.Load(file.ReadAllBytes(), RobustnessDecks.LoadOptionsOf(file));
            }
            catch (PowerSharpException)
            {
                // CorpusRobustnessTests counts what does not load.
                continue;
            }

            using (deck)
            {
                foreach (DocumentFormat format in targets(file))
                {
                    string before = read(deck, format);
                    using Presentation after = Reload(deck, format, file);
                    count++;
                    if (compare(before, read(after, format)) is { } difference)
                    {
                        problems.Add(file.Id + " as " + format + ": " + difference);
                    }
                }
            }
        }

        TestContext.WriteLine($"{count} saves");
        Assert.IsEmpty(problems, string.Join('\n', problems));
    }

    private static DocumentFormat FormatOf(CorpusFile file)
    {
        return file.Format switch
        {
            "ppt" => DocumentFormat.Ppt,
            "odp" => DocumentFormat.Odp,
            _ => DocumentFormat.Pptx,
        };
    }

    private static Presentation Reload(Presentation deck, DocumentFormat format, CorpusFile? file)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, format);

        // From an array: a presentation reads the stream it was loaded from as long as it lives.
        return Presentation.Load(stream.ToArray(), file is null ? new LoadOptions { Fonts = DeterminismFonts.Options } : RobustnessDecks.LoadOptionsOf(file));
    }

    // What a screen reader gets: a line for each slide and each shape in their order, and the text with its languages.
    private static string Read(Presentation deck, bool isShort = false, DocumentFormat format = DocumentFormat.Pptx)
    {
        var text = new StringBuilder();
        for (int i = 0; i < deck.Slides.Count; i++)
        {
            Slide slide = deck.Slides[i];
            _ = text.Append("slide ").Append(i + 1).Append(' ').Append(Clean(slide.GetTitle())).Append('\n');
            foreach (Shape shape in slide.Shapes.Descendants())
            {
                if (isShort)
                {
                    // PPT and ODP know no empty description.
                    if (shape is { AltText.Length: > 0, IsDecorative: false } && !IsGone(shape, format))
                    {
                        _ = text.Append("  ").Append(Clean(shape.AltText)).Append('\n');
                    }

                    continue;
                }

                _ = text.Append("  ").Append(shape.Placeholder?.Type.ToString() ?? "shape")
                    .Append(" alt=").Append(Clean(shape.AltText))
                    .Append(" title=").Append(Clean(shape.AltTextTitle))
                    .Append(shape.IsDecorative ? " decorative" : string.Empty)
                    .Append(Languages(shape))
                    .Append('\n');
            }
        }

        return text.ToString();
    }

    // A frame without a preview that the binary format and ODF cannot hold is reported as lost.
    private static bool IsGone(Shape shape, DocumentFormat format)
    {
        return format != DocumentFormat.Pptx && shape is not (AutoShape or Connector or PictureFrame or GroupShape or Table);
    }

    private static string Languages(Shape shape)
    {
        if (shape is not AutoShape { TextBody: { } body })
        {
            return string.Empty;
        }

        var text = new StringBuilder();
        string? last = null;
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs).Where(static run => !string.IsNullOrWhiteSpace(run.Text)))
        {
            string language = run.GetEffective().Language;
            if (language != last)
            {
                _ = text.Append(" [").Append(language).Append(']');
                last = language;
            }
        }

        return text.ToString();
    }

    private static string Clean(string? text)
    {
        return text is null ? string.Empty : WhiteSpace().Replace(text, " ").Trim();
    }

    // The lines of the deck have to be there in their order, each on its slide.
    private static string? FirstMissing(string before, string after)
    {
        string[] found = after.Split('\n');
        int next = 0;
        int slide = 0;
        foreach (string line in before.Split('\n'))
        {
            bool isSlide = line.StartsWith("slide ", StringComparison.Ordinal);
            slide += isSlide ? 1 : 0;
            int at = next;
            while (at < found.Length && found[at] != line && (isSlide || !found[at].StartsWith("slide ", StringComparison.Ordinal)))
            {
                at++;
            }

            if (at == found.Length || found[at] != line)
            {
                return FormattableString.Invariant($"slide {slide}: '{(line.Length > 160 ? line[..160] : line)}' is gone or stands elsewhere");
            }

            next = at + 1;
        }

        return null;
    }

    private static string? FirstDifference(string before, string after)
    {
        if (before == after)
        {
            return null;
        }

        string[] first = before.Split('\n');
        string[] second = after.Split('\n');
        int slide = 0;
        for (int i = 0; i < Math.Max(first.Length, second.Length); i++)
        {
            string left = i < first.Length ? first[i] : "nothing";
            string right = i < second.Length ? second[i] : "nothing";
            if (left != right)
            {
                return FormattableString.Invariant($"line {i} (slide {slide}): '{Start(left)}' became '{Start(right)}'");
            }

            slide += left.StartsWith("slide ", StringComparison.Ordinal) ? 1 : 0;
        }

        return null;

        static string Start(string line)
        {
            return line.Length > 160 ? line[..160] : line;
        }
    }

    private static RenderOptions Rendering()
    {
        return new RenderOptions { Fonts = DeterminismFonts.Options };
    }

    private static Presentation Build()
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        ShapeCollection shapes = slide.Shapes.Shapes;
        shapes.AddTextBox(Box(20, 20, 400, 40), "Overview").Placeholder = new Placeholder(PlaceholderType.Title);

        // The text that is read second stands to the right of the one that is read third, and lower.
        _ = shapes.AddTextBox(Box(300, 200, 200, 40), "Read second");
        AutoShape languages = shapes.AddTextBox(Box(20, 80, 250, 80), "Read third\nBonjour le monde\nGuten Tag");
        languages.TextBody!.Paragraphs[1].Runs.First().Properties.Language = "fr-FR";
        languages.TextBody.Paragraphs[2].Runs.First().Properties.Language = "de-DE";
        AutoShape star = shapes.AddAutoShape(PresetShape.Star5, Box(20, 200, 60, 60));
        star.AltText = "A star that stands for success";
        star.AltTextTitle = "Star";
        AutoShape line = shapes.AddAutoShape(PresetShape.Rectangle, Box(20, 280, 600, 2));
        line.IsDecorative = true;
        line.AltText = "not read";
        AutoShape a = shapes.AddAutoShape(PresetShape.Rectangle, Box(100, 300, 60, 40), "A");
        AutoShape b = shapes.AddAutoShape(PresetShape.Rectangle, Box(200, 300, 60, 40), "B");
        GroupShape diagram = slide.Shapes.Group([a, b]);
        diagram.AltText = "Diagram: from A to B";
        diagram.AltTextTitle = "Diagram";
        Table table = shapes.AddTable(2, 2, Box(20, 400, 300, 80));
        table.AltText = "Sales of two regions";
        table.Options = table.Options with { FirstRow = true };
        for (int cell = 0; cell < 4; cell++)
        {
            table.SetText(cell / 2, cell % 2, "Cell");
        }

        return deck;
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Primitives.Length.FromPoints(x), Primitives.Length.FromPoints(y), Primitives.Length.FromPoints(width), Primitives.Length.FromPoints(height));
    }

    // A text string of PDF that is ASCII or UTF-16 in a literal or a hexadecimal string.
    private static string PdfText(string token)
    {
        byte[] bytes = token[0] == '<'
            ? Convert.FromHexString(WhiteSpace().Replace(token[1..^1], string.Empty))
            : Encoding.Latin1.GetBytes(PdfEscape().Replace(token[1..^1], static match => match.Groups[1].Value));
        return bytes is [0xFE, 0xFF, ..] ? Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2) : Encoding.Latin1.GetString(bytes);
    }

    [GeneratedRegex(@"/Alt\s*(\((?:[^\\()]|\\.)*\)|<[0-9A-Fa-f\s]*>)", RegexOptions.Singleline)]
    private static partial Regex PdfAlternative();

    [GeneratedRegex(@"/Lang\s*(\((?:[^\\()]|\\.)*\)|<[0-9A-Fa-f\s]*>)", RegexOptions.Singleline)]
    private static partial Regex PdfLanguage();

    [GeneratedRegex(@"/S\s*/([A-Za-z0-9]+)")]
    private static partial Regex PdfRole();

    [GeneratedRegex(@"\\(.)", RegexOptions.Singleline)]
    private static partial Regex PdfEscape();

    [GeneratedRegex(@"<h[1-6][^>]*>(?:<[^>]*>|\s)*Overview", RegexOptions.CultureInvariant)]
    private static partial Regex TitleHeading();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();
}
