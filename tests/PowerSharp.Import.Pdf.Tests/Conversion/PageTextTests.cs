// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of the text of whole pages: its place among the shapes, its links and the layer over a picture (T31.19.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-276")]
[Requirement("FR-IMP-310")]
public sealed partial class PageTextTests
{
    // Every glyph is half an em wide.
    private static readonly string s_font = "<< /Type /Font /Subtype /TrueType /BaseFont /Unknown /Encoding /WinAnsiEncoding /FirstChar 32 /LastChar 126 /Widths ["
        + string.Join(' ', Enumerable.Repeat("500", 95)) + "] /FontDescriptor << /Type /FontDescriptor /FontName /Unknown /Flags 32 /Ascent 800 /Descent -200 >> >>";

    private static byte[] Page(string content, string entries = "", string resources = "", string catalog = "")
    {
        return PdfPagesFile.Create(catalog, [(content, $"/Resources << /Font << /F {s_font} >> {resources} >> {entries}")]);
    }

    private static string Text(int x, int y, string text, string state = "")
    {
        return $" BT /F 10 Tf {state} {x} {y} Td ({text}) Tj ET ";
    }

    private static string Kinds(PdfImportResult result)
    {
        return string.Join(' ', result.Slides[0].Shapes.Shapes.Select(static shape => shape.Name.Split(' ')[0]));
    }

    private static string SlideXml(Presentation presentation)
    {
        using var file = new MemoryStream();
        presentation.Save(file, DocumentFormat.Pptx);
        file.Position = 0;
        using var archive = new ZipArchive(file);
        using var reader = new StreamReader(archive.GetEntry("ppt/slides/slide1.xml")!.Open());
        return reader.ReadToEnd();
    }

    [TestMethod]
    public void TextBoxes_StandBetweenTheShapesInPaintingOrder()
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(
            presentation, Page("1 0 0 rg 0 0 100 50 re f 0 g" + Text(10, 20, "Hello") + "0 0 1 rg 20 0 5 50 re f", catalog: "/Lang (fr-FR)"));
        ImportedUnitReport unit = result.Report.Units.Single();
        Assert.AreEqual((2, 1, 0), (unit.Shapes, unit.TextBoxes, unit.Pictures));
        var box = (AutoShape)result.Slides[0].Shapes.Shapes[1];
        Assert.IsTrue(box.IsTextBox);
        Assert.AreEqual("Hello", box.TextBody!.GetPlainText());
        Assert.Contains("lang=\"fr-FR\"", SlideXml(presentation));
    }

    [TestMethod]
    [DataRow(TextGrouping.Blocks, 1)]
    [DataRow(TextGrouping.Lines, 2)]
    public void TheGrouping_DecidesTheNumberOfTextBoxes(TextGrouping grouping, int expected)
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(
            presentation, Page(Text(10, 50, "First line here") + Text(10, 38, "second line")), new PdfImportOptions { TextGrouping = grouping });
        Assert.AreEqual(expected, result.Report.Units[0].TextBoxes);
    }

    [TestMethod]
    [Requirement("FR-IMP-320")]
    [DataRow(InvisibleTextPolicy.Drop, 0, false)]
    [DataRow(InvisibleTextPolicy.KeepTransparent, 1, true)]
    [DataRow(InvisibleTextPolicy.MakeVisible, 1, false)]
    public void InvisibleText_FollowsThePolicy(InvisibleTextPolicy policy, int expected, bool transparent)
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, Page(Text(10, 20, "Hello", "3 Tr")), new PdfImportOptions { InvisibleText = policy });
        Assert.AreEqual(expected, result.Report.Units[0].TextBoxes);
        Assert.AreEqual(transparent, SlideXml(presentation).Contains("<a:alpha val=\"0\" />", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-IMP-321")]
    public void Outlines_AreShapesWithTheTextAsAlternative()
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(
            presentation, Page(Text(10, 20, "Hello")), new PdfImportOptions { TextMode = PdfTextMode.Outlines, Fonts = TestFonts.Options });
        ImportedUnitReport unit = result.Report.Units.Single();
        Assert.AreEqual((1, 0), (unit.Shapes, unit.TextBoxes));
        Assert.AreEqual("Hello", result.Slides[0].Shapes.Shapes.Single().AltText);
    }

    [TestMethod]
    [Requirement("FR-IMP-261")]
    public void ALinkOnText_IsInTheTextAndAnyOtherIsAShape()
    {
        const string Annotations = "/Annots [<< /Subtype /Link /Rect [9 15 36 32] /A << /S /URI /URI (https://example.com/a) >> >>"
            + " << /Subtype /Link /Rect [100 50 120 60] /A << /S /URI /URI (https://example.com/b) >> >>]";
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, Page(Text(10, 20, "Hello world"), Annotations));
        Assert.AreEqual((1, 1), (result.Report.Units[0].TextBoxes, result.Report.Units[0].Shapes));
        Assert.AreEqual("https://example.com/b", result.Slides[0].Shapes.Shapes[1].ClickAction!.Url);
        string[] linked = [.. Runs().Matches(SlideXml(presentation)).Where(static run => run.Value.Contains("hlinkClick", StringComparison.Ordinal)).Select(static run => run.Groups[1].Value)];
        Assert.AreSequenceEqual(["Hello"], linked);
    }

    [TestMethod]
    [Requirement("FR-IMP-330")]
    [DataRow(true, 1, 0)]
    [DataRow(false, 0, 4)]
    public void AGridOfLines_IsATableOnRequest(bool detects, int tables, int texts)
    {
        const string Grid = "1 w 10 10 m 130 10 l 10 40 m 130 40 l 10 70 m 130 70 l 10 10 m 10 70 l 70 10 m 70 70 l 130 10 m 130 70 l S";
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(
            presentation, Page(Grid + Text(15, 50, "A") + Text(75, 50, "B") + Text(15, 20, "C") + Text(75, 20, "D")), new PdfImportOptions { DetectTables = detects });
        ImportedUnitReport unit = result.Report.Units.Single();
        Assert.AreEqual((tables, texts), (unit.Tables, unit.TextBoxes));
        Assert.AreEqual(detects ? 0 : 1, unit.Shapes);
    }

    // The first word goes through the middle line of the grid; the two columns are closer to each other than columns are.
    [TestMethod]
    [Requirement("FR-IMP-313")]
    [Requirement("FR-IMP-332")]
    public void AnUnclearStructure_IsReportedOnceForAPage()
    {
        const string Grid = "1 w 10 10 m 130 10 l 10 40 m 130 40 l 10 70 m 130 70 l 10 10 m 10 70 l 70 10 m 70 70 l 130 10 m 130 70 l S";
        Assert.AreEqual("1:1/0", Report(Page(Grid + Text(15, 50, "Much too long") + Text(15, 20, "C") + Text(75, 20, "D")), true));
        Assert.AreEqual(string.Empty, Report(Page(Grid + Text(15, 50, "Much too long")), false), "No table was asked for.");
        Assert.AreEqual(string.Empty, Report(Page(Grid), true), "A grid without text is a drawing.");
        Assert.AreEqual(string.Empty, Report(Page(Grid + Text(15, 50, "A") + Text(75, 50, "B") + Text(15, 20, "C") + Text(75, 20, "D")), true));

        // Lines of different heights that overlap, with a gap of 5 points between them.
        string beside = Text(10, 50, "aaaa") + Text(35, 46, "bbbb") + Text(10, 38, "cccccc") + Text(45, 34, "dddd");
        Assert.AreEqual("1:0/4", Report(Page(beside), true));
        Assert.AreEqual(string.Empty, Report(Page(beside), true, TextGrouping.Lines));

        static string Report(byte[] pdf, bool detects, TextGrouping grouping = TextGrouping.Blocks)
        {
            using var presentation = Presentation.Create();
            var sink = new CollectingDiagnosticsSink();
            PdfImportResult result = PdfImporter.ImportPages(
                presentation, pdf, new PdfImportOptions { DetectTables = detects, TextGrouping = grouping, Diagnostics = new DiagnosticsOptions { Sink = sink } });
            Diagnostic? found = sink.Diagnostics.SingleOrDefault(static diagnostic => diagnostic.Code.Value == "PS3123");
            Assert.AreEqual(found is not null, result.Report.DiagnosticCounts.ContainsKey("PS3123"));
            Assert.AreEqual(DiagnosticSeverity.Info, found?.Severity ?? DiagnosticSeverity.Info);
            return found is null ? string.Empty : $"{found.Occurrences}:{string.Join('/', found.Arguments.Select(static argument => argument.Value))}";
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-317")]
    public void TheDefaultsOfTheTheme_AreNotForImportedText()
    {
        using var presentation = Presentation.Create();
        ObjectDefaults defaults = presentation.Masters[0].Theme.ObjectDefaults;
        defaults.Text = CreateDefaults();
        defaults.Shape = CreateDefaults();
        const string Annotations = "/Annots [<< /Subtype /Link /Rect [100 50 120 60] /A << /S /URI /URI (https://example.com/b) >> >>]";
        _ = PdfImporter.ImportPages(presentation, Page(Text(10, 20, "Hello"), Annotations));
        string xml = SlideXml(presentation);
        Assert.Contains("Hello", xml);
        Assert.Contains("name=\"Link ", xml);
        Assert.DoesNotContain("lvl1pPr", xml);
        Assert.DoesNotContain("numCol", xml);
        Assert.DoesNotContain("<p:style>", xml);

        static Themes.ShapeDefaults CreateDefaults()
        {
            var result = new Themes.ShapeDefaults
            {
                Style = new ShapeStyleReference { Effect = new StyleMatrixReference(2, ColorSpec.FromHex("FF0000")) },
            };
            result.BodyProperties.ColumnCount = 2;
            result.ListStyle.GetOrCreateLevel(0).Alignment = TextAlignment.Right;
            return result;
        }
    }

    [TestMethod]
    public void ALineUnderText_IsNoShape()
    {
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, Page(Text(10, 20, "Hello") + "0.5 w 10 18.5 m 35 18.5 l S"));
        Assert.AreEqual((0, 1), (result.Report.Units[0].Shapes, result.Report.Units[0].TextBoxes));
        Assert.Contains("u=\"sng\"", SlideXml(presentation));
    }

    // A gradient around a center is the same in every direction. The cells of a pattern are red, and text has no pictures.
    [TestMethod]
    [Requirement("FR-IMP-319")]
    public void PatternsOfText_BecomeGradientsOrTheirAverage()
    {
        const string Radial = "<< /PatternType 2 /Shading << /ShadingType 3 /ColorSpace /DeviceRGB /Coords [22 63 0 22 63 20] /Extend [true true]"
            + " /Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> >> >>";
        byte[] pdf = PdfPagesFile.Create(
            string.Empty,
            [("/Pattern cs /P scn" + Text(10, 60, "Round") + "/T scn" + Text(10, 20, "Cells"), $"/Resources << /Font << /F {s_font} >> /Pattern << /P {Radial} /T 3 0 R >> >>")],
            ("<< /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 4 4] /XStep 4 /YStep 4 /Resources << >> >>", Encoding.ASCII.GetBytes("1 0 0 rg 0 0 4 4 re f")));
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, pdf, new PdfImportOptions { TextGrouping = TextGrouping.Lines, Rasterizer = ListRun.CreateRasterizer });
        string[] runs = [.. Runs().Matches(SlideXml(presentation)).Select(static run => run.Value)];
        Assert.HasCount(2, runs);
        Assert.Contains("<a:path path=\"circle\"", runs[0]);
        Assert.Contains("<a:solidFill><a:srgbClr val=\"FF0000\" /></a:solidFill>", runs[1]);
        Assert.AreEqual(1, result.Report.DiagnosticCounts["PS3110"]);
        Assert.IsEmpty(presentation.Images);
    }

    [TestMethod]
    public void ThePictureWithText_HasTransparentTextBelowTheLinks()
    {
        const string Annotations = "/Annots [<< /Subtype /Link /Rect [9 15 36 32] /A << /S /URI /URI (https://example.com/a) >> >>]";
        byte[] pdf = Page("1 0 0 rg 0 0 100 50 re f 0 g" + Text(10, 20, "Hello world") + Text(10, 70, "Scan", "3 Tr") + Text(-500, 70, "Outside"), Annotations);
        using var presentation = Presentation.Create();
        PdfImportResult result = PdfImporter.ImportPages(presentation, pdf, new PdfImportOptions { Mode = PdfImportMode.PictureWithText, Rasterizer = ListRun.CreateRasterizer });
        ImportedUnitReport unit = result.Report.Units.Single();
        Assert.AreEqual((1, 2, 1), (unit.Shapes, unit.TextBoxes, unit.Pictures));
        Shape[] shapes = [.. result.Slides[0].Shapes.Shapes];
        _ = Assert.IsInstanceOfType<PictureFrame>(shapes[0]);
        Assert.AreEqual("https://example.com/a", shapes[3].ClickAction!.Url);
        Assert.AreSequenceEqual(["Hello world", "Scan"], shapes[1..3].Select(static shape => ((AutoShape)shape).TextBody!.GetPlainText()).Order(StringComparer.Ordinal));

        MatchCollection runs = Runs().Matches(SlideXml(presentation));
        Assert.HasCount(2, runs);
        Assert.IsTrue(runs.All(static run => run.Value.Contains("<a:alpha val=\"0\" />", StringComparison.Ordinal) && !run.Value.Contains("hlinkClick", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ThePictureWithText_KeepsToTheLimitAndThePolicy()
    {
        byte[] pdf = Page(Text(10, 20, "Hello") + Text(100, 70, "Scan", "3 Tr"));
        var options = new PdfImportOptions { Mode = PdfImportMode.PictureWithText, Rasterizer = ListRun.CreateRasterizer };
        using var presentation = Presentation.Create();
        PdfImportResult limited = PdfImporter.ImportPages(presentation, pdf, options with { MaxShapesPerSlide = 1 });
        Assert.AreEqual((0, 1, 1), (limited.Report.Units[0].TextBoxes, limited.Report.Units[0].Pictures, limited.Report.DiagnosticCounts["PS3119"]));

        PdfImportResult dropped = PdfImporter.ImportPages(presentation, pdf, options with { InvisibleText = InvisibleTextPolicy.Drop });
        Assert.AreEqual("Picture TextBox", Kinds(dropped));
    }

    [GeneratedRegex("<a:r>.*?<a:t>(.*?)</a:t></a:r>", RegexOptions.Singleline)]
    private static partial Regex Runs();
}
