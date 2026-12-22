// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx.Parts;

/// <summary>
/// Tests of the presentation properties part (<see cref="PresPropsPartMapper"/>, T21.04.06, FR-PPTX-137, SR-DOM-100 to SR-DOM-103): <c>p:showPr</c> with each show mode, each range, the
/// pen and laser colors and the media controls, <c>p:prnPr</c>, and the preserved <c>p:htmlPubPr</c>, <c>p:webPr</c>, <c>p:clrMru</c> and extensions, read into the slide show and print
/// settings of a presentation and written back. The documents and the expected texts are written by hand from ECMA-376 Part 1 section 19.2.1.26 and [MS-PPTX] 2.2.4 and 2.2.6.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-137")]
[Requirement("SR-DOM-100")]
[Requirement("SR-DOM-101")]
[Requirement("SR-DOM-102")]
[Requirement("SR-DOM-103")]
public sealed class PresPropsPartMapperTests
{
    private const string PartName = "/ppt/presProps.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string X = "urn:test:x";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    // p14 joins the understood namespaces of the reader at M4 (spec 06); here the reader of a deck of that milestone is used.
    private static readonly MceOptions s_mce = new() { Understood = PptxUnderstoodNamespaces.Default.With(P14) };

    private static readonly Guid s_seed = new("0b6c0f5e-6a4c-4d0a-8e55-2f2b1d3a9c10");

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // One read of one part into a new presentation (optionally prepared by the test): what was read, kept and reported.
    private sealed class Loaded : IDisposable
    {
        public Loaded(string xml, Action<Presentation>? prepare = null)
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            prepare?.Invoke(Presentation);
            Sink = new RecordingDiagnosticsSink();
            PartNode = new TestNode("presProps part");
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(scope, mceOptions: s_mce);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
            var recorder = new PreservedXmlRecorder(reader, PartNode, scope);
            PresPropsPartMapper.Read(context, reader, Presentation, recorder);
            while (reader.Read())
            {
            }

            recorder.Complete();
        }

        public Presentation Presentation { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public TestNode PartNode { get; }

        public SlideShowSettings Show => Presentation.SlideShow;

        public PrintSettings Print => Presentation.Print;

        public string Write()
        {
            return WritePart(Presentation, PartNode);
        }

        public void Dispose()
        {
            Presentation.Dispose();
        }
    }

    private static string WritePart(Presentation presentation, ModelNode? partNode)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            var emitter = new PreservedXmlEmitter(scope);
            PresPropsPartMapper.Write(writer, emitter, presentation, partNode);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // Preserved fragments of other namespaces are written as self-contained XML with their own declarations: the comparison is of the infoset (names, attribute order, text)
    // without the declarations.
    private static void AssertSameXml(string expected, string actual)
    {
        XElement expectedRoot = WithoutDeclarations(expected);
        XElement actualRoot = WithoutDeclarations(actual);
        Assert.IsTrue(XNode.DeepEquals(expectedRoot, actualRoot), actual);
    }

    private static XElement WithoutDeclarations(string xml)
    {
        XElement root = XDocument.Parse(xml).Root!;
        foreach (XElement element in root.DescendantsAndSelf())
        {
            element.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        }

        return root;
    }

    private static string Part(string content, string extraNamespaces = "")
    {
        return Declaration + "<p:presentationPr xmlns:p=\"" + P + "\"" + extraNamespaces + ">" + content + "</p:presentationPr>";
    }

    private static string ShowPart(string showPr)
    {
        return Part(showPr, " xmlns:a=\"" + A + "\" xmlns:p14=\"" + P14 + "\" xmlns:x=\"" + X + "\"");
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    // ---- reading the show -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_ShowFlagsAndPresenterMode_MapEveryAttribute()
    {
        using var loaded = new Loaded(ShowPart("<p:showPr loop=\"1\" showNarration=\"1\" showAnimation=\"0\" useTimings=\"0\"><p:present/><p:sldAll/></p:showPr>"));

        SlideShowSettings show = loaded.Show;
        Assert.AreEqual(SlideShowMode.Presenter, show.Mode);
        Assert.AreEqual(true, show.Loop);
        Assert.AreEqual(true, show.ShowNarration);
        Assert.AreEqual(false, show.ShowAnimation);
        Assert.AreEqual(false, show.UseTimings);
        Assert.AreEqual(SlideShowRangeKind.All, show.Range.Kind);
        Assert.IsNull(show.PenColor);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ShowWithoutAttributes_DeclaresNothing()
    {
        using var loaded = new Loaded(ShowPart("<p:showPr><p:present/><p:sldAll/></p:showPr>"));

        SlideShowSettings show = loaded.Show;
        Assert.IsNull(show.Loop);
        Assert.IsNull(show.ShowNarration);
        Assert.IsNull(show.ShowAnimation);
        Assert.IsNull(show.UseTimings);
        Assert.IsNull(show.PenColor);
        Assert.IsNull(show.LaserColor);
        Assert.IsNull(show.ShowMediaControls);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_BrowseMode_KeepsTheScrollbarFlag()
    {
        using var hidden = new Loaded(ShowPart("<p:showPr><p:browse showScrollbar=\"0\"/><p:sldAll/></p:showPr>"));
        using var declaredDefault = new Loaded(ShowPart("<p:showPr><p:browse showScrollbar=\"1\"/><p:sldAll/></p:showPr>"));
        using var absent = new Loaded(ShowPart("<p:showPr><p:browse/><p:sldAll/></p:showPr>"));

        Assert.AreEqual(SlideShowMode.Browsed, hidden.Show.Mode);
        Assert.AreEqual(false, hidden.Show.ShowScrollbar);
        Assert.AreEqual(true, declaredDefault.Show.ShowScrollbar);
        Assert.AreEqual(SlideShowMode.Browsed, absent.Show.Mode);
        Assert.IsNull(absent.Show.ShowScrollbar);
    }

    [TestMethod]
    public void Read_KioskMode_RestartIsInMilliseconds()
    {
        using var ninetySeconds = new Loaded(ShowPart("<p:showPr><p:kiosk restart=\"90000\"/><p:sldAll/></p:showPr>"));
        using var immediate = new Loaded(ShowPart("<p:showPr><p:kiosk restart=\"0\"/><p:sldAll/></p:showPr>"));
        using var largest = new Loaded(ShowPart("<p:showPr><p:kiosk restart=\"4294967295\"/><p:sldAll/></p:showPr>"));
        using var absent = new Loaded(ShowPart("<p:showPr><p:kiosk/><p:sldAll/></p:showPr>"));

        Assert.AreEqual(SlideShowMode.Kiosk, ninetySeconds.Show.Mode);
        Assert.AreEqual(TimeSpan.FromSeconds(90), ninetySeconds.Show.KioskRestart);
        Assert.AreEqual(TimeSpan.Zero, immediate.Show.KioskRestart);
        Assert.AreEqual(TimeSpan.FromMilliseconds(uint.MaxValue), largest.Show.KioskRestart);
        Assert.IsNull(absent.Show.KioskRestart);
    }

    [TestMethod]
    public void Read_ShowWithoutModeAndRange_ReadsAsPresenterAndAllSlides()
    {
        using var loaded = new Loaded(ShowPart("<p:showPr loop=\"1\"/>"));

        Assert.AreEqual(SlideShowMode.Presenter, loaded.Show.Mode);
        Assert.AreEqual(SlideShowRangeKind.All, loaded.Show.Range.Kind);
        Assert.AreEqual(true, loaded.Show.Loop);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_SlideRange_KeepsTheNumbers()
    {
        using var loaded = new Loaded(ShowPart("<p:showPr><p:present/><p:sldRg st=\"2\" end=\"5\"/></p:showPr>"));

        Assert.AreEqual(SlideShowRangeKind.Slides, loaded.Show.Range.Kind);
        Assert.AreEqual(2, loaded.Show.Range.Start);
        Assert.AreEqual(5, loaded.Show.Range.End);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_SlideRangeThatEndsBeforeItStarts_IsRepairedAndReported()
    {
        using var loaded = new Loaded(ShowPart("<p:showPr><p:present/><p:sldRg st=\"5\" end=\"2\"/></p:showPr>"));

        Assert.AreEqual(SlideShowRangeKind.Slides, loaded.Show.Range.Kind);
        Assert.AreEqual(5, loaded.Show.Range.Start);
        Assert.AreEqual(5, loaded.Show.Range.End);
        Assert.AreEqual(1, loaded.Sink.With("PS0410").Count);
    }

    [TestMethod]
    public void Read_CustomShowRange_ResolvesTheShowById()
    {
        // The IDs of the custom shows follow the ID seed, so a presentation that is built the same way gives the same ID.
        using var probe = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        uint id = probe.CustomShows.Add("Short", [AddSlide(probe)]).Id;
        string xml = ShowPart("<p:showPr><p:present/><p:custShow id=\"" + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"/></p:showPr>");

        using var loaded = new Loaded(xml, presentation => _ = presentation.CustomShows.Add("Short", [AddSlide(presentation)]));

        Assert.AreEqual(SlideShowRangeKind.CustomShow, loaded.Show.Range.Kind);
        Assert.AreEqual("Short", loaded.Show.Range.Show!.Name);
        Assert.AreEqual(id, loaded.Show.Range.Show.Id);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_CustomShowRangeWithAnUnknownId_RunsAllSlidesAndReports()
    {
        using var loaded = new Loaded(ShowPart("<p:showPr><p:present/><p:custShow id=\"4242\"/></p:showPr>"));

        Assert.AreEqual(SlideShowRangeKind.All, loaded.Show.Range.Kind);
        loaded.Sink.AssertCodes("PS0706");
    }

    [TestMethod]
    public void Read_PenColor_ReadsTheColorChoice()
    {
        using var loaded = new Loaded(ShowPart("<p:showPr><p:present/><p:sldAll/><p:penClr><a:srgbClr val=\"00B050\"/></p:penClr></p:showPr>"));

        ColorSpec? pen = loaded.Show.PenColor;
        Assert.IsNotNull(pen);
        Assert.AreEqual(ColorKind.Srgb, pen.Kind);
        Assert.AreEqual(new Rgb24(0x00, 0xB0, 0x50), pen.Srgb);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_LaserColorAndMediaControlsExtensions_MapToTheShow()
    {
        string xml = ShowPart(
            "<p:showPr><p:present/><p:sldAll/>"
            + "<p:extLst>"
            + "<p:ext uri=\"{EC167BDD-8182-4AB7-AECC-EB403E3ABB37}\"><p14:laserClr><a:srgbClr val=\"FF0000\"/></p14:laserClr></p:ext>"
            + "<p:ext uri=\"{2FDB2607-1784-4EEB-B798-7EB5836EED8A}\"><p14:showMediaCtrls val=\"0\"/></p:ext>"
            + "</p:extLst></p:showPr>");

        using var loaded = new Loaded(xml);

        ColorSpec? laser = loaded.Show.LaserColor;
        Assert.IsNotNull(laser);
        Assert.AreEqual(new Rgb24(0xFF, 0x00, 0x00), laser.Srgb);
        Assert.AreEqual(false, loaded.Show.ShowMediaControls);
        Assert.IsFalse(loaded.Show.HasPreserved);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_MediaControlsWithoutVal_ReadsAsTrue()
    {
        string xml = ShowPart("<p:showPr><p:present/><p:sldAll/><p:extLst><p:ext uri=\"{2FDB2607-1784-4EEB-B798-7EB5836EED8A}\"><p14:showMediaCtrls/></p:ext></p:extLst></p:showPr>");

        using var loaded = new Loaded(xml);

        Assert.AreEqual(true, loaded.Show.ShowMediaControls);
    }

    // ---- reading the print settings ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_PrintSettings_MapEveryAttribute()
    {
        using var loaded = new Loaded(Part("<p:prnPr prnWhat=\"handouts6\" clrMode=\"gray\" hiddenSlides=\"1\" scaleToFitPaper=\"1\" frameSlides=\"1\"/>"));

        PrintSettings print = loaded.Print;
        Assert.AreEqual(PrintWhat.Handouts6, print.What);
        Assert.AreEqual(PrintColorMode.Grayscale, print.ColorMode);
        Assert.AreEqual(true, print.PrintHiddenSlides);
        Assert.AreEqual(true, print.ScaleToFitPaper);
        Assert.AreEqual(true, print.FrameSlides);
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_PrintWhatAndColorTokens_CoverEveryValueOfTheSchema()
    {
        string[] whatTokens = ["slides", "handouts1", "handouts2", "handouts3", "handouts4", "handouts6", "handouts9", "notes", "outline"];
        PrintWhat[] whatValues =
        [
            PrintWhat.Slides, PrintWhat.Handouts1, PrintWhat.Handouts2, PrintWhat.Handouts3, PrintWhat.Handouts4, PrintWhat.Handouts6, PrintWhat.Handouts9, PrintWhat.Notes, PrintWhat.Outline,
        ];
        for (int i = 0; i < whatTokens.Length; i++)
        {
            using var loaded = new Loaded(Part("<p:prnPr prnWhat=\"" + whatTokens[i] + "\"/>"));
            Assert.AreEqual(whatValues[i], loaded.Print.What, whatTokens[i]);
        }

        string[] colorTokens = ["bw", "gray", "clr"];
        PrintColorMode[] colorValues = [PrintColorMode.BlackAndWhite, PrintColorMode.Grayscale, PrintColorMode.Color];
        for (int i = 0; i < colorTokens.Length; i++)
        {
            using var loaded = new Loaded(Part("<p:prnPr clrMode=\"" + colorTokens[i] + "\"/>"));
            Assert.AreEqual(colorValues[i], loaded.Print.ColorMode, colorTokens[i]);
        }
    }

    [TestMethod]
    public void Read_PrintWithAnUnknownToken_IsIgnoredAndReported()
    {
        using var loaded = new Loaded(Part("<p:prnPr prnWhat=\"posters\" clrMode=\"clr\"/>"));

        Assert.IsNull(loaded.Print.What);
        Assert.AreEqual(PrintColorMode.Color, loaded.Print.ColorMode);
        Assert.AreEqual(1, loaded.Sink.With("PS0410").Count);
    }

    [TestMethod]
    public void Read_PrintWithoutAttributes_DeclaresNothing()
    {
        using var loaded = new Loaded(Part("<p:prnPr/>"));

        Assert.IsNull(loaded.Print.What);
        Assert.IsNull(loaded.Print.ColorMode);
        Assert.IsNull(loaded.Print.PrintHiddenSlides);
        Assert.IsNull(loaded.Print.ScaleToFitPaper);
        Assert.IsNull(loaded.Print.FrameSlides);
    }

    // ---- the root ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_ARootThatIsNotPresentationPr_IsReportedAndNothingIsRead()
    {
        string xml = Declaration + "<p:viewPr xmlns:p=\"" + P + "\"><p:prnPr prnWhat=\"notes\"/></p:viewPr>";

        using var loaded = new Loaded(xml);

        loaded.Sink.AssertCodes("PS2108");
        Assert.IsNull(loaded.Print.What);
    }

    [TestMethod]
    public void Read_AnEmptyPart_LeavesTheSettingsUndeclared()
    {
        using var loaded = new Loaded(Part(string.Empty));

        Assert.AreEqual(SlideShowMode.Presenter, loaded.Show.Mode);
        Assert.IsNull(loaded.Print.What);
        loaded.Sink.AssertNone();
    }

    // ---- round trips ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RoundTrip_EverythingInSchemaOrder_ComesBackAsWritten()
    {
        string xml = Declaration
            + "<p:presentationPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:p14=\"" + P14 + "\">"
            + "<p:prnPr prnWhat=\"handouts4\" clrMode=\"bw\" hiddenSlides=\"1\" scaleToFitPaper=\"0\" frameSlides=\"1\"/>"
            + "<p:showPr loop=\"1\" showNarration=\"0\" showAnimation=\"1\" useTimings=\"0\">"
            + "<p:kiosk restart=\"120000\"/>"
            + "<p:sldRg st=\"2\" end=\"6\"/>"
            + "<p:penClr><a:srgbClr val=\"FF0000\"/></p:penClr>"
            + "<p:extLst>"
            + "<p:ext uri=\"{EC167BDD-8182-4AB7-AECC-EB403E3ABB37}\"><p14:laserClr><a:srgbClr val=\"00FF00\"/></p14:laserClr></p:ext>"
            + "<p:ext uri=\"{2FDB2607-1784-4EEB-B798-7EB5836EED8A}\"><p14:showMediaCtrls val=\"0\"/></p:ext>"
            + "</p:extLst>"
            + "</p:showPr>"
            + "</p:presentationPr>";

        using var loaded = new Loaded(xml);

        AssertSameXml(xml, loaded.Write());
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void RoundTrip_EveryShowMode_IsWrittenWithItsOwnElement()
    {
        string[] modes = ["<p:present/>", "<p:browse showScrollbar=\"0\"/>", "<p:browse/>", "<p:kiosk restart=\"300000\"/>", "<p:kiosk/>"];
        foreach (string mode in modes)
        {
            string xml = Declaration + "<p:presentationPr xmlns:p=\"" + P + "\"><p:showPr>" + mode + "<p:sldAll/></p:showPr></p:presentationPr>";

            using var loaded = new Loaded(xml);

            AssertSameXml(xml, loaded.Write());
        }
    }

    [TestMethod]
    public void RoundTrip_EveryRange_IsWrittenWithItsOwnElement()
    {
        string[] ranges = ["<p:sldAll/>", "<p:sldRg st=\"1\" end=\"3\"/>"];
        foreach (string range in ranges)
        {
            string xml = Declaration + "<p:presentationPr xmlns:p=\"" + P + "\"><p:showPr><p:present/>" + range + "</p:showPr></p:presentationPr>";

            using var loaded = new Loaded(xml);

            AssertSameXml(xml, loaded.Write());
        }
    }

    [TestMethod]
    public void RoundTrip_ACustomShowRange_IsWrittenWithTheIdOfTheShow()
    {
        using var probe = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        Slide probeSlide = AddSlide(probe);
        uint id = probe.CustomShows.Add("Short", [probeSlide]).Id;
        string xml = Declaration
            + "<p:presentationPr xmlns:p=\"" + P + "\"><p:showPr><p:present/><p:custShow id=\"" + id.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"/></p:showPr></p:presentationPr>";

        using var loaded = new Loaded(
            xml,
            presentation =>
            {
                Slide slide = AddSlide(presentation);
                _ = presentation.CustomShows.Add("Short", [slide]);
            });

        Assert.AreEqual(SlideShowRangeKind.CustomShow, loaded.Show.Range.Kind);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_PreservedHtmlWebAndRecentColors_StayWhereTheyStood()
    {
        string xml = Declaration
            + "<p:presentationPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">"
            + "<p:htmlPubPr showSpeakerNotes=\"1\" pubBrowser=\"v4\"><p:sldAll/><p:titleTitle>Deck</p:titleTitle></p:htmlPubPr>"
            + "<p:webPr encoding=\"utf-8\" allowPng=\"1\"/>"
            + "<p:prnPr prnWhat=\"notes\"/>"
            + "<p:showPr loop=\"1\"><p:present/><p:sldAll/></p:showPr>"
            + "<p:clrMru><a:srgbClr val=\"123456\"/><a:schemeClr val=\"accent2\"/></p:clrMru>"
            + "</p:presentationPr>";

        using var loaded = new Loaded(xml);

        Assert.IsTrue(loaded.PartNode.HasPreserved);
        Assert.AreEqual(PrintWhat.Notes, loaded.Print.What);
        Assert.AreEqual(true, loaded.Show.Loop);
        AssertSameXml(xml, loaded.Write());
        loaded.Sink.AssertNone();
    }

    [TestMethod]
    public void RoundTrip_ExtensionsOfThePartAndOfTheShow_KeepTheirOrderAndTheBrowseModeExtension()
    {
        string xml = Declaration
            + "<p:presentationPr xmlns:p=\"" + P + "\" xmlns:p14=\"" + P14 + "\" xmlns:x=\"" + X + "\">"
            + "<p:showPr>"
            + "<p:present/><p:sldAll/>"
            + "<p:extLst>"
            + "<p:ext uri=\"{F99C55AA-B7CB-42B0-86F8-08522FDF87E8}\"><p14:browseMode showStatus=\"1\"/></p:ext>"
            + "<p:ext uri=\"{2FDB2607-1784-4EEB-B798-7EB5836EED8A}\"><p14:showMediaCtrls val=\"1\"/></p:ext>"
            + "<p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:later a=\"1\"/></p:ext>"
            + "</p:extLst>"
            + "</p:showPr>"
            + "<p:extLst>"
            + "<p:ext uri=\"{66666666-7777-8888-9999-000000000000}\"><x:first/></p:ext>"
            + "<p:ext uri=\"{E76CE94A-603C-4142-B9EB-6D1370010A27}\"><p14:discardImageEditData val=\"0\"/></p:ext>"
            + "</p:extLst>"
            + "</p:presentationPr>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(true, loaded.Show.ShowMediaControls);
        Assert.IsTrue(loaded.Show.HasPreserved);
        Assert.IsTrue(loaded.PartNode.HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_UnknownAttributesAndChildrenOfShowAndPrint_AreKeptInPlace()
    {
        string xml = Declaration
            + "<p:presentationPr xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\" x:version=\"3\">"
            + "<x:first/>"
            + "<p:prnPr prnWhat=\"outline\" x:paper=\"a4\"><x:inPrint/></p:prnPr>"
            + "<x:between/>"
            + "<p:showPr loop=\"1\" x:mode=\"fast\">"
            + "<x:beforeMode/>"
            + "<p:browse/>"
            + "<x:beforeRange/>"
            + "<p:sldAll/>"
            + "<x:afterRange/>"
            + "</p:showPr>"
            + "<x:last/>"
            + "</p:presentationPr>";

        using var loaded = new Loaded(xml);

        Assert.IsTrue(loaded.Show.HasPreserved);
        Assert.IsTrue(loaded.Print.HasPreserved);
        Assert.IsTrue(loaded.PartNode.HasPreserved);
        AssertSameXml(xml, loaded.Write());
    }

    [TestMethod]
    public void RoundTrip_AnEmptyShowAndAnEmptyPrint_AreWrittenAgain()
    {
        string xml = Declaration + "<p:presentationPr xmlns:p=\"" + P + "\"><p:prnPr/><p:showPr/></p:presentationPr>";

        using var loaded = new Loaded(xml);

        string written = loaded.Write();
        Assert.IsTrue(written.Contains("<p:prnPr", StringComparison.Ordinal), written);
        Assert.IsTrue(written.Contains("<p:showPr", StringComparison.Ordinal), written);
        // The choices that were absent stay absent while their values are the defaults (TR-PPTX-002).
        Assert.IsFalse(written.Contains("<p:present/", StringComparison.Ordinal) || written.Contains("<p:present ", StringComparison.Ordinal), written);
        Assert.IsFalse(written.Contains("<p:sldAll", StringComparison.Ordinal), written);
    }

    [TestMethod]
    public void RoundTrip_ASecondShowElement_IsPreservedNotLost()
    {
        string xml = Declaration
            + "<p:presentationPr xmlns:p=\"" + P + "\">"
            + "<p:showPr loop=\"1\"><p:present/><p:sldAll/></p:showPr>"
            + "<p:showPr loop=\"0\"><p:kiosk/><p:sldAll/></p:showPr>"
            + "</p:presentationPr>";

        using var loaded = new Loaded(xml);

        Assert.AreEqual(true, loaded.Show.Loop);
        Assert.AreEqual(SlideShowMode.Presenter, loaded.Show.Mode);
        AssertSameXml(xml, loaded.Write());
    }

    // ---- writing ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_ANewPresentation_WritesAnEmptyRoot()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });

        string written = WritePart(presentation, partNode: null);

        AssertSameXml(Declaration + "<p:presentationPr xmlns:p=\"" + P + "\"/>", written);
    }

    [TestMethod]
    public void Write_TheModelAsSet_WritesItsValuesInSchemaOrder()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        SlideShowSettings show = presentation.SlideShow;
        show.Mode = SlideShowMode.Kiosk;
        show.KioskRestart = TimeSpan.FromSeconds(45);
        show.Loop = true;
        show.ShowNarration = false;
        show.Range = SlideShowRange.FromSlides(3, 4);
        show.PenColor = ColorSpec.FromSrgb(new Rgb24(0x12, 0x34, 0x56));
        show.LaserColor = ColorSpec.FromSrgb(new Rgb24(0xAB, 0xCD, 0xEF));
        show.ShowMediaControls = true;
        PrintSettings print = presentation.Print;
        print.What = PrintWhat.Handouts9;
        print.ColorMode = PrintColorMode.BlackAndWhite;
        print.FrameSlides = true;

        string expected = Declaration
            + "<p:presentationPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:p14=\"" + P14 + "\">"
            + "<p:prnPr prnWhat=\"handouts9\" clrMode=\"bw\" frameSlides=\"1\"/>"
            + "<p:showPr loop=\"1\" showNarration=\"0\">"
            + "<p:kiosk restart=\"45000\"/>"
            + "<p:sldRg st=\"3\" end=\"4\"/>"
            + "<p:penClr><a:srgbClr val=\"123456\"/></p:penClr>"
            + "<p:extLst>"
            + "<p:ext uri=\"{EC167BDD-8182-4AB7-AECC-EB403E3ABB37}\"><p14:laserClr><a:srgbClr val=\"ABCDEF\"/></p14:laserClr></p:ext>"
            + "<p:ext uri=\"{2FDB2607-1784-4EEB-B798-7EB5836EED8A}\"><p14:showMediaCtrls val=\"1\"/></p:ext>"
            + "</p:extLst>"
            + "</p:showPr>"
            + "</p:presentationPr>";
        AssertSameXml(expected, WritePart(presentation, partNode: null));
    }

    [TestMethod]
    public void Write_AShowThatOnlyDeclaresTheMode_StillNamesTheRange()
    {
        using var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        presentation.SlideShow.Mode = SlideShowMode.Browsed;

        string expected = Part("<p:showPr><p:browse/><p:sldAll/></p:showPr>");
        AssertSameXml(expected, WritePart(presentation, partNode: null));
    }

    [TestMethod]
    public void Write_AfterTheModelChanged_WritesTheNewValuesAndKeepsWhatIsPreserved()
    {
        string xml = Declaration
            + "<p:presentationPr xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\">"
            + "<p:htmlPubPr/>"
            + "<p:prnPr prnWhat=\"slides\" x:keep=\"yes\"/>"
            + "<p:showPr loop=\"0\"><p:present/><p:sldAll/><x:note/></p:showPr>"
            + "</p:presentationPr>";
        using var loaded = new Loaded(xml);

        loaded.Print.What = PrintWhat.Outline;
        loaded.Show.Loop = true;
        loaded.Show.Range = SlideShowRange.FromSlides(1, 2);

        string expected = xml
            .Replace("prnWhat=\"slides\"", "prnWhat=\"outline\"", StringComparison.Ordinal)
            .Replace("loop=\"0\"", "loop=\"1\"", StringComparison.Ordinal)
            .Replace("<p:sldAll/>", "<p:sldRg st=\"1\" end=\"2\"/>", StringComparison.Ordinal);
        AssertSameXml(expected, loaded.Write());
    }

    [TestMethod]
    public void Write_TwiceFromTheSameModel_GivesTheSameBytes()
    {
        string xml = ShowPart(
            "<p:prnPr prnWhat=\"notes\"/><p:showPr loop=\"1\"><p:kiosk restart=\"1000\"/><p:sldRg st=\"1\" end=\"2\"/><p:penClr><a:srgbClr val=\"010203\"/></p:penClr></p:showPr>");
        using var loaded = new Loaded(xml);

        Assert.AreEqual(loaded.Write(), loaded.Write());
    }
}
