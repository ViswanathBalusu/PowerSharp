// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>Containers, time nodes, conditions and iteration as they are written (T20.09.01). The readers have a fixture for every attribute, which comes back from the values alone.</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-ANI-014")]
[Requirement("SR-ANI-018")]
[Requirement("SR-ANI-019")]
[Requirement("SR-ANI-040")]
[Requirement("SR-ANI-050")]
public sealed class TimeNodeWriterTests
{
    [TestMethod]
    public void ANewTree_IsWrittenInTheOrderOfTheSchema()
    {
        using Presentation presentation = AnimationDeck.Create();
        SlideTiming timing = presentation.Slides[0].GetOrCreateTiming();
        var sequence = new SequenceTimeNode { NextAction = NextAction.Seek, Concurrent = true };
        sequence.NextConditions.Add(new TimeCondition(TriggerEvent.OnNext, TimeValue.Zero, ElementReference.ForSlide()));
        sequence.PreviousConditions.Add(new TimeCondition(TriggerEvent.OnPrevious));
        var node = new ParallelTimeNode();
        CommonTimeNode common = node.Timing;
        common.Iterate = new TextIteration(IterationUnit.Word, false, Ratio.FromPercent(10));
        common.EndSync = new TimeCondition(TriggerEvent.End, TimeValue.Zero, new RuntimeNodeReference(RuntimeNode.All));
        common.EndConditions.Add(new TimeCondition(delay: TimeValue.Indefinite));
        common.StartConditions.Add(new TimeCondition(delay: TimeValue.Zero));
        common.Decelerate = Ratio.FromPercent(25);
        common.RepeatCount = RepeatCount.FromCount(2.5);
        common.Duration = TimeValue.FromMilliseconds(500);
        common.Children.Add(new ExclusiveTimeNode());
        common.SubNodes.Add(new ParallelTimeNode());
        sequence.Timing.Children.Add(node);
        timing.Root.Timing.Children.Add(sequence);

        Assert.AreEqual(
            "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"><p:childTnLst><p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"2\"><p:childTnLst>"
            + "<p:par><p:cTn id=\"3\" dur=\"500\" repeatCount=\"2500\" decel=\"25000\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:endCondLst><p:cond delay=\"indefinite\"/></p:endCondLst>"
            + "<p:endSync evt=\"end\" delay=\"0\"><p:rtn val=\"all\"/></p:endSync><p:iterate type=\"wd\"><p:tmPct val=\"10000\"/></p:iterate>"
            + "<p:childTnLst><p:excl><p:cTn id=\"4\"/></p:excl></p:childTnLst><p:subTnLst><p:par><p:cTn id=\"5\"/></p:par></p:subTnLst></p:cTn></p:par>"
            + "</p:childTnLst></p:cTn><p:prevCondLst><p:cond evt=\"onPrev\"/></p:prevCondLst><p:nextCondLst><p:cond evt=\"onNext\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:nextCondLst></p:seq></p:childTnLst></p:cTn></p:par></p:tnLst></p:timing>",
            AnimationDeck.Tail(AnimationDeck.Save(presentation), "/ppt/slides/slide1.xml"));
    }

    [TestMethod]
    public void DefaultsThatAreDeclared_AreWritten()
    {
        AssertWritten(Par("id=\"2\" spd=\"100000\" accel=\"0\" decel=\"0\" autoRev=\"0\" display=\"1\" afterEffect=\"0\" nodePh=\"0\""));
    }

    [TestMethod]
    public void ChangedNodes_KeepTheTextOfTheOtherValues()
    {
        string xml = Timing(Par("id=\"2\" spd=\"50%\" autoRev=\"true\" dur=\"0500\""));
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(xml));
        presentation.Slides[0].Timing!.FindNode(2)!.Timing.Fill = TimeNodeFill.Hold;

        string saved = AnimationDeck.Tail(AnimationDeck.Save(presentation), RepairDeck.Slide1);
        Assert.Contains("spd=\"50%\"", saved);
        Assert.Contains("autoRev=\"true\"", saved);
        Assert.Contains("dur=\"0500\"", saved);
        Assert.Contains("fill=\"hold\"", saved);
    }

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional, "50000", "12500", "80000")]
    [DataRow(OoxmlConformance.Strict, "50%", "12.5%", "80%")]
    public void Percentages_AreWrittenInTheFormOfTheConformanceClass(OoxmlConformance conformance, string speed, string fraction, string volume)
    {
        string xml = Par("id=\"2\" spd=\"50000\" accel=\"12500\"", "<p:iterate type=\"el\"><p:tmPct val=\"12500\"/></p:iterate>") + "<p:audio><p:cMediaNode vol=\"80000\"><p:cTn id=\"3\"/><p:tgtEl><p:sldTgt/></p:tgtEl></p:cMediaNode></p:audio>"
            + Behavior("animScale", string.Empty, "<p:by x=\"50000\" y=\"12500\"/>") + Behavior("anim", string.Empty, "<p:tavLst><p:tav tm=\"12500\"/></p:tavLst>").Replace("id=\"5\"", "id=\"6\"", StringComparison.Ordinal);
        byte[] saved = Rewrite(xml, options: new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance } });

        string text = AnimationDeck.Text(saved, RepairDeck.Slide1);
        foreach (string expected in new[] { " spd=\"" + speed + "\"", " accel=\"" + fraction + "\"", "<p:tmPct val=\"" + fraction + "\"", " vol=\"" + volume + "\"", "<p:by x=\"" + speed + "\" y=\"" + fraction + "\"", " tm=\"" + fraction + "\"" })
        {
            Assert.Contains(expected, text);
        }

        using Presentation again = AnimationDeck.Load(saved);
        Assert.AreEqual(50_000, again.Slides[0].Timing!.FindNode(2)!.Timing.Speed!.Value.Units);
    }
}
