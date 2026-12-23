// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Masters;

/// <summary>
/// Tests of <see cref="MasterPageReader"/> and <see cref="OutlineStyleMapper"/> (T23.04.01). The styles are the ones LibreOffice 26.8 writes for the master of a
/// new presentation, shortened to what is asserted; the expected lengths are the written centimeters times 360,000 EMU.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-085")]
[Requirement("FR-ODP-055")]
public sealed class MasterPageReaderTests
{
    private const long EmuPerPoint = 12_700;

    private const string LibreOfficeStyles =
        "<style:default-style style:family=\"graphic\"><style:graphic-properties svg:stroke-color=\"#3465a4\" draw:fill-color=\"#729fcf\"/>"
        + "<style:text-properties fo:font-size=\"24pt\" style:font-name=\"Liberation Serif\"/></style:default-style>"
        + "<style:style style:name=\"Default-background\" style:family=\"presentation\"><style:graphic-properties draw:stroke=\"none\" draw:fill=\"none\"/></style:style>"
        + "<style:style style:name=\"Default-outline1\" style:family=\"presentation\"><style:graphic-properties draw:stroke=\"none\" draw:fill=\"none\">"
        + "<text:list-style style:name=\"Default-outline1\">"
        + "<text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"●\"><style:list-level-properties text:space-before=\"0.3cm\" text:min-label-width=\"0.9cm\"/><style:text-properties fo:font-family=\"OpenSymbol\" fo:font-size=\"45%\"/></text:list-level-style-bullet>"
        + "<text:list-level-style-bullet text:level=\"2\" text:bullet-char=\"–\"><style:list-level-properties text:space-before=\"1.5cm\" text:min-label-width=\"0.9cm\"/><style:text-properties fo:font-family=\"OpenSymbol\" fo:font-size=\"75%\"/></text:list-level-style-bullet>"
        + "</text:list-style></style:graphic-properties>"
        + "<style:paragraph-properties fo:margin-top=\"0.5cm\" fo:margin-bottom=\"0cm\"/><style:text-properties fo:font-size=\"32pt\" fo:font-family=\"'Liberation Sans'\"/></style:style>"
        + "<style:style style:name=\"Default-outline2\" style:family=\"presentation\" style:parent-style-name=\"Default-outline1\"><style:paragraph-properties fo:margin-top=\"0.4cm\"/><style:text-properties fo:font-size=\"28pt\"/></style:style>"
        + "<style:style style:name=\"Default-outline3\" style:family=\"presentation\" style:parent-style-name=\"Default-outline2\"><style:text-properties fo:font-size=\"24pt\"/></style:style>"
        + "<style:style style:name=\"Default-subtitle\" style:family=\"presentation\"><style:paragraph-properties fo:text-align=\"center\"/><style:text-properties fo:font-size=\"30pt\"/></style:style>"
        + "<style:style style:name=\"Default-notes\" style:family=\"presentation\"><style:paragraph-properties fo:text-indent=\"-0.6cm\"/><style:text-properties fo:font-size=\"20pt\"/></style:style>"
        + "<style:style style:name=\"Default-title\" style:family=\"presentation\"><style:graphic-properties draw:stroke=\"none\" draw:fill=\"none\">"
        + "<text:list-style style:name=\"Default-title\"><text:list-level-style-bullet text:level=\"1\" text:bullet-char=\"●\"><style:list-level-properties text:min-label-width=\"0.6cm\"/></text:list-level-style-bullet></text:list-style></style:graphic-properties>"
        + "<style:paragraph-properties fo:text-align=\"center\"/><style:text-properties fo:font-size=\"44pt\" fo:font-weight=\"bold\"/></style:style>";

    [TestMethod]
    public void ReadMasterStyles_LibreOfficeDefault_GivesTheTextStylesOfTheMaster()
    {
        using var run = new OdfReadRun();
        string styled = OdfReadRun.Master
            .Replace("presentation:class=\"title\"", "presentation:style-name=\"Default-title\" presentation:class=\"title\"", StringComparison.Ordinal)
            .Replace("presentation:class=\"outline\"", "presentation:style-name=\"Default-outline1\" presentation:class=\"outline\"", StringComparison.Ordinal);
        _ = run.ReadStyles(LibreOfficeStyles, styled);

        SlideMaster master = run.Presentation.Masters.Single();
        Assert.AreEqual("Default", master.Name);
        ParagraphProperties title = master.TextStyles.Title.GetLevel(0)!;
        Assert.AreEqual(44 * EmuPerPoint, title.DefaultRunProperties.Size!.Value.Emu);
        Assert.IsTrue(title.DefaultRunProperties.Bold);
        Assert.AreEqual(TextAlignment.Center, title.Alignment);
        Assert.IsNull(title.MarginLeft, "text of a title is in no list, so its list style moves nothing");

        ParagraphProperties first = master.TextStyles.Body.GetLevel(0)!;
        Assert.AreEqual(32 * EmuPerPoint, first.DefaultRunProperties.Size!.Value.Emu);
        Assert.AreEqual(OdfReadRun.Cm(1.2), first.MarginLeft!.Value.Emu, "0.3 cm before the label and 0.9 cm for it");
        Assert.AreEqual(-OdfReadRun.Cm(0.9), first.Indent!.Value.Emu);

        ParagraphProperties second = master.TextStyles.Body.GetLevel(1)!;
        Assert.AreEqual(28 * EmuPerPoint, second.DefaultRunProperties.Size!.Value.Emu);
        Assert.AreEqual("Liberation Sans", second.DefaultRunProperties.Latin?.Typeface, "inherited from outline 1");
        Assert.AreEqual(OdfReadRun.Cm(2.4), second.MarginLeft!.Value.Emu, "the list style is in outline 1 only");
        Assert.AreEqual(24 * EmuPerPoint, master.TextStyles.Body.GetLevel(2)!.DefaultRunProperties.Size!.Value.Emu);
        Assert.IsNull(master.TextStyles.Body.GetLevel(3), "no outline style for this level");
        Assert.AreEqual(24 * EmuPerPoint, master.TextStyles.Other.GetLevel(0)!.DefaultRunProperties.Size!.Value.Emu, "the default graphic style");
        Assert.AreEqual(24 * EmuPerPoint, run.Presentation.DefaultTextStyle.GetLevel(8)!.DefaultRunProperties.Size!.Value.Emu);

        OdfMasterPage page = run.Masters.Pages.Single();
        Assert.AreEqual(30 * EmuPerPoint, page.OutlineStyles!.Subtitle.GetLevel(0)!.DefaultRunProperties.Size!.Value.Emu);
        Assert.AreEqual(20 * EmuPerPoint, page.OutlineStyles.Notes.GetLevel(0)!.DefaultRunProperties.Size!.Value.Emu);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void ReadMasterStyles_FirstPage_GivesSizeNumberBackgroundAndPlaceholders()
    {
        const string Layout =
            "<style:page-layout style:name=\"PM1\" ><style:page-layout-properties fo:page-width=\"28cm\" fo:page-height=\"15.75cm\" style:first-page-number=\"7\"/></style:page-layout>"
            + "<style:style style:name=\"dp1\" style:family=\"drawing-page\"><style:drawing-page-properties draw:fill=\"solid\" draw:fill-color=\"#336699\"/></style:style>";
        string master = OdfReadRun.Master
            .Replace("style:page-layout-name=\"PM1\">", "style:page-layout-name=\"PM1\" style:display-name=\"My Master\" draw:style-name=\"dp1\">", StringComparison.Ordinal)
            .Replace("</style:master-page>", Footer("date-time") + Footer("footer") + Footer("page-number") + "</style:master-page>", StringComparison.Ordinal);
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, master, Layout);

        Assert.AreEqual(OdfReadRun.Cm(28), run.Presentation.SlideSize.Width.Emu);
        Assert.AreEqual(OdfReadRun.Cm(15.75), run.Presentation.SlideSize.Height.Emu);
        Assert.AreEqual(7, run.Presentation.FirstSlideNumber);
        SlideMaster read = run.Presentation.Masters.Single();
        Assert.AreEqual("My Master", read.Name);
        Assert.AreEqual("336699", ((SolidFill)read.Background.Properties!.Fill!).Color.Srgb.ToHex());
        StyleItems(OdfReadRun.Placeholders(read), "Title", "Body 1", "DateTime 2", "Footer 3", "SlideNumber 4");
        Assert.AreEqual((OdfReadRun.Cm(1.4), OdfReadRun.Cm(0.628), OdfReadRun.Cm(25.199), OdfReadRun.Cm(2.629)), OdfReadRun.Box(read.Shapes.Shapes[0]));
    }

    [TestMethod]
    public void ReadMasterStyles_BackgroundStyle_IsUsedWhenThePageHasNone()
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(
            "<style:style style:name=\"Default-background\" style:family=\"presentation\"><style:graphic-properties draw:fill=\"solid\" draw:fill-color=\"#0a0b0c\"/></style:style>",
            OdfReadRun.Master);
        Assert.AreEqual("0A0B0C", ((SolidFill)run.Presentation.Masters[0].Background.Properties!.Fill!).Color.Srgb.ToHex());
    }

    [TestMethod]
    [Requirement("FR-ODP-085")]
    public void ReadMasterStyles_SecondPageOfAnotherSize_KeepsTheFirstSizeAndReports()
    {
        const string Layouts = OdfReadRun.PageLayout
            + "<style:page-layout style:name=\"PM2\"><style:page-layout-properties fo:page-width=\"25.4cm\" fo:page-height=\"19.05cm\"/></style:page-layout>";
        string second = OdfReadRun.Master.Replace("Default\"", "Second\"", StringComparison.Ordinal).Replace("PM1", "PM2", StringComparison.Ordinal);
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master + second, Layouts);

        Assert.AreEqual(OdfReadRun.Cm(28), run.Presentation.SlideSize.Width.Emu);
        Assert.HasCount(2, run.Presentation.Masters);
        Assert.AreEqual(1, run.Count("PS2338"));
        Assert.AreEqual((OdfReadRun.Cm(1.4), OdfReadRun.Cm(0.628), OdfReadRun.Cm(25.199), OdfReadRun.Cm(2.629)), OdfReadRun.Box(run.Presentation.Masters[1].Shapes.Shapes[0]));
    }

    [TestMethod]
    public void ReadMasterStyles_HostilePageSize_IsReportedAndNotUsed()
    {
        using var run = new OdfReadRun();
        SlideSize before = run.Presentation.SlideSize;
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master, OdfReadRun.PageLayout.Replace("28cm", "99999999cm", StringComparison.Ordinal));
        Assert.AreEqual(before, run.Presentation.SlideSize);
        Assert.AreEqual(1, run.Count("PS2308"));
    }

    [TestMethod]
    public void ReadMasterStyles_NoMasterPage_MakesAnEmptyMaster()
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, "<style:handout-master style:page-layout-name=\"PM1\"/>").ReadContent("<draw:page draw:name=\"a\"/>");
        Assert.HasCount(1, run.Presentation.Masters);
        Assert.AreEqual("a", run.Presentation.Slides.Single().Name);
        Assert.HasCount(1, run.Presentation.Masters[0].Preserved, "the handout master is kept");
    }

    [TestMethod]
    [Requirement("FR-ODP-090")]
    public void ReadMasterStyles_ShapeThatIsNoPlaceholder_IsAShapeOfTheMaster()
    {
        string master = OdfReadRun.Master.Replace(
            "</style:master-page>",
            "<draw:frame draw:name=\"Logo\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"2cm\" svg:height=\"1cm\"><draw:text-box><text:p>ACME</text:p></draw:text-box></draw:frame></style:master-page>",
            StringComparison.Ordinal);
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, master);
        Shape logo = run.Presentation.Masters[0].Shapes.Shapes[2];
        Assert.AreEqual("Logo", logo.Name);
        Assert.IsNull(logo.Placeholder);
        Assert.AreEqual("ACME", OdfReadRun.Text(logo));
        run.Pages.Complete();
        Assert.HasCount(1, run.Presentation.Masters[0].Layouts, "a master nobody uses still gets a layout");
    }

    private static void StyleItems(string[] actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual, string.Join(", ", actual));
    }

    private static string Footer(string presentationClass)
    {
        return "<draw:frame svg:x=\"1cm\" svg:y=\"14cm\" svg:width=\"6cm\" svg:height=\"1cm\" presentation:class=\"" + presentationClass + "\"><draw:text-box/></draw:frame>";
    }
}
