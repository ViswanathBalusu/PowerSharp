// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Conversion.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Tests.Interop;

/// <summary>
/// Decks that are exported as PDF and whose text is rebuilt from the pages (spec 31 section 6.5, TR-IMP-007). The text must come back exactly; its place is measured on a
/// second export, of the rebuilt slide.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-IMP-007")]
public sealed class PdfTextRoundTripTests
{
    private const string Prose = "Reading order matters when people use a screen reader. Every paragraph must keep its words together, whatever the page does with its lines.";
    private const string Second = "A second paragraph follows the first one and it is also long enough to need three lines in a box of this width.";

    // Reading the fonts takes longer than all of the tests.
    [ClassInitialize]
    public static void ReadFonts(TestContext context)
    {
        using Presentation presentation = CreateDeck();
        _ = AddBox(presentation.Slides[0].Shapes.Shapes, 0, 0, 100, 100, 12, "text");
        _ = Import(presentation);
    }

    [TestMethod]
    public void AWrappedTextBox_ComesBack()
    {
        Check([Box(50, 60, 300, 200, 14, Prose, Second)], Prose + "\n" + Second);
    }

    [TestMethod]
    [DataRow(TextAlignment.Center)]
    [DataRow(TextAlignment.Right)]
    [DataRow(TextAlignment.Justify)]
    public void Alignments_ComeBack(TextAlignment alignment)
    {
        using Presentation result = Check([shapes => AddParagraphs(shapes, 50, 60, 300, 200, 14, Prose, Second).ForEach(paragraph => paragraph.Properties.Alignment = alignment)], Prose + "\n" + Second);

        Assert.IsTrue(Paragraphs(result).All(paragraph => paragraph.Properties.Alignment == alignment));
    }

    [TestMethod]
    public void ATitleAndTwoColumns_AreThreeBoxesInOrder()
    {
        Check([Box(500, 150, 350, 300, 16, Second), Box(50, 150, 350, 300, 16, Prose), Box(50, 40, 800, 60, 36, "The title of the slide")], "The title of the slide|" + Prose + "|" + Second);
    }

    [TestMethod]
    public void ANestedList_ComesBack()
    {
        using Presentation result = Check(
            [
                shapes =>
                {
                    List<Paragraph> items = AddParagraphs(shapes, 50, 60, 400, 300, 18, "The first item of the list", "A deeper item under it that takes more than one line of this box", "Its neighbor", "The second item");
                    for (int i = 0; i < items.Count; i++)
                    {
                        ParagraphProperties properties = items[i].Properties;
                        bool isDeep = i is 1 or 2;
                        properties.Level = isDeep ? 1 : 0;
                        properties.MarginLeft = Length.FromPoints(isDeep ? 54 : 27);
                        properties.Indent = Length.FromPoints(-27);
                        properties.Bullet = isDeep ? new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 1) : new Bullet.Character("\u2022");
                    }
                },
            ],
            "The first item of the list\nA deeper item under it that takes more than one line of this box\nIts neighbor\nThe second item");

        ParagraphProperties[] formats = [.. Paragraphs(result).Select(static paragraph => paragraph.Properties)];
        Assert.AreEqual("0 1 1 0", string.Join(' ', formats.Select(static format => format.Level ?? 0)));
        Assert.AreEqual(2, formats.Count(static format => format.Bullet is Bullet.AutoNumber { Scheme: AutoNumberScheme.ArabicPeriod, StartAt: 1 }));
        Assert.AreEqual(2, formats.Count(static format => format.Bullet is Bullet.Character { Char: "\u2022" }));
        Assert.AreEqual(27, formats[0].MarginLeft!.Value.ToPoints(), 0.5);
        Assert.AreEqual(-27, formats[0].Indent!.Value.ToPoints(), 0.5);
    }

    [TestMethod]
    [DataRow(30.0)]
    [DataRow(270.0)]
    public void ATurnedBox_ComesBack(double angle)
    {
        Check(
            [
                shapes =>
                {
                    AutoShape shape = AddBox(shapes, 300, 200, 300, 80, 18, "A box that was turned by some angle and has two lines");
                    shape.Transform = shape.Transform! with { Rotation = Angle.FromDegrees(angle) };
                },
            ],
            "A box that was turned by some angle and has two lines");
    }

    [TestMethod]
    [DataRow("\u05DE\u05E6\u05D2\u05EA \u05D6\u05D5 \u05E0\u05D5\u05E6\u05E8\u05D4 \u05D1\u05E9\u05E0\u05EA 2024 \u05E2\u05DD Microsoft PowerPoint \u05D5\u05D4\u05D9\u05D0 \u05DB\u05D5\u05DC\u05DC\u05EA (\u05E9\u05DC\u05D5\u05E9) \u05E9\u05D5\u05E8\u05D5\u05EA \u05E9\u05DC \u05D8\u05E7\u05E1\u05D8", "Noto Sans Hebrew", DisplayName = "Hebrew")]
    [DataRow("\u0647\u0630\u0627 \u0627\u0644\u0639\u0631\u0636 \u0627\u0644\u062A\u0642\u062F\u064A\u0645\u064A \u064A\u062D\u062A\u0648\u064A \u0639\u0644\u0649 \u0646\u0635 \u0637\u0648\u064A\u0644 \u0628\u0627\u0644\u0644\u063A\u0629 \u0627\u0644\u0639\u0631\u0628\u064A\u0629 \u0648\u0647\u0648 \u0623\u0637\u0648\u0644 \u0645\u0646 \u0633\u0637\u0631 \u0648\u0627\u062D\u062F", "Noto Sans Arabic", DisplayName = "Arabic")]
    public void RightToLeftText_ComesBack(string text, string family)
    {
        using Presentation result = Check(
            [
                shapes =>
                {
                    foreach (Paragraph paragraph in AddParagraphs(shapes, 50, 60, 300, 200, 18, text))
                    {
                        paragraph.Properties.RightToLeft = true;
                        paragraph.Properties.Alignment = TextAlignment.Right;
                        paragraph.Runs.First().Properties.ComplexScript = new TextFont(family);
                    }
                },
            ],
            text);

        Assert.IsTrue(Paragraphs(result).Single().Properties.RightToLeft);
    }

    [TestMethod]
    [DataRow(VerticalTextKind.Horizontal)]
    [DataRow(VerticalTextKind.EastAsianVertical)]
    public void ChineseText_ComesBack(VerticalTextKind direction)
    {
        const string Text = "\u9019\u662F\u4E00\u6BB5\u8DB3\u5920\u9577\u7684\u4E2D\u6587\u6587\u5B57\uFF0C\u6240\u4EE5\u5B83\u6703\u5206\u6210\u5169\u884C\u986F\u793A\u5728\u6587\u5B57\u65B9\u584A\u88E1\u3002";
        using Presentation result = Check([shapes => AddBox(shapes, 100, 60, 280, 280, 20, Text).EnsureTextBody().Properties.VerticalType = direction], Text);

        Assert.AreEqual(direction == VerticalTextKind.EastAsianVertical, ((AutoShape)result.Slides[0].Shapes.Shapes.Single()).EnsureTextBody().Properties.VerticalType == VerticalTextKind.EastAsianVertical);
    }

    [TestMethod]
    public void RunFormats_ComeBack()
    {
        using Presentation result = Check(
            [
                static shapes =>
                {
                    Paragraph paragraph = AddBox(shapes, 50, 60, 600, 60, 24, "E = mc").EnsureTextBody().Paragraphs[0];
                    Add(paragraph, "2", static run => run.Baseline = Ratio.FromPercent(30));
                    Add(paragraph, " is ", static _ => { });
                    Add(paragraph, "underlined", static run => run.Underline = TextUnderline.Single);
                    Add(paragraph, " or ", static _ => { });
                    Add(paragraph, "struck", static run => run.Strike = TextStrike.Single);
                    Add(paragraph, " and ", static _ => { });
                    Add(paragraph, "spaced", static run => run.Spacing = Length.FromPoints(3));
                },
            ],
            "E = mc2 is underlined or struck and spaced");

        Run[] runs = [.. Paragraphs(result).Single().Runs];
        Assert.AreEqual(0.3, runs.Single(static run => run.Text == "2").Properties.Baseline!.Value.ToFraction(), 0.02);
        Assert.AreEqual(24, runs.Single(static run => run.Text == "2").Properties.Size!.Value.ToPoints(), 0.01);
        Assert.AreEqual("underlined", string.Concat(runs.Where(static run => run.Properties.Underline == TextUnderline.Single).Select(static run => run.Text)));
        Assert.AreEqual("struck", string.Concat(runs.Where(static run => run.Properties.Strike == TextStrike.Single).Select(static run => run.Text)));
        Assert.AreEqual(3, runs.Single(static run => run.Text.Contains("spaced", StringComparison.Ordinal)).Properties.Spacing!.Value.ToPoints(), 0.05);

        static void Add(Paragraph paragraph, string text, Action<RunProperties> format)
        {
            var properties = new RunProperties { Size = Length.FromPoints(24) };
            format(properties);
            _ = paragraph.AppendRun(text, properties);
        }
    }

    private static Action<ShapeCollection> Box(double x, double y, double width, double height, double size, params string[] paragraphs)
    {
        return shapes => AddParagraphs(shapes, x, y, width, height, size, paragraphs);
    }

    private static List<Paragraph> AddParagraphs(ShapeCollection shapes, double x, double y, double width, double height, double size, params string[] paragraphs)
    {
        TextBody body = AddBox(shapes, x, y, width, height, size, paragraphs[0]).EnsureTextBody();
        foreach (string text in paragraphs.Skip(1))
        {
            body.AddParagraph(text).Runs.First().Properties.Size = Length.FromPoints(size);
        }

        return [.. body.Paragraphs];
    }
    private static AutoShape AddBox(ShapeCollection shapes, double x, double y, double width, double height, double size, string text)
    {
        AutoShape shape = shapes.AddTextBox(TestDeck.Box(x, y, width, height), text);
        TextBody body = shape.EnsureTextBody();
        body.Properties.Wrap = TextWrapping.Square;
        foreach (Run run in body.Paragraphs.SelectMany(static paragraph => paragraph.Runs))
        {
            run.Properties.Size = Length.FromPoints(size);
        }

        return shape;
    }

    // Exports the shapes, rebuilds their text and compares it, boxes separated by bars and paragraphs by line ends, and the places of all words with those of the rebuilt slide.
    private static Presentation Check(IReadOnlyList<Action<ShapeCollection>> shapes, string expected)
    {
        using Presentation source = CreateDeck();
        foreach (Action<ShapeCollection> add in shapes)
        {
            add(source.Slides[0].Shapes.Shapes);
        }

        (TextPlan plan, IReadOnlyList<PlacedLine> before) = Import(source);
        Assert.AreEqual(expected, string.Join('|', plan.Items.Select(static item => item.Text)));

        Presentation result = CreateDeck();
        foreach (TextItem item in plan.Items)
        {
            _ = item.AddTo(result.Slides[0].Shapes.Shapes);
        }

        (_, IReadOnlyList<PlacedLine> after) = Import(result);
        Assert.AreEqual(string.Join('|', before.Select(static line => line.Text)), string.Join('|', after.Select(static line => line.Text)));
        for (int i = 0; i < before.Count; i++)
        {
            Assert.AreEqual(before[i].X, after[i].X, 1, before[i].Text);
            Assert.AreEqual(before[i].Y, after[i].Y, 1, before[i].Text);
            Assert.AreEqual(before[i].Length, after[i].Length, 1, before[i].Text);
        }

        return result;
    }

    private static Presentation CreateDeck()
    {
        var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Layouts.Single(static layout => layout.Name == "Blank"));
        return presentation;
    }

    private static IEnumerable<Paragraph> Paragraphs(Presentation presentation)
    {
        return presentation.Slides[0].Shapes.Shapes.OfType<AutoShape>().SelectMany(static shape => shape.EnsureTextBody().Paragraphs);
    }

    private static (TextPlan Plan, IReadOnlyList<PlacedLine> Lines) Import(Presentation presentation)
    {
        byte[] file = TestDeck.Export(presentation, TestDeck.Plain with { Rendering = new RenderOptions { Fonts = TestFonts.Options } }).File;
        DiagnosticsReporter reporter = new(new CollectingDiagnosticsSink());
        LimitGuard guard = new(reporter, CancellationToken.None) { Aggregator = new ImportDiagnosticAggregator(reporter, "test") };
        using var document = new PdfDocument(DocumentOpener.Open(file, null, reporter, guard));
        PdfPage page = document.Pages.Pages.Single();
        IFontProvider provider = TestFonts.Provider;
        var fonts = new PdfFontFactory(document.Store, document.Streams, provider);
        PageContent content = new ContentInterpreter(document, fonts).Interpret(page);
        PdfMatrix toSlide = PageToSlideTransform.Create(PageGeometry.Read(page, document.Store), 960, 540, PageFit.Stretch);
        List<PageMark> marks = [];
        Flatten(content.Marks, marks);
        TextPlan plan = new TextConverter(new TextConversionOptions { FindFont = fonts.FindEditable }, guard).Plan(marks, toSlide);

        List<PlacedLine> lines = [];
        IReadOnlyList<FramedGlyphs> frames = GlyphBoxes.Create(marks, toSlide, guard);
        var builder = new LineBuilder(new WordGrouper(frames.SelectMany(static frame => frame.Glyphs)), guard);
        foreach (TextLine line in frames.SelectMany(frame => builder.Build(frame.Frame, frame.Glyphs)))
        {
            PdfPoint start = line.Frame.ToSlide(line.Start, line.Baseline);
            lines.Add(new PlacedLine(line.Text, start.X, start.Y, line.End - line.Start));
        }

        return (plan, [.. lines.OrderBy(static line => line.Text, StringComparer.Ordinal)]);
    }

    private static void Flatten(IReadOnlyList<PageMark> marks, List<PageMark> flat)
    {
        foreach (PageMark mark in marks)
        {
            if (mark is GroupMark group)
            {
                Flatten(group.Marks, flat);
            }
            else
            {
                flat.Add(mark);
            }
        }
    }

    private sealed record PlacedLine(string Text, double X, double Y, double Length);
}
