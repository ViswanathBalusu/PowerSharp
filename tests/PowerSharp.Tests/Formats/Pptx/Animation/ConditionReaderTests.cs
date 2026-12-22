// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>Conditions and iteration (T20.08.03).</summary>
[TestClass]
[Requirement("SR-ANI-040")]
[Requirement("SR-ANI-041")]
[Requirement("SR-ANI-042")]
[Requirement("SR-ANI-043")]
[Requirement("SR-ANI-050")]
public sealed class ConditionReaderTests
{
    [TestMethod]
    [DataRow("onBegin", TriggerEvent.OnBegin)]
    [DataRow("onEnd", TriggerEvent.OnEnd)]
    [DataRow("begin", TriggerEvent.Begin)]
    [DataRow("end", TriggerEvent.End)]
    [DataRow("onClick", TriggerEvent.OnClick)]
    [DataRow("onDblClick", TriggerEvent.OnDoubleClick)]
    [DataRow("onMouseOver", TriggerEvent.OnMouseOver)]
    [DataRow("onMouseOut", TriggerEvent.OnMouseOut)]
    [DataRow("onNext", TriggerEvent.OnNext)]
    [DataRow("onPrev", TriggerEvent.OnPrevious)]
    [DataRow("onStopAudio", TriggerEvent.OnStopAudio)]
    [DataRow("later", TriggerEvent.Unknown)]
    public void AnEvent_IsRead(string token, TriggerEvent expected)
    {
        string xml = Par("id=\"2\"", "<p:stCondLst><p:cond evt=\"" + token + "\" delay=\"indefinite\"/></p:stCondLst>");
        TimeCondition condition = Read(xml).Timing.FindNode(2)!.Timing.StartConditions.Single();

        Assert.AreEqual((expected, token, TimeValue.Indefinite), (condition.Event, condition.EventToken, condition.Delay));
        Assert.IsNull(condition.Target);
        AssertWritten(xml);
    }

    [TestMethod]
    [DataRow("<p:tn val=\"1\"/>", "node 1")]
    [DataRow("<p:rtn val=\"first\"/>", "First")]
    [DataRow("<p:rtn val=\"last\"/>", "Last")]
    [DataRow("<p:rtn val=\"all\"/>", "All")]
    [DataRow("<p:tgtEl><p:sldTgt/></p:tgtEl>", "Slide ")]
    [DataRow("<p:tgtEl><p:spTgt spid=\"3\"/></p:tgtEl>", "Shape 3")]
    [DataRow("<p:tgtEl><p:inkTgt spid=\"3\"/></p:tgtEl>", "Ink 3")]
    public void ATarget_IsRead(string content, string expected)
    {
        string xml = Par("id=\"2\"", "<p:stCondLst><p:cond delay=\"0\">" + content + "</p:cond></p:stCondLst>");
        (SlideTiming timing, string codes) = Read(xml);
        ConditionTarget? target = timing.FindNode(2)!.Timing.StartConditions.Single().Target;

        Assert.AreEqual(string.Empty, codes);
        Assert.AreEqual(expected, target switch
        {
            TimeNodeReference node => "node " + node.TimeNodeId,
            RuntimeNodeReference runtime => runtime.Node.ToString(),
            ElementReference element => element.Kind + " " + element.ShapeId,
            _ => null,
        });
        AssertWritten(xml);
    }

    [TestMethod]
    public void TheListsKeepTheirOrder_AndAnEndSyncIsOne()
    {
        const string Xml = "<p:seq><p:cTn id=\"2\"><p:stCondLst><p:cond delay=\"1\"/><p:cond delay=\"2\"/></p:stCondLst><p:endCondLst><p:cond delay=\"3\"/><p:cond delay=\"4\"/></p:endCondLst><p:endSync evt=\"end\" delay=\"5\"><p:rtn val=\"last\"/></p:endSync></p:cTn>"
            + "<p:prevCondLst><p:cond delay=\"6\"/><p:cond delay=\"7\"/></p:prevCondLst><p:nextCondLst><p:cond delay=\"8\"/><p:cond delay=\"9\"/></p:nextCondLst></p:seq>";
        var sequence = (SequenceTimeNode)Read(Xml).Timing.FindNode(2)!;

        uint?[] delays = [.. sequence.Timing.StartConditions.Concat(sequence.Timing.EndConditions).Append(sequence.Timing.EndSync!).Concat(sequence.PreviousConditions).Concat(sequence.NextConditions).Select(static condition => condition.Delay!.Value.Milliseconds)];
        CollectionAssert.AreEqual(new uint?[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, delays);
        AssertWritten(Xml);
    }

    [TestMethod]
    [DataRow("<p:iterate type=\"el\"><p:tmAbs val=\"100\"/></p:iterate>", IterationUnit.Element, false, 100, null)]
    [DataRow("<p:iterate type=\"wd\" backwards=\"1\"><p:tmPct val=\"10000\"/></p:iterate>", IterationUnit.Word, true, null, 10_000)]
    [DataRow("<p:iterate type=\"lt\"><p:tmPct val=\"0\"/></p:iterate>", IterationUnit.Letter, false, null, 0)]
    public void AnIteration_IsReadInBothForms(string content, IterationUnit unit, bool backwards, int? milliseconds, int? fraction)
    {
        TextIteration iteration = Read(Par("id=\"2\"", content)).Timing.FindNode(2)!.Timing.Iterate!;

        Assert.AreEqual((unit, backwards, (uint?)milliseconds, fraction), (iteration.Unit, iteration.Backwards, iteration.IntervalTime?.Milliseconds, iteration.IntervalFraction?.Units));
        AssertWritten(Par("id=\"2\"", content));
    }

    [TestMethod]
    public void AnIteration_ReadsAStrictPercentage()
    {
        TextIteration iteration = Read(Par("id=\"2\"", "<p:iterate><p:tmPct val=\"12.5%\"/></p:iterate>")).Timing.FindNode(2)!.Timing.Iterate!;

        Assert.AreEqual((IterationUnit.Element, 12_500), (iteration.Unit, iteration.IntervalFraction!.Value.Units));
    }
}
