// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>Where <c>p:timing</c> is read and what of it is kept (T20.08.01).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-ANI-001")]
[Requirement("SR-ANI-002")]
[Requirement("SR-ANI-003")]
[Requirement("SR-ANI-005")]
public sealed class TimingReaderSkeletonTests
{
    [TestMethod]
    public void ATiming_IsReadFromEveryKindOfPage()
    {
        string slide = Timing(Par("id=\"2\" dur=\"1\""));
        string layout = Timing(Par("id=\"2\" dur=\"2\""));
        string master = Timing(Par("id=\"2\" dur=\"3\""));
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(slide, layout1: layout, master1: master));

        Assert.AreEqual(1u, presentation.Slides[0].Timing!.FindNode(2)!.Timing.Duration!.Value.Milliseconds);
        Assert.IsNull(presentation.Slides[1].Timing);
        Assert.AreEqual(2u, presentation.Masters[0].Layouts[0].Timing!.FindNode(2)!.Timing.Duration!.Value.Milliseconds);
        Assert.AreEqual(3u, presentation.Masters[0].Timing!.FindNode(2)!.Timing.Duration!.Value.Milliseconds);
    }

    [TestMethod]
    public void ATiming_InAlternateContent_IsReadFromTheChoice()
    {
        string content = "<mc:AlternateContent xmlns:mc=\"" + AnimationDeck.Mc + "\"><mc:Choice xmlns:p14=\"" + AnimationDeck.P14 + "\" Requires=\"p14\">" + Timing(Par("id=\"2\" dur=\"7\"")) + "</mc:Choice><mc:Fallback>" + Timing(Par("id=\"2\" dur=\"8\"")) + "</mc:Fallback></mc:AlternateContent>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(content));

        Assert.AreEqual(7u, presentation.Slides[0].Timing!.FindNode(2)!.Timing.Duration!.Value.Milliseconds);
        presentation.Slides[0].Name = "changed";
        Assert.AreEqual(content, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    public void MoreRootNodes_AreKeptAndReported()
    {
        string timing = Timing(Par("id=\"2\"")).Replace("</p:tnLst>", "<p:par><p:cTn id=\"9\"/></p:par></p:tnLst>", StringComparison.Ordinal);
        var codes = new List<string>();
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(timing), codes);

        Assert.HasCount(1, codes.Where(static code => code == "PS2010"));
        presentation.Slides[0].Timing!.FindNode(2)!.Timing.Duration = TimeValue.FromMilliseconds(5);
        string saved = AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1);
        Assert.Contains("<p:cTn id=\"2\" dur=\"5\"/>", saved);
        Assert.Contains("<p:cTn id=\"9\"/>", saved);
    }

    [TestMethod]
    public void ABuildList_WithoutATree_IsReadAndKept()
    {
        const string Builds = "<p:timing><p:bldLst><p:bldP spid=\"2\" grpId=\"3\"/></p:bldLst><p:extLst><p:ext uri=\"{A}\"/></p:extLst></p:timing>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(Builds, shapes: ShapeXml));

        SlideTiming timing = presentation.Slides[0].Timing!;
        Assert.IsFalse(timing.HasRoot);
        Assert.IsNotNull(timing.Builds.Find(2, 3));
        timing.Builds.Add(new ParagraphBuild(3));
        Assert.AreEqual(Builds.Replace("</p:bldLst>", "<p:bldP spid=\"3\" grpId=\"0\"/></p:bldLst>", StringComparison.Ordinal), AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }
}
