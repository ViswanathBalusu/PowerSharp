// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>What an edit leaves as the file has it (T20.09.04).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-ANI-003")]
[Requirement("SR-ANI-004")]
[Requirement("SR-ANI-216")]
[Requirement("SR-ANI-217")]
public sealed class TimingWriterFidelityTests
{
    [TestMethod]
    public void AnEdit_ThatIsUndone_LeavesTheTextOfTheFile()
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(TimingSamples.Unknown, shapes: ShapeXml));
        CommonTimeNode node = presentation.Slides[0].Timing!.FindNode(9)!.Timing;
        node.Duration = TimeValue.Zero;
        node.Duration = TimeValue.FromMilliseconds(500);

        Assert.AreEqual(TimingSamples.Unknown, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }

    [TestMethod]
    public void AnEditedTree_KeepsTheIdsAndTheOrderOfTheOthers()
    {
        string xml = Timing(Par("id=\"40\" dur=\"1\"") + Par("id=\"7\" dur=\"2\"") + Behavior("set", string.Empty, "<p:to><p:strVal val=\"visible\"/></p:to>", " rctx=\"PPT\""));
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(xml, shapes: ShapeXml));
        SlideTiming timing = presentation.Slides[0].Timing!;
        timing.Root.Timing.Children.Insert(1, new ParallelTimeNode());

        string saved = AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1);
        AssertSame(xml.Replace("<p:par><p:cTn id=\"7\"", "<p:par><p:cTn id=\"41\"/></p:par><p:par><p:cTn id=\"7\"", StringComparison.Ordinal), saved);
    }

    [TestMethod]
    public void AlternateContent_StaysWhileItsTimingDoes_AndIsReportedWhenItGoes()
    {
        string content = "<mc:AlternateContent xmlns:mc=\"" + AnimationDeck.Mc + "\"><mc:Choice xmlns:p14=\"" + AnimationDeck.P14 + "\" Requires=\"p14\">" + Timing(Par("id=\"2\" dur=\"7\"")) + "</mc:Choice><mc:Fallback/></mc:AlternateContent>";
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(content));
        presentation.Slides[0].Name = "changed";
        Assert.AreEqual(content, AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1));

        presentation.Slides[0].Timing!.FindNode(2)!.Timing.Duration = TimeValue.FromMilliseconds(8);
        var sink = new CollectingDiagnosticsSink();
        byte[] saved = AnimationDeck.Save(presentation, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS2015"));
        Assert.AreEqual(Timing(Par("id=\"2\" dur=\"8\"").Replace("></p:cTn>", "/>", StringComparison.Ordinal)), AnimationDeck.Tail(saved, RepairDeck.Slide1));
    }

    [TestMethod]
    public void AnEmptyNewTiming_IsNotWritten()
    {
        using Presentation presentation = AnimationDeck.Create();
        _ = presentation.Slides[0].GetOrCreateTiming().Root;

        Assert.DoesNotContain("<p:timing", AnimationDeck.Text(AnimationDeck.Save(presentation), RepairDeck.Slide1));
    }
}
