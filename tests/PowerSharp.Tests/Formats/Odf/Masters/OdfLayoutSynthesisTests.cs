// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Masters;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Masters;

/// <summary>
/// Tests of <see cref="OdfLayoutSynthesis"/> and <see cref="OdfPlaceholderMap"/> (T23.04.02) against table 5.2 of spec 23: every class, every layout row and
/// percentage boxes. The page is 28 cm by 15.75 cm, so a percentage is that part of 10,080,000 by 5,670,000 EMU.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-086")]
[Requirement("FR-ODP-088")]
public sealed class OdfLayoutSynthesisTests
{
    [TestMethod]
    [DataRow("title", PlaceholderType.Title)]
    [DataRow("subtitle", PlaceholderType.Subtitle)]
    [DataRow("outline", PlaceholderType.Body)]
    [DataRow("text", PlaceholderType.Body)]
    [DataRow("graphic", PlaceholderType.Picture)]
    [DataRow("object", PlaceholderType.Object)]
    [DataRow("chart", PlaceholderType.Chart)]
    [DataRow("table", PlaceholderType.Table)]
    [DataRow("orgchart", PlaceholderType.Diagram)]
    [DataRow("page", PlaceholderType.SlideImage)]
    [DataRow("notes", PlaceholderType.Body)]
    [DataRow("header", PlaceholderType.Header)]
    [DataRow("footer", PlaceholderType.Footer)]
    [DataRow("date-time", PlaceholderType.DateTime)]
    [DataRow("page-number", PlaceholderType.SlideNumber)]
    [DataRow("handout", PlaceholderType.SlideImage)]
    public void TryGetType_EveryClassOfTheTable(string presentationClass, PlaceholderType expected)
    {
        Assert.IsTrue(OdfPlaceholderMap.TryGetType(presentationClass, onTitleLayout: false, out PlaceholderType type));
        Assert.AreEqual(expected, type);
        Assert.IsTrue(OdfPlaceholderMap.TryGetType(presentationClass, onTitleLayout: true, out PlaceholderType onTitle));
        Assert.AreEqual(expected == PlaceholderType.Title ? PlaceholderType.CenteredTitle : expected, onTitle);
    }

    [TestMethod]
    [Requirement("SR-ODP-030")]
    public void GetClass_IsALeftInverseOfTheTable()
    {
        Assert.HasCount(16, OdfPlaceholderMap.Rows);
        foreach (OdfPlaceholderRow row in OdfPlaceholderMap.Rows)
        {
            string written = OdfPlaceholderMap.GetClass(row.Type);
            Assert.IsTrue(OdfPlaceholderMap.TryGetType(written, false, out PlaceholderType back), written);
            Assert.AreEqual(row.Type, back, row.Class);
        }

        Assert.IsFalse(OdfPlaceholderMap.TryGetType("Title", false, out _), "values are case-sensitive");
        Assert.IsFalse(OdfPlaceholderMap.TryGetType(null, false, out _));
    }

    [TestMethod]
    [DataRow("title subtitle", "title", "CenteredTitle|Subtitle 1")]
    [DataRow("title outline", "obj", "Title|Body 1")]
    [DataRow("title", "titleOnly", "Title")]
    [DataRow("", "blank", "")]
    [DataRow("title outline outline", "twoObj", "Title|Body 1|Body 2")]
    [DataRow("title outline object", "txAndObj", "Title|Body 1|Object 2")]
    [DataRow("title outline chart", "txAndObj", "Title|Body 1|Chart 2")]
    [DataRow("title outline graphic", "txAndObj", "Title|Body 1|Picture 2")]
    [DataRow("title object outline", "objAndTx", "Title|Object 1|Body 2")]
    [DataRow("title chart outline", "objAndTx", "Title|Chart 1|Body 2")]
    [DataRow("title object", "obj", "Title|Object 1")]
    [DataRow("title table", "obj", "Title|Table 1")]
    [DataRow("title chart", "obj", "Title|Chart 1")]
    [DataRow("title orgchart", "obj", "Title|Diagram 1")]
    [DataRow("title object object object object", "fourObj", "Title|Object 1|Object 2|Object 3|Object 4")]
    [DataRow("vertical_title vertical_outline", "vertTitleAndTx", "Title vertical|Body 1 vertical")]
    [DataRow("title vertical_outline", "vertTx", "Title|Body 1 vertical")]
    [DataRow("title graphic graphic graphic graphic graphic graphic", "cust", "Title|Picture 1|Picture 2|Picture 3|Picture 4|Picture 5|Picture 6")]
    public void Link_EveryLayoutRowOfTheTable(string kinds, string token, string placeholders)
    {
        SlideLayout layout = ReadLayout(kinds, out OdfReadRun run);
        using (run)
        {
            Assert.AreEqual(token, layout.LayoutTypeToken);
            Assert.AreEqual(placeholders, string.Join('|', OdfReadRun.Placeholders(layout)));
            Assert.AreEqual(1, run.Count("PS2310"));
            foreach (Shape shape in layout.Shapes.Shapes)
            {
                Assert.IsNotNull(OdfReadRun.Box(shape), shape.Name);
            }
        }
    }

    [TestMethod]
    public void Link_TextOverObject_IsToldFromSideBySideByTheBoxes()
    {
        const string Styles =
            "<style:presentation-page-layout style:name=\"A\">" + Title
            + "<presentation:placeholder presentation:object=\"outline\" svg:x=\"5%\" svg:y=\"20%\" svg:width=\"90%\" svg:height=\"30%\"/>"
            + "<presentation:placeholder presentation:object=\"object\" svg:x=\"5%\" svg:y=\"55%\" svg:width=\"90%\" svg:height=\"30%\"/></style:presentation-page-layout>"
            + "<style:presentation-page-layout style:name=\"B\">" + Title
            + "<presentation:placeholder presentation:object=\"object\" svg:x=\"5%\" svg:y=\"20%\" svg:width=\"90%\" svg:height=\"30%\"/>"
            + "<presentation:placeholder presentation:object=\"outline\" svg:x=\"5%\" svg:y=\"55%\" svg:width=\"90%\" svg:height=\"30%\"/></style:presentation-page-layout>";
        using var run = new OdfReadRun();
        _ = run.ReadStyles(Styles, OdfReadRun.Master).ReadContent(Page("a", "A") + Page("b", "B"));
        Assert.AreEqual("txOverObj", run.Presentation.Slides[0].Layout!.LayoutTypeToken);
        Assert.AreEqual("objOverTx", run.Presentation.Slides[1].Layout!.LayoutTypeToken);
    }

    [TestMethod]
    public void Link_PercentageAndLengthBoxes_AreResolvedAgainstThePage()
    {
        const string Styles =
            "<style:presentation-page-layout style:name=\"A\">"
            + "<presentation:placeholder presentation:object=\"title\" svg:x=\"10%\" svg:y=\"4%\" svg:width=\"80%\" svg:height=\"20%\"/>"
            + "<presentation:placeholder presentation:object=\"outline\" svg:x=\"2cm\" svg:y=\"5cm\" svg:width=\"50%\" svg:height=\"6cm\"/></style:presentation-page-layout>";
        using var run = new OdfReadRun();
        _ = run.ReadStyles(Styles, OdfReadRun.Master).ReadContent(Page("a", "A"));
        ShapeCollection shapes = run.Presentation.Slides[0].Layout!.Shapes.Shapes;
        Assert.AreEqual((1_008_000L, 226_800L, 8_064_000L, 1_134_000L), OdfReadRun.Box(shapes[0]));
        Assert.AreEqual((720_000L, 1_800_000L, 5_040_000L, 2_160_000L), OdfReadRun.Box(shapes[1]));
    }

    [TestMethod]
    public void Link_TwoSlidesOfOnePair_ShareTheLayout()
    {
        const string Styles = "<style:presentation-page-layout style:name=\"A\">" + Title + "</style:presentation-page-layout>";
        using var run = new OdfReadRun();
        _ = run.ReadStyles(Styles, OdfReadRun.Master).ReadContent(Page("a", "A") + Page("b", "A") + Page("c", null));
        Assert.AreSame(run.Presentation.Slides[0].Layout, run.Presentation.Slides[1].Layout);
        Assert.AreNotSame(run.Presentation.Slides[0].Layout, run.Presentation.Slides[2].Layout);
        Assert.HasCount(2, run.Presentation.Masters[0].Layouts);
    }

    [TestMethod]
    [Requirement("FR-ODP-091")]
    public void Link_PlaceholderThatTheLayoutLacks_IsAddedToIt()
    {
        const string Styles = "<style:presentation-page-layout style:name=\"A\">" + Title + "</style:presentation-page-layout>";
        const string Chart = "<draw:frame svg:x=\"2cm\" svg:y=\"5cm\" svg:width=\"10cm\" svg:height=\"6cm\" presentation:class=\"chart\" presentation:user-transformed=\"true\"><draw:text-box/></draw:frame>";
        using var run = new OdfReadRun();
        _ = run.ReadStyles(Styles, OdfReadRun.Master).ReadContent(Page("a", "A", Chart));
        Slide slide = run.Presentation.Slides[0];
        Assert.AreEqual("Title|Chart 13", string.Join('|', OdfReadRun.Placeholders(slide.Layout!)));
        Assert.AreEqual("Chart 13", string.Join('|', OdfReadRun.Placeholders(slide)));
        Assert.AreEqual((720_000L, 1_800_000L, 3_600_000L, 2_160_000L), OdfReadRun.Box(slide.Shapes.Shapes[0]));
        Assert.AreEqual(0, run.Count("PS2311"));
    }

    [TestMethod]
    public void Link_UnknownPageLayout_IsReported()
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master).ReadContent(Page("a", "Nowhere"));
        Assert.AreEqual(1, run.Count("PS2306"));
        Assert.AreEqual("blank", run.Presentation.Slides[0].Layout!.LayoutTypeToken);
    }

    private const string Title = "<presentation:placeholder presentation:object=\"title\" svg:x=\"5%\" svg:y=\"4%\" svg:width=\"90%\" svg:height=\"12%\"/>";

    private static string Page(string name, string? layout, string shapes = "")
    {
        return "<draw:page draw:name=\"" + name + "\" draw:master-page-name=\"Default\""
            + (layout is null ? string.Empty : " presentation:presentation-page-layout-name=\"" + layout + "\"") + ">" + shapes + "</draw:page>";
    }

    private static SlideLayout ReadLayout(string kinds, out OdfReadRun run)
    {
        string boxes = string.Concat(kinds.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static kind => "<presentation:placeholder presentation:object=\"" + kind + "\"/>"));
        run = new OdfReadRun();
        _ = run.ReadStyles("<style:presentation-page-layout style:name=\"A\">" + boxes + "</style:presentation-page-layout>", OdfReadRun.Master).ReadContent(Page("a", "A"));
        return run.Presentation.Slides[0].Layout!;
    }
}
