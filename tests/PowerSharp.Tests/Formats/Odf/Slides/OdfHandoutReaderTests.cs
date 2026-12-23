// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Slides;

/// <summary>Tests of <see cref="OdfHandoutReader"/> (T23.13.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-322")]
public sealed class OdfHandoutReaderTests
{
    private const string Layouts =
        OdfReadRun.PageLayout + "<style:page-layout style:name=\"PM0\"><style:page-layout-properties fo:page-width=\"21cm\" fo:page-height=\"29.7cm\"/></style:page-layout>"
        + "<style:style style:name=\"dp1\" style:family=\"drawing-page\"><style:drawing-page-properties draw:fill=\"solid\" draw:fill-color=\"#fafafa\"/></style:style>";

    private static string Handout(int slides, string more = "")
    {
        string thumbnails = string.Concat(Enumerable.Range(0, slides).Select(static i => "<draw:page-thumbnail draw:layer=\"backgroundobjects\" svg:width=\"8cm\" svg:height=\"4.5cm\" svg:x=\"1cm\" svg:y=\"" + (1 + (5 * i)) + "cm\"/>"));
        return "<style:handout-master presentation:presentation-page-layout-name=\"AL0T1\" style:page-layout-name=\"PM0\" draw:style-name=\"dp1\">" + thumbnails + more + "</style:handout-master>";
    }

    private static string Frame(string presentationClass, string field, string x, string y)
    {
        return "<draw:frame svg:x=\"" + x + "\" svg:y=\"" + y + "\" svg:width=\"9cm\" svg:height=\"1cm\" presentation:class=\"" + presentationClass + "\"><draw:text-box><text:p>" + field + "</text:p></draw:text-box></draw:frame>";
    }

    [TestMethod]
    [DataRow(1, PrintWhat.Handouts1)]
    [DataRow(4, PrintWhat.Handouts4)]
    [DataRow(6, PrintWhat.Handouts6)]
    public void Read_Thumbnails_AreTheSlidesPerPage(int slides, PrintWhat expected)
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, Handout(slides) + OdfReadRun.Master, Layouts);
        Assert.AreEqual(slides, run.Masters.Handout.SlidesPerPage);
        Assert.HasCount(slides, run.Presentation.HandoutMaster!.Preserved.Where(static p => p.LocalName == "page-thumbnail").ToArray(), "the places of the slides are kept");
        Assert.IsEmpty(run.Presentation.HandoutMaster.Shapes.Shapes);

        const string Print = "<config:config-item-set config:name=\"ooo:configuration-settings\"><config:config-item config:name=\"IsPrintHandout\" config:type=\"boolean\">true</config:config-item></config:config-item-set>";
        _ = run.ReadSettings(Print, run.Masters.Handout.SlidesPerPage);
        Assert.AreEqual(expected, run.Presentation.Print.What);
    }

    [TestMethod]
    public void Read_FramesSizeAndBackground_AreThoseOfTheHandoutMaster()
    {
        string frames = Frame("header", "<presentation:header/>", "0cm", "0cm") + Frame("date-time", "<presentation:date-time/>", "12cm", "0cm")
            + Frame("footer", "<presentation:footer/>", "0cm", "28cm") + Frame("page-number", "<text:page-number>1</text:page-number>", "12cm", "28cm");
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, Handout(2, frames) + OdfReadRun.Master, Layouts);
        HandoutMaster master = run.Presentation.HandoutMaster!;
        Assert.AreEqual("Header|DateTime 1|Footer 2|SlideNumber 3", string.Join('|', OdfReadRun.Placeholders(master)));
        Assert.AreEqual((OdfReadRun.Cm(12), OdfReadRun.Cm(28), OdfReadRun.Cm(9), OdfReadRun.Cm(1)), OdfReadRun.Box(master.Shapes.Shapes[3]));
        Assert.AreEqual(OdfReadRun.Cm(21), run.Presentation.NotesSize.Width.Emu);
        Assert.AreEqual(OdfReadRun.Cm(29.7), run.Presentation.NotesSize.Height.Emu);
        Assert.IsInstanceOfType<SolidFill>(master.Background.Properties!.Fill);
        Assert.AreEqual(OdfReadRun.Cm(28), run.Presentation.SlideSize.Width.Emu, "the slides have the size of the master page");
    }

    [TestMethod]
    public void Read_NoHandoutMaster_LeavesTheModelWithoutOne()
    {
        using var run = new OdfReadRun();
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master);
        Assert.IsNull(run.Presentation.HandoutMaster);
        Assert.AreEqual(0, run.Masters.Handout.SlidesPerPage);
    }
}
