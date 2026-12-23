// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Slides;

/// <summary>Tests of <see cref="PlaceholderReader"/> (T23.04.04): placeholders of a slide are those of its layout, by type and ordinal, and inherit their bounds.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-087")]
[Requirement("FR-ODP-088")]
public sealed class PlaceholderReaderTests
{
    private const string Where = "svg:x=\"2cm\" svg:y=\"3cm\" svg:width=\"4cm\" svg:height=\"5cm\"";

    [TestMethod]
    public void Link_NotUserTransformed_InheritsTheBoundsOfTheLayout()
    {
        Slide slide = Read(Frame("title", string.Empty, "Hello"), out OdfReadRun run);
        using (run)
        {
            Shape title = slide.Shapes.Shapes.Single();
            Assert.IsNull(title.DeclaredTransform);
            Assert.AreEqual((720_000L, 1_080_000L, 1_440_000L, 1_800_000L), OdfReadRun.Box(slide.Layout!.Shapes.Shapes[0]), "the layout is where the producer shows the frame");
            Assert.AreEqual("Hello", OdfReadRun.Text(title));
            Assert.IsFalse(((AutoShape)title).IsTextBox);
        }
    }

    [TestMethod]
    [DataRow("presentation:user-transformed=\"true\"")]
    [DataRow("draw:transform=\"rotate (0.5)\"")]
    public void Link_UserTransformed_DeclaresItsBounds(string attribute)
    {
        Slide slide = Read(Frame("title", attribute, "Hello"), out OdfReadRun run);
        using (run)
        {
            Assert.IsNotNull(slide.Shapes.Shapes.Single().DeclaredTransform);
            Assert.AreNotEqual((720_000L, 1_080_000L, 1_440_000L, 1_800_000L), OdfReadRun.Box(slide.Layout!.Shapes.Shapes[0]), "a moved frame does not move the layout");
        }
    }

    [TestMethod]
    [DataRow("title", "Title")]
    [DataRow("subtitle", "Subtitle 1")]
    [DataRow("outline", "Body 1")]
    [DataRow("text", "Body 1")]
    [DataRow("graphic", "Picture 1")]
    [DataRow("object", "Object 1")]
    [DataRow("chart", "Chart 1")]
    [DataRow("table", "Table 1")]
    [DataRow("orgchart", "Diagram 1")]
    [DataRow("notes", "Body 13")]
    public void Link_EveryClassOfASlide_IsLinkedToTheLayout(string presentationClass, string expected)
    {
        Slide slide = Read(Frame(presentationClass, string.Empty), out OdfReadRun run);
        using (run)
        {
            Assert.AreEqual(expected, string.Join('|', OdfReadRun.Placeholders(slide)));
            Assert.AreEqual(expected, string.Join('|', OdfReadRun.Placeholders(slide.Layout!)));
            Assert.AreEqual(0, run.Count("PS2311"));
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-091")]
    [DataRow("page")]
    [DataRow("handout")]
    [DataRow("header")]
    [DataRow("nonsense")]
    public void Link_ClassThatNoSlideHas_IsAnOrdinaryShapeWithPS2311(string presentationClass)
    {
        Slide slide = Read(Frame(presentationClass, string.Empty, "Kept"), out OdfReadRun run);
        using (run)
        {
            Shape shape = slide.Shapes.Shapes.Single();
            Assert.IsNull(shape.Placeholder);
            Assert.AreEqual((720_000L, 1_080_000L, 1_440_000L, 1_800_000L), OdfReadRun.Box(shape));
            Assert.AreEqual("Kept", OdfReadRun.Text(shape));
            Assert.AreEqual(1, run.Count("PS2311"));
        }
    }

    [TestMethod]
    public void Link_SameTypeTwice_IsMatchedByOrdinal()
    {
        const string Layout = "<style:presentation-page-layout style:name=\"A\"><presentation:placeholder presentation:object=\"title\"/><presentation:placeholder presentation:object=\"outline\"/><presentation:placeholder presentation:object=\"outline\"/></style:presentation-page-layout>";
        using var run = new OdfReadRun();
        _ = run.ReadStyles(Layout, OdfReadRun.Master).ReadContent(Page("A", Frame("outline", string.Empty, "one") + Frame("title", string.Empty) + Frame("outline", string.Empty, "two")));
        Assert.AreEqual("Body 1|Title|Body 2", string.Join('|', OdfReadRun.Placeholders(run.Presentation.Slides[0])));
    }

    [TestMethod]
    public void Link_OutlineWhereTheLayoutHasAChart_TakesTheChart()
    {
        const string Layout = "<style:presentation-page-layout style:name=\"A\"><presentation:placeholder presentation:object=\"title\"/><presentation:placeholder presentation:object=\"chart\"/></style:presentation-page-layout>";
        using var run = new OdfReadRun();
        _ = run.ReadStyles(Layout, OdfReadRun.Master).ReadContent(Page("A", Frame("title", string.Empty) + Frame("outline", "presentation:placeholder=\"true\"")));
        Slide slide = run.Presentation.Slides[0];
        Assert.AreEqual("Title|Body 1", string.Join('|', OdfReadRun.Placeholders(slide)));
        Assert.AreEqual("Title|Chart 1", string.Join('|', OdfReadRun.Placeholders(slide.Layout!)));
    }

    [TestMethod]
    public void Link_EmptyPlaceholder_HasNoText()
    {
        Slide slide = Read(Frame("outline", "presentation:placeholder=\"true\""), out OdfReadRun run);
        using (run)
        {
            var shape = (AutoShape)slide.Shapes.Shapes.Single();
            Assert.AreEqual("Body 1", string.Join('|', OdfReadRun.Placeholders(slide)));
            Assert.AreEqual(string.Empty, OdfReadRun.Text(shape));
        }
    }

    [TestMethod]
    public void Pair_PrefersTheTypeBeforeAnyFreeContent()
    {
        int[] pairs = PlaceholderReader.Pair(
            [PlaceholderType.CenteredTitle, PlaceholderType.Object, PlaceholderType.Body],
            [PlaceholderType.Body, PlaceholderType.Title, PlaceholderType.Picture, PlaceholderType.Chart, PlaceholderType.Footer]);
        CollectionAssert.AreEqual(new[] { 2, 0, 1, -1, -1 }, pairs);
    }

    private static Slide Read(string shapes, out OdfReadRun run)
    {
        run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master).ReadContent(Page(null, shapes));
        return run.Presentation.Slides[0];
    }

    private static string Page(string? layout, string shapes)
    {
        return "<draw:page draw:master-page-name=\"Default\"" + (layout is null ? string.Empty : " presentation:presentation-page-layout-name=\"" + layout + "\"") + ">" + shapes + "</draw:page>";
    }

    private static string Frame(string presentationClass, string attributes, string? text = null)
    {
        return "<draw:frame " + Where + " presentation:class=\"" + presentationClass + "\" " + attributes + "><draw:text-box>" + (text is null ? string.Empty : "<text:p>" + text + "</text:p>") + "</draw:text-box></draw:frame>";
    }
}
