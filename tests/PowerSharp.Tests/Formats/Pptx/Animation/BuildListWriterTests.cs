// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>The build list as it is written (T20.09.03): the entries in the order of the list, which PowerPoint sorts by shape ID, with the declared attributes only.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-ANI-120")]
[Requirement("SR-ANI-125")]
public sealed class BuildListWriterTests
{
    [TestMethod]
    public void NewEntries_AreWrittenWithWhatTheyDeclare()
    {
        using Presentation presentation = AnimationDeck.Create();
        BuildList builds = presentation.Slides[0].GetOrCreateTiming().Builds;
        var text = new ParagraphBuild(2) { Build = ParagraphBuildKind.Paragraph, Level = 2, AnimateBackground = true };
        text.Templates.Add(new ParagraphBuildTemplate(new ParallelTimeNode(), 1));
        builds.Add(text);
        builds.Add(new GraphicBuild(3));
        builds.Add(new GraphicBuild(3, 1) { Chart = new ChartBuildProperties(ChartBuildKind.SeriesElement) });
        builds.Add(new GraphicBuild(3, 2) { Diagram = new DiagramBuildProperties(DiagramBuildKind.One, true) });
        builds.Add(new OleChartBuild(4) { Build = OleChartBuildKind.Category });
        builds.Add(new LegacyDiagramBuild(5) { Build = LegacyDiagramBuildKind.ClockwiseIn, UiExpand = false });

        string saved = AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1);
        Assert.Contains(
            "<p:bldLst><p:bldP spid=\"2\" grpId=\"0\" build=\"p\" bldLvl=\"2\" animBg=\"1\"><p:tmplLst><p:tmpl lvl=\"1\"><p:tnLst><p:par><p:cTn/></p:par></p:tnLst></p:tmpl></p:tmplLst></p:bldP>"
            + "<p:bldGraphic spid=\"3\" grpId=\"0\"><p:bldAsOne/></p:bldGraphic><p:bldGraphic spid=\"3\" grpId=\"1\"><p:bldSub><a:bldChart bld=\"seriesEl\"/></p:bldSub></p:bldGraphic>"
            + "<p:bldGraphic spid=\"3\" grpId=\"2\"><p:bldSub><a:bldDgm bld=\"one\" rev=\"1\"/></p:bldSub></p:bldGraphic><p:bldOleChart spid=\"4\" grpId=\"0\" bld=\"category\"/>"
            + "<p:bldDgm spid=\"5\" grpId=\"0\" uiExpand=\"0\" bld=\"cwIn\"/></p:bldLst>",
            saved);
    }

    [TestMethod]
    public void TheOrderOfTheList_IsTheOrderOfTheFile()
    {
        const string Builds = "<p:bldLst><p:bldP spid=\"3\" grpId=\"0\"/><p:bldP spid=\"2\" grpId=\"1\"/><p:bldP spid=\"2\" grpId=\"0\"/></p:bldLst>";
        AssertWritten(string.Empty, Builds);

        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(Timing(string.Empty, Builds), shapes: ShapeXml));
        presentation.Slides[0].Timing!.Builds.Move(2, 0);
        AssertSame(
            Timing(string.Empty, "<p:bldLst><p:bldP spid=\"2\" grpId=\"0\"/><p:bldP spid=\"3\" grpId=\"0\"/><p:bldP spid=\"2\" grpId=\"1\"/></p:bldLst>"),
            AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }
}
