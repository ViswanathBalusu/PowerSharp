// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Slides;

/// <summary>Tests of <see cref="PageReader"/> (T23.04.03), one for each attribute of a page that the model has a place for.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-080")]
[Requirement("FR-ODP-081")]
[Requirement("FR-ODP-082")]
[Requirement("FR-ODP-083")]
[Requirement("FR-ODP-084")]
public sealed class PageReaderTests
{
    [TestMethod]
    [DataRow("Intro", "Intro")]
    [DataRow("page1", null)]
    [DataRow("page12", null)]
    [DataRow("page", "page")]
    [DataRow("page1a", "page1a")]
    [DataRow("Page1", "Page1")]
    public void ReadPage_Name_IsTheSlideNameUnlessAProducerMadeIt(string name, string? expected)
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master).ReadContent("<draw:page draw:name=\"" + name + "\" draw:master-page-name=\"Default\"/>");
        Slide slide = run.Presentation.Slides[0];
        Assert.AreEqual(expected ?? string.Empty, slide.Name ?? string.Empty);
        Assert.AreEqual(expected is null, StyleNameMemory.TryGet(slide, OdfNamespace.Draw, "name", out string? kept));
        if (expected is null)
        {
            Assert.AreEqual(name, kept);
        }

        Assert.AreSame(slide, run.Pages.FindSlide(name));
    }

    [TestMethod]
    public void ReadPresentation_Pages_KeepDocumentOrderAndMasters()
    {
        string second = OdfReadRun.Master.Replace("Default\"", "Second\"", StringComparison.Ordinal);
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master + second).ReadContent(
            "<draw:page draw:name=\"a\" draw:master-page-name=\"Second\"/><draw:page draw:name=\"b\" draw:master-page-name=\"Default\"/><draw:page draw:name=\"c\" draw:master-page-name=\"Second\"/>");
        Assert.AreEqual("a|b|c", string.Join('|', run.Presentation.Slides.Select(static s => s.Name)));
        Assert.AreEqual("Second|Default|Second", string.Join('|', run.Presentation.Slides.Select(static s => s.Layout!.Master!.Name)));
        Assert.AreSame(run.Presentation.Slides[0].Layout, run.Presentation.Slides[2].Layout);
    }

    [TestMethod]
    public void ReadPage_UnknownMaster_FallsBackToTheFirstWithPS2309()
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master).ReadContent("<draw:page draw:name=\"a\" draw:master-page-name=\"Missing\"/><draw:page draw:name=\"b\"/>");
        Assert.AreSame(run.Presentation.Masters[0], run.Presentation.Slides[0].Layout!.Master);
        Assert.AreSame(run.Presentation.Masters[0], run.Presentation.Slides[1].Layout!.Master);
        Assert.AreEqual(2, run.Count("PS2309"));
    }

    [TestMethod]
    public void ReadPage_DuplicateName_IsReportedAndTheFirstPageKeepsIt()
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master).ReadContent(Page(string.Empty) + Page(string.Empty), Style(string.Empty));
        Assert.AreSame(run.Presentation.Slides[0], run.Pages.FindSlide("a"));
        Assert.AreEqual(1, run.Count("PS2306"));
    }

    [TestMethod]
    public void ReadPage_SolidFill_IsTheBackgroundOfTheSlide()
    {
        Slide slide = Read("draw:fill=\"solid\" draw:fill-color=\"#102030\"", out OdfReadRun run);
        using (run)
        {
            Assert.AreEqual("102030", ((SolidFill)slide.Background.Properties!.Fill!).Color.Srgb.ToHex());
        }
    }

    [TestMethod]
    [DataRow("presentation:background-visible=\"false\"", true)]
    [DataRow("presentation:background-visible=\"true\"", false)]
    [DataRow("draw:fill=\"none\"", false)]
    [DataRow("draw:fill=\"none\" presentation:background-visible=\"false\"", true)]
    public void ReadPage_BackgroundVisible_DecidesWhetherTheMasterBackgroundShows(string properties, bool hidden)
    {
        Slide slide = Read(properties, out OdfReadRun run);
        using (run)
        {
            Assert.AreEqual(hidden, slide.Background.Properties?.Fill is NoFill);
            Assert.AreEqual(hidden, slide.Background.Properties is not null);
        }
    }

    [TestMethod]
    [DataRow("presentation:background-objects-visible=\"false\"", false)]
    [DataRow("presentation:background-objects-visible=\"true\"", true)]
    [DataRow("", true)]
    public void ReadPage_BackgroundObjectsVisible_IsShowMasterShapes(string properties, bool expected)
    {
        Slide slide = Read(properties, out OdfReadRun run);
        using (run)
        {
            Assert.AreEqual(expected, slide.ShowMasterShapes);
        }
    }

    [TestMethod]
    [DataRow("presentation:visibility=\"hidden\"", true, 0)]
    [DataRow("presentation:visibility=\"visible\"", false, 0)]
    [DataRow("presentation:visibility=\"sometimes\"", false, 1)]
    public void ReadPage_Visibility_IsHidden(string properties, bool expected, int invalid)
    {
        Slide slide = Read(properties, out OdfReadRun run);
        using (run)
        {
            Assert.AreEqual(expected, slide.Hidden);
            Assert.AreEqual(invalid, run.Count("PS2308"));
        }
    }

    [TestMethod]
    [DataRow("true", "false", "false", "SlideNumber")]
    [DataRow("false", "true", "false", "Footer")]
    [DataRow("false", "false", "true", "DateTime")]
    [DataRow("false", "false", "false", "")]
    public void ReadPage_DisplayFlags_AreTheHeaderAndFooterItems(string number, string footer, string date, string expected)
    {
        string properties = "presentation:display-page-number=\"" + number + "\" presentation:display-footer=\"" + footer + "\" presentation:display-date-time=\"" + date + "\"";
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, MasterWithFooters())
            .ReadContent("<presentation:footer-decl presentation:name=\"f\">Confidential</presentation:footer-decl><presentation:date-time-decl presentation:name=\"d\" presentation:source=\"fixed\">24 May</presentation:date-time-decl>"
                + Page("presentation:use-footer-name=\"f\" presentation:use-date-time-name=\"d\""), Style(properties));
        Slide slide = run.Presentation.Slides[0];
        Shape[] items = [.. slide.Shapes.Shapes];
        Assert.AreEqual(expected, string.Join('|', items.Select(static s => s.Placeholder!.Value.Type.ToString())));
        if (expected is "Footer")
        {
            Assert.AreEqual("Confidential", slide.HeaderFooter.FooterText);
        }
        else if (expected is "DateTime")
        {
            Assert.AreEqual("24 May", OdfReadRun.Text(items[0]));
        }
    }

    [TestMethod]
    public void ReadPage_AutomaticDate_DoesNotDependOnTheClock()
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, MasterWithFooters())
            .ReadContent("<presentation:date-time-decl presentation:name=\"d\" presentation:source=\"current-date\"/>" + Page("presentation:use-date-time-name=\"d\""),
                Style("presentation:display-page-number=\"false\" presentation:display-footer=\"false\" presentation:display-date-time=\"true\""));
        var item = (AutoShape)run.Presentation.Slides[0].Shapes.Shapes.Single();
        TextField field = item.TextBody!.Paragraphs[0].Items.OfType<TextField>().Single();
        Assert.AreEqual(string.Empty, field.CachedText ?? string.Empty);
    }

    [TestMethod]
    public void ReadPage_UnmappedAttributesAndChildren_ArePreserved()
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master).ReadContent("<draw:page draw:name=\"a\" draw:master-page-name=\"Default\" draw:nav-order=\"x y\"><office:forms/></draw:page>");
        Assert.HasCount(2, run.Presentation.Slides[0].Preserved.Where(static p => !p.ToString()!.Contains("style-name", StringComparison.Ordinal)).ToArray());
        Assert.IsGreaterThan(0, run.Count("PS2305"));
    }

    [TestMethod]
    public void ReadPage_MoreShapesThanTheLimit_Stops()
    {
        const string Shape = "<draw:frame svg:width=\"1cm\" svg:height=\"1cm\"><draw:text-box/></draw:frame>";
        using var run = new OdfReadRun(limits: ResourceLimits.Server with { MaxShapesPerSlide = 3 });
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master);
        _ = Assert.ThrowsExactly<PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException>(
            () => run.ReadContent("<draw:page draw:master-page-name=\"Default\">" + string.Concat(Enumerable.Repeat(Shape, 4)) + "</draw:page>"));
    }

    [TestMethod]
    [Requirement("FR-ODP-110")]
    public void ReadPage_ZIndex_OrdersTheShapes()
    {
        static string Box(string name, string z)
        {
            return "<draw:frame draw:name=\"" + name + "\"" + z + " svg:width=\"1cm\" svg:height=\"1cm\"><draw:text-box/></draw:frame>";
        }

        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master).ReadContent(
            "<draw:page draw:name=\"a\" draw:master-page-name=\"Default\">" + Box("x", " draw:z-index=\"2\"") + Box("y", " draw:z-index=\"0\"") + Box("z", " draw:z-index=\"1\"") + "</draw:page>"
            + "<draw:page draw:name=\"b\" draw:master-page-name=\"Default\">" + Box("x", " draw:z-index=\"2\"") + Box("y", string.Empty) + "</draw:page>");
        Assert.AreEqual("yzx", string.Concat(run.Presentation.Slides[0].Shapes.Shapes.Select(static s => s.Name)));
        Assert.AreEqual("xy", string.Concat(run.Presentation.Slides[1].Shapes.Shapes.Select(static s => s.Name)), "an incomplete order is no order");
    }

    private static Slide Read(string properties, out OdfReadRun run)
    {
        run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master).ReadContent(Page(string.Empty), Style(properties));
        return run.Presentation.Slides[0];
    }

    private static string Page(string attributes)
    {
        return "<draw:page draw:name=\"a\" draw:style-name=\"dp1\" draw:master-page-name=\"Default\" " + attributes + "/>";
    }

    private static string Style(string properties)
    {
        return "<style:style style:name=\"dp1\" style:family=\"drawing-page\"><style:drawing-page-properties " + properties + "/></style:style>";
    }

    private static string MasterWithFooters()
    {
        string footers = string.Concat(((string[])["date-time", "footer", "page-number"]).Select(static c =>
            "<draw:frame svg:x=\"1cm\" svg:y=\"14cm\" svg:width=\"6cm\" svg:height=\"1cm\" presentation:class=\"" + c + "\"><draw:text-box/></draw:frame>"));
        return OdfReadRun.Master.Replace("</style:master-page>", footers + "</style:master-page>", StringComparison.Ordinal);
    }
}
