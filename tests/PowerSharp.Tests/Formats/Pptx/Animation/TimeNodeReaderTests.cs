// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>Containers and the attributes of <c>p:cTn</c> (T20.08.02).</summary>
[TestClass]
[Requirement("SR-ANI-010")]
[Requirement("SR-ANI-011")]
[Requirement("SR-ANI-012")]
[Requirement("SR-ANI-013")]
[Requirement("SR-ANI-014")]
[Requirement("SR-ANI-015")]
[Requirement("SR-ANI-016")]
[Requirement("SR-ANI-017")]
[Requirement("SR-ANI-018")]
[Requirement("SR-ANI-019")]
public sealed class TimeNodeReaderTests
{
    [TestMethod]
    [DataRow("presetID=\"53\"", nameof(CommonTimeNode.PresetId), "53")]
    [DataRow("presetClass=\"entr\"", nameof(CommonTimeNode.PresetClass), "Entrance")]
    [DataRow("presetClass=\"exit\"", nameof(CommonTimeNode.PresetClass), "Exit")]
    [DataRow("presetClass=\"emph\"", nameof(CommonTimeNode.PresetClass), "Emphasis")]
    [DataRow("presetClass=\"path\"", nameof(CommonTimeNode.PresetClass), "MotionPath")]
    [DataRow("presetClass=\"verb\"", nameof(CommonTimeNode.PresetClass), "OleVerb")]
    [DataRow("presetClass=\"mediacall\"", nameof(CommonTimeNode.PresetClass), "MediaCall")]
    [DataRow("presetClass=\"other\"", nameof(CommonTimeNode.PresetClassToken), "other")]
    [DataRow("presetSubtype=\"8\"", nameof(CommonTimeNode.PresetSubtype), "8")]
    [DataRow("dur=\"1500\"", nameof(CommonTimeNode.Duration), "1500")]
    [DataRow("dur=\"indefinite\"", nameof(CommonTimeNode.Duration), "indefinite")]
    [DataRow("repeatDur=\"4000\"", nameof(CommonTimeNode.RepeatDuration), "4000")]
    [DataRow("repeatCount=\"2500\"", nameof(CommonTimeNode.RepeatCount), "2500")]
    [DataRow("repeatCount=\"indefinite\"", nameof(CommonTimeNode.RepeatCount), "indefinite")]
    [DataRow("autoRev=\"1\"", nameof(CommonTimeNode.AutoReverse), "True")]
    [DataRow("autoRev=\"false\"", nameof(CommonTimeNode.AutoReverse), "False")]
    [DataRow("restart=\"always\"", nameof(CommonTimeNode.Restart), "Always")]
    [DataRow("restart=\"whenNotActive\"", nameof(CommonTimeNode.Restart), "WhenNotActive")]
    [DataRow("restart=\"never\"", nameof(CommonTimeNode.Restart), "Never")]
    [DataRow("restart=\"other\"", nameof(CommonTimeNode.RestartToken), "other")]
    [DataRow("fill=\"remove\"", nameof(CommonTimeNode.Fill), "Remove")]
    [DataRow("fill=\"freeze\"", nameof(CommonTimeNode.Fill), "Freeze")]
    [DataRow("fill=\"hold\"", nameof(CommonTimeNode.Fill), "Hold")]
    [DataRow("fill=\"transition\"", nameof(CommonTimeNode.Fill), "Transition")]
    [DataRow("fill=\"other\"", nameof(CommonTimeNode.FillToken), "other")]
    [DataRow("syncBehavior=\"canSlip\"", nameof(CommonTimeNode.SyncBehavior), "CanSlip")]
    [DataRow("syncBehavior=\"locked\"", nameof(CommonTimeNode.SyncBehavior), "Locked")]
    [DataRow("syncBehavior=\"other\"", nameof(CommonTimeNode.SyncBehaviorToken), "other")]
    [DataRow("masterRel=\"sameClick\"", nameof(CommonTimeNode.MasterRelation), "SameClick")]
    [DataRow("masterRel=\"lastClick\"", nameof(CommonTimeNode.MasterRelation), "LastClick")]
    [DataRow("masterRel=\"nextClick\"", nameof(CommonTimeNode.MasterRelation), "NextClick")]
    [DataRow("masterRel=\"other\"", nameof(CommonTimeNode.MasterRelationToken), "other")]
    [DataRow("tmFilter=\"0,0; 1,1\"", nameof(CommonTimeNode.TimeFilter), "0,0; 1,1")]
    [DataRow("evtFilter=\"cancelBubble\"", nameof(CommonTimeNode.EventFilter), "cancelBubble")]
    [DataRow("display=\"0\"", nameof(CommonTimeNode.Display), "False")]
    [DataRow("bldLvl=\"3\"", nameof(CommonTimeNode.BuildLevel), "3")]
    [DataRow("grpId=\"4\"", nameof(CommonTimeNode.GroupId), "4")]
    [DataRow("afterEffect=\"1\"", nameof(CommonTimeNode.IsAfterEffect), "True")]
    [DataRow("nodePh=\"1\"", nameof(CommonTimeNode.IsPlaceholderNode), "True")]
    [DataRow("nodeType=\"clickEffect\"", nameof(CommonTimeNode.NodeType), "ClickEffect")]
    [DataRow("nodeType=\"withEffect\"", nameof(CommonTimeNode.NodeType), "WithEffect")]
    [DataRow("nodeType=\"afterEffect\"", nameof(CommonTimeNode.NodeType), "AfterEffect")]
    [DataRow("nodeType=\"clickPar\"", nameof(CommonTimeNode.NodeType), "ClickParagraph")]
    [DataRow("nodeType=\"withGroup\"", nameof(CommonTimeNode.NodeType), "WithGroup")]
    [DataRow("nodeType=\"afterGroup\"", nameof(CommonTimeNode.NodeType), "AfterGroup")]
    [DataRow("nodeType=\"tmRoot\"", nameof(CommonTimeNode.NodeType), "TimingRoot")]
    [DataRow("nodeType=\"other\"", nameof(CommonTimeNode.NodeTypeToken), "other")]
    public void AnAttribute_IsReadAndWritten(string attribute, string property, string expected)
    {
        (SlideTiming timing, string codes) = Read(Par("id=\"2\" " + attribute));

        Assert.AreEqual(string.Empty, codes);
        Assert.AreEqual(expected, ValueOf(timing.FindNode(2)!.Timing, property));
        AssertWritten(Par("id=\"2\" " + attribute));
    }

    [TestMethod]
    [DataRow("50000", 50_000)]
    [DataRow("50%", 50_000)]
    [DataRow("12.5%", 12_500)]
    public void APercentage_IsReadInBothForms(string text, int units)
    {
        (SlideTiming timing, _) = Read(Par("id=\"2\" spd=\"" + text + "\" accel=\"" + text + "\" decel=\"" + text + "\""));

        CommonTimeNode node = timing.FindNode(2)!.Timing;
        Assert.AreEqual((units, units, units), (node.Speed!.Value.Units, node.Accelerate!.Value.Units, node.Decelerate!.Value.Units));
    }

    [TestMethod]
    public void WhatIsNotDeclared_IsNull()
    {
        (SlideTiming timing, _) = Read(Par("id=\"2\""));
        CommonTimeNode node = timing.FindNode(2)!.Timing;
        foreach (string property in new[]
        {
            nameof(node.PresetId), nameof(node.PresetClass), nameof(node.PresetSubtype), nameof(node.Duration), nameof(node.RepeatCount), nameof(node.RepeatDuration), nameof(node.AutoReverse), nameof(node.Restart),
            nameof(node.Fill), nameof(node.SyncBehavior), nameof(node.MasterRelation), nameof(node.TimeFilter), nameof(node.EventFilter), nameof(node.Display), nameof(node.BuildLevel), nameof(node.GroupId),
            nameof(node.IsAfterEffect), nameof(node.IsPlaceholderNode), nameof(node.NodeType),
        })
        {
            Assert.IsNull(ValueOf(node, property), property);
        }

        Assert.IsNull(node.Speed ?? node.Accelerate ?? node.Decelerate);
    }

    [TestMethod]
    [DataRow("", null, null, null)]
    [DataRow(" concurrent=\"1\" prevAc=\"none\" nextAc=\"none\"", true, PreviousAction.None, NextAction.None)]
    [DataRow(" concurrent=\"0\" prevAc=\"skipTimed\" nextAc=\"seek\"", false, PreviousAction.SkipTimed, NextAction.Seek)]
    public void ASequence_HasItsAttributes(string attributes, bool? concurrent, PreviousAction? previous, NextAction? next)
    {
        string xml = "<p:seq" + attributes + "><p:cTn id=\"2\"/><p:prevCondLst><p:cond evt=\"onPrev\"/></p:prevCondLst><p:nextCondLst><p:cond evt=\"onNext\"/></p:nextCondLst></p:seq>";
        var sequence = (SequenceTimeNode)Read(xml).Timing.FindNode(2)!;

        Assert.AreEqual((concurrent, previous, next), (sequence.Concurrent, sequence.PreviousAction, sequence.NextAction));
        Assert.AreEqual((TriggerEvent.OnPrevious, TriggerEvent.OnNext), (sequence.PreviousConditions.Single().Event, sequence.NextConditions.Single().Event));
        AssertWritten(xml);
    }

    [TestMethod]
    public void Containers_AndTheirChildren_AreReadInOrder()
    {
        const string Children = "<p:stCondLst><p:cond delay=\"1\"/></p:stCondLst><p:endCondLst><p:cond delay=\"2\"/></p:endCondLst><p:endSync delay=\"3\"><p:rtn val=\"all\"/></p:endSync><p:iterate type=\"wd\"><p:tmAbs val=\"4\"/></p:iterate>"
            + "<p:childTnLst><p:excl><p:cTn id=\"3\"/></p:excl><p:par><p:cTn id=\"4\"/></p:par></p:childTnLst><p:subTnLst><p:par><p:cTn id=\"5\"/></p:par></p:subTnLst>";
        (SlideTiming timing, string codes) = Read(Par("id=\"2\"", Children));
        CommonTimeNode node = timing.FindNode(2)!.Timing;

        Assert.AreEqual(string.Empty, codes);
        Assert.AreEqual((1u, 2u, 3u, 4u), (node.StartConditions[0].Delay!.Value.Milliseconds, node.EndConditions[0].Delay!.Value.Milliseconds, node.EndSync!.Delay!.Value.Milliseconds, node.Iterate!.IntervalTime!.Value.Milliseconds));
        Assert.IsInstanceOfType<ExclusiveTimeNode>(node.Children[0]);
        Assert.IsInstanceOfType<ParallelTimeNode>(node.Children[1]);
        Assert.AreEqual(5u, node.SubNodes.Single().Timing.Id);
        AssertWritten(Par("id=\"2\"", Children));
    }

    private static string? ValueOf(CommonTimeNode node, string property)
    {
        object? value = property switch
        {
            nameof(node.PresetId) => node.PresetId,
            nameof(node.PresetClass) => node.PresetClass,
            nameof(node.PresetClassToken) => node.PresetClass == EffectClass.Unknown ? node.PresetClassToken : null,
            nameof(node.PresetSubtype) => node.PresetSubtype,
            nameof(node.Duration) => node.Duration,
            nameof(node.RepeatDuration) => node.RepeatDuration,
            nameof(node.RepeatCount) => node.RepeatCount,
            nameof(node.AutoReverse) => node.AutoReverse,
            nameof(node.Restart) => node.Restart,
            nameof(node.RestartToken) => node.Restart == TimeNodeRestart.Unknown ? node.RestartToken : null,
            nameof(node.Fill) => node.Fill,
            nameof(node.FillToken) => node.Fill == TimeNodeFill.Unknown ? node.FillToken : null,
            nameof(node.SyncBehavior) => node.SyncBehavior,
            nameof(node.SyncBehaviorToken) => node.SyncBehavior == TimeNodeSync.Unknown ? node.SyncBehaviorToken : null,
            nameof(node.MasterRelation) => node.MasterRelation,
            nameof(node.MasterRelationToken) => node.MasterRelation == MasterRelation.Unknown ? node.MasterRelationToken : null,
            nameof(node.TimeFilter) => node.TimeFilter,
            nameof(node.EventFilter) => node.EventFilter,
            nameof(node.Display) => node.Display,
            nameof(node.BuildLevel) => node.BuildLevel,
            nameof(node.GroupId) => node.GroupId,
            nameof(node.IsAfterEffect) => node.IsAfterEffect,
            nameof(node.IsPlaceholderNode) => node.IsPlaceholderNode,
            nameof(node.NodeType) => node.NodeType,
            nameof(node.NodeTypeToken) => node.NodeType == TimeNodeType.Unknown ? node.NodeTypeToken : null,
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, null),
        };
        return value?.ToString();
    }
}
