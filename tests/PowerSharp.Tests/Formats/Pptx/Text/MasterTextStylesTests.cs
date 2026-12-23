// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using static PowerSharp.Tests.Formats.Pptx.Text.TextStyleDeck;

using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>Tests of the mapping of <c>a:lstStyle</c> and <c>p:txStyles</c> (T11.04.01, SR-TXT-140, SR-TXT-141, FR-TXT-111).</summary>
[TestClass]
[Requirement("SR-TXT-140")]
[Requirement("SR-TXT-141")]
public sealed class MasterTextStylesTests
{
    private static readonly string s_all = "<p:txStyles><p:titleStyle>" + NineLevels(4400) + "</p:titleStyle><p:bodyStyle>" + NineLevels(3000) + "</p:bodyStyle><p:otherStyle><a:defPPr><a:defRPr lang=\"en-US\"/></a:defPPr>"
        + NineLevels(1900) + "</p:otherStyle></p:txStyles>";

    private static readonly int[] s_bodySizes = [28, 24, 20, 18, 16];

    [TestMethod]
    public void RoundTrip_ThreeStylesWithNineLevels_KeepsEveryLevel()
    {
        byte[] source = Build((RepairDeck.Master1, Master(s_all)));
        using Presentation presentation = Load(source);
        SlideMaster master = presentation.Masters[0];

        for (int level = 0; level < 9; level++)
        {
            Assert.AreEqual(Length.FromPoints(43 - level), master.TitleStyle.GetLevel(level)!.DefaultRunProperties.Size, "title " + level);
            Assert.AreEqual(Length.FromPoints(29 - level), master.BodyStyle.GetLevel(level)!.DefaultRunProperties.Size, "body " + level);
            Assert.AreEqual(Length.FromPoints(18 - level), master.OtherStyle.GetLevel(level)!.DefaultRunProperties.Size, "other " + level);
            Assert.AreEqual(new Length((level + 1) * 1000), master.BodyStyle.GetLevel(level)!.MarginLeft);
        }

        Assert.AreEqual("en-US", master.OtherStyle.DefaultLevel!.DefaultRunProperties.Language);
        Assert.IsNull(master.TitleStyle.DefaultLevel);

        master.Name = "edited";
        AssertStyles(source, Save(presentation));
    }

    [TestMethod]
    public void RoundTrip_OnlyTheTitleStyle_WritesNoOtherStyleUntilItDeclaresSomething()
    {
        byte[] source = Build((RepairDeck.Master1, Master("<p:txStyles><p:titleStyle><a:lvl1pPr><a:defRPr sz=\"4400\"/></a:lvl1pPr></p:titleStyle></p:txStyles>")));
        using Presentation presentation = Load(source);
        SlideMaster master = presentation.Masters[0];
        Assert.IsTrue(master.BodyStyle.IsEmpty);
        Assert.IsTrue(master.OtherStyle.IsEmpty);

        master.Name = "edited";
        AssertStyles(source, Save(presentation));

        master.BodyStyle.GetOrCreateLevel(1).DefaultRunProperties.Size = Length.FromPoints(20);
        Assert.AreEqual(
            "<txStyles><titleStyle><lvl1pPr><defRPr sz=\"4400\"></></></><bodyStyle><lvl2pPr><defRPr sz=\"2000\"></></></></>",
            Child(Part(Save(presentation), RepairDeck.Master1), "txStyles"));
    }

    [TestMethod]
    public void Save_MasterWithoutTextStyles_WritesThemOnlyWhenTheyDeclareSomething()
    {
        using Presentation presentation = Load(Build((RepairDeck.Master1, Master(string.Empty))));
        SlideMaster master = presentation.Masters[0];
        master.Name = "edited";
        Assert.IsNull(Child(Part(Save(presentation), RepairDeck.Master1), "txStyles"));

        master.OtherStyle.GetOrCreateLevel(0).RightToLeft = true;
        string part = Part(Save(presentation), RepairDeck.Master1);
        Assert.AreEqual("<txStyles><otherStyle><lvl1pPr rtl=\"1\"></></></>", Child(part, "txStyles"));
        Assert.AreEqual("cSld clrMap sldLayoutIdLst txStyles", Children(part));
    }

    [TestMethod]
    public void Save_WithoutEdits_CopiesThePart()
    {
        byte[] source = Build((RepairDeck.Master1, Master(s_all)));
        using Presentation presentation = Load(source);

        Assert.AreEqual(Part(source, RepairDeck.Master1), Part(Save(presentation), RepairDeck.Master1));
    }

    [TestMethod]
    public void Save_OneEditedValue_ChangesNothingElse()
    {
        byte[] source = Build((RepairDeck.Master1, Master(s_all)));
        using Presentation presentation = Load(source);
        presentation.Masters[0].TitleStyle.GetLevel(0)!.DefaultRunProperties.Size = Length.FromPoints(50);
        byte[] saved = Save(presentation);

        string expected = Child(Part(source, RepairDeck.Master1), "txStyles")!.Replace("sz=\"4300\"", "sz=\"5000\"", StringComparison.Ordinal);
        Assert.AreEqual(expected, Child(Part(saved, RepairDeck.Master1), "txStyles"));
        Assert.AreEqual(Part(source, RepairDeck.Master2), Part(saved, RepairDeck.Master2));
        Assert.AreEqual(Part(source, RepairDeck.Main), Part(saved, RepairDeck.Main));
    }

    [TestMethod]
    public void RoundTrip_UnknownAndEmptyContent_StaysWhereItWas()
    {
        const string Styles = "<p:txStyles x:a=\"1\"><p:titleStyle x:b=\"2\"><x:first/><a:lvl1pPr/><x:second/><a:lvl3pPr><a:defRPr/></a:lvl3pPr><a:extLst>" + Extension + "</a:extLst></p:titleStyle>"
            + "<x:between/><p:bodyStyle/><p:otherStyle><a:lvl1pPr><a:defRPr><a:hlinkClick r:id=\"rId9\"><a:extLst>" + Extension + "</a:extLst></a:hlinkClick></a:defRPr></a:lvl1pPr></p:otherStyle>"
            + "<p:extLst><p:ext uri=\"{BBBBBBBB-0000-0000-0000-000000000001}\"><x:thing/></p:ext></p:extLst></p:txStyles>";
        OpcBuilder builder = new RepairDeck().With(RepairDeck.Master1, Master(Styles)).Build();
        _ = builder.Parts.Single(static part => part.PartName == RepairDeck.Master1)
            .AddRelationship(RepairDeck.R + "/hyperlink", "https://example.com/", OpcTargetMode.External, "rId9");
        byte[] source = builder.Build();
        using Presentation presentation = Load(source);
        SlideMaster master = presentation.Masters[0];
        Assert.IsNotNull(master.OtherStyle.GetLevel(0)!.DefaultRunProperties.ClickHyperlink);

        master.Name = "edited";
        AssertStyles(source, Save(presentation));
    }

    [TestMethod]
    public void Read_RepeatedLevel_KeepsTheFirstAndReportsPs1103()
    {
        using var harness = new TextReadHarness("<a:lstStyle><a:lvl1pPr marL=\"1\"/><a:lvl1pPr marL=\"2\"/><a:lvl2pPr lvl=\"5\"/></a:lstStyle>");
        var style = new ListStyle();

        ListStyleMapper.Read(harness.Context, harness.Reader, style, harness.Recorder);

        Assert.AreEqual(new Length(1), style.GetLevel(0)!.MarginLeft);
        Assert.AreEqual(5, style.GetLevel(1)!.Level);
        Assert.AreEqual(1, harness.Sink.With("PS1103").Count);
    }

    [TestMethod]
    public void PictureBullet_InTheBodyStyle_IsAUseOfTheImageByTheMaster()
    {
        const string Styles = "<p:txStyles><p:bodyStyle><a:lvl1pPr><a:buBlip><a:blip r:embed=\"rId9\"/></a:buBlip></a:lvl1pPr></p:bodyStyle></p:txStyles>";
        OpcBuilder builder = new RepairDeck().With(RepairDeck.Master1, Master(Styles)).Build();
        _ = builder.Parts.Single(static part => part.PartName == RepairDeck.Master1).AddRelationship(RepairDeck.R + "/image", "../media/image1.png", id: "rId9");
        _ = builder.AddPart("/ppt/media/image1.png", "image/png", s_png);
        byte[] source = builder.Build();
        using Presentation presentation = Load(source);
        SlideMaster master = presentation.Masters[0];

        ImageUsage usage = presentation.Images.Single().Usages.Single();
        Assert.AreSame(master, usage.Node);
        Assert.AreEqual(ImageUsageKind.PictureBullet, usage.Kind);

        master.Name = "edited";
        byte[] saved = Save(presentation);
        AssertStyles(source, saved);
        using Presentation again = Load(saved);
        Assert.AreEqual(1, again.Images.Count);
    }

    [TestMethod]
    public void Effective_TitleAndBodyOfALoadedDeck_TakeTheSizesOfTheMaster()
    {
        string levels = string.Concat(s_bodySizes.Select(static (size, i) => $"<a:lvl{i + 1}pPr><a:defRPr sz=\"{size * 100}\"/></a:lvl{i + 1}pPr>"));
        string styles = "<p:txStyles><p:titleStyle><a:lvl1pPr><a:defRPr sz=\"4400\"/></a:lvl1pPr></p:titleStyle><p:bodyStyle>" + levels + "</p:bodyStyle></p:txStyles>";
        string body = string.Concat(Enumerable.Range(0, 5).Select(static level => Paragraph(level, "text")));
        using Presentation presentation = Load(Build(
            (RepairDeck.Master1, Master(styles)),
            (RepairDeck.Slide1, Page("sld", Placeholder("title", Paragraph(0, "Title")) + Placeholder("body", body, 3), string.Empty))));
        Slide slide = presentation.Slides[0];

        CollectionAssert.AreEqual(new[] { Length.FromPoints(44) }, Sizes(slide, "S2"));
        CollectionAssert.AreEqual(s_bodySizes.Select(static size => Length.FromPoints(size)).ToArray(), Sizes(slide, "S3"));

        presentation.Masters[0].TitleStyle.GetLevel(0)!.DefaultRunProperties.Size = Length.FromPoints(40);
        CollectionAssert.AreEqual(new[] { Length.FromPoints(40) }, Sizes(slide, "S2"));
    }

    [TestMethod]
    public void ListStyleOfAPlaceholder_OnALayout_IsReadAndWritten()
    {
        string shape = Placeholder("body", Paragraph(0, "text")).Replace("<a:lstStyle/>", "<a:lstStyle><a:lvl1pPr algn=\"r\"><a:defRPr sz=\"3300\"/></a:lvl1pPr><a:lvl2pPr><a:defRPr/></a:lvl2pPr></a:lstStyle>", StringComparison.Ordinal);
        byte[] source = Build((RepairDeck.Layout1, Page("sldLayout", shape, string.Empty)));
        using Presentation presentation = Load(source);
        SlideLayout layout = presentation.Masters[0].Layouts[0];
        ListStyle style = ((AutoShape)layout.Shapes.Shapes[0]).TextBody!.ListStyle;
        Assert.AreEqual(Length.FromPoints(33), style.GetLevel(0)!.DefaultRunProperties.Size);

        layout.Name = "edited";
        string expected = Child(Part(source, RepairDeck.Layout1), "cSld")!;
        Assert.AreEqual(expected, Child(Part(Save(presentation), RepairDeck.Layout1), "cSld")!.Replace(" name=\"edited\"", string.Empty, StringComparison.Ordinal));

        style.GetLevel(0)!.DefaultRunProperties.Size = Length.FromPoints(12);
        Assert.AreEqual(
            expected.Replace("sz=\"3300\"", "sz=\"1200\"", StringComparison.Ordinal),
            Child(Part(Save(presentation), RepairDeck.Layout1), "cSld")!.Replace(" name=\"edited\"", string.Empty, StringComparison.Ordinal));
    }

    [TestMethod]
    public void Effective_ListStylesOfLoadedShapes_ApplyFromTheShapeTheLayoutAndTheMaster()
    {
        const string Styles = "<p:txStyles><p:bodyStyle><a:lvl1pPr algn=\"l\"><a:defRPr sz=\"2800\" b=\"0\" i=\"0\"/></a:lvl1pPr></p:bodyStyle></p:txStyles>";
        string slideBody = WithListStyle("<a:lvl1pPr><a:defRPr sz=\"1500\"/></a:lvl1pPr>", Paragraph(0, "text"));
        string layoutBody = WithListStyle("<a:lvl1pPr><a:defRPr sz=\"1600\" b=\"1\"/></a:lvl1pPr>", string.Empty);
        string masterBody = WithListStyle("<a:lvl1pPr algn=\"r\"><a:defRPr sz=\"1700\" b=\"0\" i=\"1\"/></a:lvl1pPr>", string.Empty);
        byte[] source = Build(
            (RepairDeck.Master1, Master(Styles, masterBody)),
            (RepairDeck.Layout1, Page("sldLayout", layoutBody, string.Empty)),
            (RepairDeck.Slide1, Page("sld", slideBody, string.Empty)));
        using Presentation presentation = Load(source);
        Slide slide = presentation.Slides[0];
        TextBody body = ((AutoShape)slide.Shapes.Shapes[0]).TextBody!;

        // The nearest level that declares a value wins: size from the shape, bold from the layout, italic and alignment from the master's shape.
        EffectiveRunProperties run = body.Paragraphs[0].Runs.First().GetEffective();
        Assert.AreEqual(Length.FromPoints(15), run.Size);
        Assert.IsTrue(run.Bold);
        Assert.IsTrue(run.Italic);
        Assert.AreEqual(TextAlignment.Right, body.Paragraphs[0].GetEffective().Alignment);
        foreach (string part in new[] { RepairDeck.Master1, RepairDeck.Layout1, RepairDeck.Slide1 })
        {
            Assert.AreEqual(Part(source, part), Part(Save(presentation), part));
        }

        body.ListStyle.GetLevel(0)!.DefaultRunProperties.Size = null;
        Assert.AreEqual(Length.FromPoints(16), body.Paragraphs[0].Runs.First().GetEffective().Size);
    }

    [TestMethod]
    public void DefaultLevelOfAShapeListStyle_IsEditable()
    {
        byte[] source = Build((RepairDeck.Slide1, Page("sld", WithListStyle("<a:defPPr algn=\"ctr\"/><a:lvl1pPr marL=\"5\"/>", Paragraph(0, "text")), string.Empty)));
        using Presentation presentation = Load(source);
        ListStyle style = ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.ListStyle;
        Assert.AreEqual(TextAlignment.Center, style.DefaultLevel!.Alignment);

        style.DefaultLevel.Alignment = TextAlignment.Right;
        byte[] saved = Save(presentation);

        string expected = Child(Part(source, RepairDeck.Slide1), "cSld")!.Replace("algn=\"ctr\"", "algn=\"r\"", StringComparison.Ordinal);
        Assert.AreEqual(expected, Child(Part(saved, RepairDeck.Slide1), "cSld"));
        style.ClearDefaultLevel();
        Assert.IsFalse(Part(Save(presentation), RepairDeck.Slide1).Contains("defPPr", StringComparison.Ordinal));
    }

    private static string WithListStyle(string levels, string paragraphs)
    {
        string text = paragraphs.Length == 0 ? "<a:p/>" : paragraphs;
        return Placeholder("body", text).Replace("<a:lstStyle/>", "<a:lstStyle>" + levels + "</a:lstStyle>", StringComparison.Ordinal);
    }

    // The signature and header of a PNG of one pixel.
    private static readonly byte[] s_png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0, 0, 0, 0,
    ];

    private static void AssertStyles(byte[] source, byte[] saved)
    {
        string before = Part(source, RepairDeck.Master1);
        string after = Part(saved, RepairDeck.Master1);
        Assert.AreNotEqual(before, after, "The part was not written again.");
        Assert.AreEqual(Child(before, "txStyles"), Child(after, "txStyles"));
        Assert.AreEqual(Children(before), Children(after));
    }
}
