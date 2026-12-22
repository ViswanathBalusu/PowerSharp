// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>Targets and media nodes (T20.08.05).</summary>
[TestClass]
[Requirement("SR-ANI-090")]
[Requirement("SR-ANI-091")]
[Requirement("SR-ANI-092")]
[Requirement("SR-ANI-093")]
[Requirement("SR-ANI-110")]
[Requirement("SR-ANI-111")]
public sealed class TargetReaderTests
{
    private const string Guid = "{0F8FAD5B-D9CB-469F-A165-70867728950E}";

    public static IEnumerable<object[]> Targets()
    {
        var id = System.Guid.Parse(Guid);
        yield return ["<p:sldTgt/>", new SlideTarget()];
        yield return ["<p:inkTgt spid=\"3\"/>", new InkTarget(3)];
        yield return ["<p:sndTgt r:embed=\"rId20\" name=\"a.wav\" builtIn=\"1\"/>", new SoundTarget(PowerSharp.Primitives.Blobs.BlobId.Compute(AnimationDeck.Wave), "a.wav", true)];
        yield return ["<p:sndTgt r:embed=\"rId20\"/>", new SoundTarget(PowerSharp.Primitives.Blobs.BlobId.Compute(AnimationDeck.Wave))];
        foreach ((string content, ShapeSubTarget? sub) in new (string, ShapeSubTarget?)[]
        {
            (string.Empty, null),
            ("<p:bg/>", new BackgroundSubTarget()),
            ("<p:subSp spid=\"7\"/>", new SubShapeSubTarget(7)),
            ("<p:oleChartEl type=\"gridLegend\"/>", new OleChartSubTarget(OleChartElementKind.GridLegend)),
            ("<p:oleChartEl type=\"series\" lvl=\"0\"/>", new OleChartSubTarget(OleChartElementKind.Series, 0)),
            ("<p:oleChartEl type=\"category\" lvl=\"1\"/>", new OleChartSubTarget(OleChartElementKind.Category, 1)),
            ("<p:oleChartEl type=\"ptInSeries\" lvl=\"2\"/>", new OleChartSubTarget(OleChartElementKind.PointInSeries, 2)),
            ("<p:oleChartEl type=\"ptInCategory\" lvl=\"3\"/>", new OleChartSubTarget(OleChartElementKind.PointInCategory, 3)),
            ("<p:txEl><p:pRg st=\"0\" end=\"2\"/></p:txEl>", new ParagraphRangeSubTarget(0, 2)),
            ("<p:txEl><p:charRg st=\"4\" end=\"4\"/></p:txEl>", new CharacterRangeSubTarget(4, 4)),
            ("<p:graphicEl><a:dgm id=\"" + Guid + "\" bldStep=\"sp\"/></p:graphicEl>", new DiagramElementSubTarget(id, DiagramBuildStep.Shape)),
            ("<p:graphicEl><a:dgm id=\"" + Guid + "\" bldStep=\"bg\"/></p:graphicEl>", new DiagramElementSubTarget(id, DiagramBuildStep.Background)),
            ("<p:graphicEl><a:chart bldStep=\"gridLegend\"/></p:graphicEl>", new ChartElementSubTarget(null, null, ChartBuildStep.GridLegend)),
            ("<p:graphicEl><a:chart seriesIdx=\"1\" bldStep=\"series\"/></p:graphicEl>", new ChartElementSubTarget(1, null, ChartBuildStep.Series)),
            ("<p:graphicEl><a:chart categoryIdx=\"2\" bldStep=\"category\"/></p:graphicEl>", new ChartElementSubTarget(null, 2, ChartBuildStep.Category)),
            ("<p:graphicEl><a:chart seriesIdx=\"0\" categoryIdx=\"1\" bldStep=\"ptInSeries\"/></p:graphicEl>", new ChartElementSubTarget(0, 1, ChartBuildStep.PointInSeries)),
            ("<p:graphicEl><a:chart seriesIdx=\"0\" categoryIdx=\"1\" bldStep=\"ptInCategory\"/></p:graphicEl>", new ChartElementSubTarget(0, 1, ChartBuildStep.PointInCategory)),
            ("<p:graphicEl><a:chart bldStep=\"allPts\"/></p:graphicEl>", new ChartElementSubTarget(null, null, ChartBuildStep.AllPoints)),
        })
        {
            yield return ["<p:spTgt spid=\"2\">" + content + "</p:spTgt>", new ShapeTarget(2, sub)];
        }
    }

    [TestMethod]
    [DynamicData(nameof(Targets))]
    public void ATarget_IsReadAndWritten(string xml, AnimationTarget expected)
    {
        string behavior = Behavior("set", string.Empty, "<p:to><p:intVal val=\"1\"/></p:to>", target: xml);
        (SlideTiming timing, string codes) = Read(behavior);

        Assert.AreEqual(string.Empty, codes);
        Assert.AreEqual(expected, ((SetBehavior)timing.FindNode(5)!).Target);
        AssertWritten(behavior);
    }

    [TestMethod]
    public void NegativeIndices_MeanNotApplicable()
    {
        string xml = Behavior("set", string.Empty, "<p:to><p:intVal val=\"1\"/></p:to>", target: "<p:spTgt spid=\"2\"><p:graphicEl><a:chart seriesIdx=\"-1\" categoryIdx=\"-3\" bldStep=\"gridLegend\"/></p:graphicEl></p:spTgt>");

        Assert.AreEqual(new ShapeTarget(2, new ChartElementSubTarget(null, null, ChartBuildStep.GridLegend)), ((SetBehavior)Read(xml).Timing.FindNode(5)!).Target);
    }

    [TestMethod]
    [DataRow("<p:spTgt/>")]
    [DataRow("<p:spTgt spid=\"x\"/>")]
    [DataRow("<p:spTgt spid=\"2\"><p:txEl><p:pRg st=\"3\" end=\"1\"/></p:txEl></p:spTgt>")]
    [DataRow("<p:spTgt spid=\"2\"><p:graphicEl><a:dgm id=\"x\"/></p:graphicEl></p:spTgt>")]
    [DataRow("<p:spTgt spid=\"2\"><u:part xmlns:u=\"urn:test\"/></p:spTgt>")]
    [DataRow("<p:sndTgt r:embed=\"rId404\"/>")]
    public void ATarget_ThatIsNotKnown_IsNullAndKept(string xml)
    {
        string behavior = Behavior("set", string.Empty, "<p:to><p:intVal val=\"1\"/></p:to>", target: xml);
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(Timing(behavior), shapes: ShapeXml));
        TimeNode node = presentation.Slides[0].Timing!.FindNode(5)!;

        Assert.IsNull(((SetBehavior)node).Target);
        node.Timing.Duration = TimeValue.FromMilliseconds(9);
        AssertSame(Timing(behavior.Replace("dur=\"500\"", "dur=\"9\"", StringComparison.Ordinal)), AnimationDeck.Tail(AnimationDeck.Save(presentation), "/ppt/slides/slide1.xml"));
    }

    [TestMethod]
    public void MediaNodes_HaveTheirValues()
    {
        const string Video = "<p:video fullScrn=\"1\"><p:cMediaNode vol=\"25000\" mute=\"1\" numSld=\"4\" showWhenStopped=\"0\"><p:cTn id=\"2\"/><p:tgtEl><p:spTgt spid=\"3\"/></p:tgtEl></p:cMediaNode></p:video>";
        const string Audio = "<p:audio isNarration=\"1\"><p:cMediaNode><p:cTn id=\"3\"/><p:tgtEl><p:sndTgt r:embed=\"rId20\" name=\"a\"/></p:tgtEl></p:cMediaNode></p:audio>";
        SlideTiming timing = Read(Video + Audio).Timing;
        var video = (MediaTimeNode)timing.FindNode(2)!;
        var audio = (MediaTimeNode)timing.FindNode(3)!;

        Assert.AreEqual((MediaNodeKind.Video, true, null, 25_000, true, 4u, false), (video.Kind, video.FullScreen, video.IsNarration, video.Volume!.Value.Units, video.Mute, video.NumberOfSlides, video.ShowWhenStopped));
        Assert.AreEqual((MediaNodeKind.Audio, null, true, null, null, null, null), (audio.Kind, audio.FullScreen, audio.IsNarration, audio.Volume, audio.Mute, audio.NumberOfSlides, audio.ShowWhenStopped));
        Assert.IsInstanceOfType<SoundTarget>(audio.Target);
        AssertWritten(Video + Audio);
    }

    [TestMethod]
    public void ExtensionContent_OfAMediaNode_IsKept()
    {
        const string Media = "<p:video><p:cMediaNode><p:cTn id=\"2\"/><p:tgtEl><p:spTgt spid=\"3\"/></p:tgtEl></p:cMediaNode><p:extLst><p:ext uri=\"{A}\"><u:x xmlns:u=\"urn:test\"/></p:ext></p:extLst></p:video>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(Timing(Media), shapes: ShapeXml));
        ((MediaTimeNode)presentation.Slides[0].Timing!.FindNode(2)!).Mute = true;

        AssertSame(Timing(Media.Replace("<p:cMediaNode>", "<p:cMediaNode mute=\"1\">", StringComparison.Ordinal)), AnimationDeck.Tail(AnimationDeck.Save(presentation), "/ppt/slides/slide1.xml"));
    }
}
