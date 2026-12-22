// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;
using static PowerSharp.Tests.Formats.Pptx.Animation.TimingFixtures;

namespace PowerSharp.Tests.Animation;

/// <summary>The structure of the sequences (T20.09.05) and what an edit leaves of it.</summary>
[TestClass]
[Requirement("FR-ANI-260")]
public sealed class CanonicalStructureTests
{
    private const string Interactive = "<p:seq><p:cTn id=\"60\" nodeType=\"interactiveSeq\"><p:childTnLst>";

    [TestMethod]
    [DataRow("")]
    [DataRow("<p:par><p:cTn id=\"9\"/></p:par>")]
    public void ATree_WithoutSequences_IsCanonical(string content)
    {
        (SlideTiming timing, string codes) = Read(content);

        Assert.AreEqual(string.Empty, codes);
        Assert.IsTrue(timing.IsCanonical);
        Assert.IsNull(timing.GetCanonicalReport().Node);
        Assert.IsNull(timing.GetCanonicalReport().Reason);
    }

    [TestMethod]
    public void TheThreeLevels_AreCanonical_WhateverElseTheyHave()
    {
        string group = Level(4, "0", Effect(5) + Effect(7, "withEffect")) + Level(9, "500", Effect(10, "afterEffect"));
        string typed = "<p:par><p:cTn id=\"3\" nodeType=\"clickPar\" u:a=\"1\" xmlns:u=\"urn:test\"><p:childTnLst><p:par><p:cTn id=\"20\" nodeType=\"withGroup\"><p:childTnLst>" + Effect(21) + "</p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par>";
        (SlideTiming timing, string codes) = Read(MainSequence(typed + Level(30, "indefinite", group)) + Interactive + Level(61, "0", Level(62, "0", Effect(63))) + "</p:childTnLst></p:cTn></p:seq>");

        Assert.AreEqual(string.Empty, codes);
        Assert.IsTrue(timing.IsCanonical);
    }

    public static IEnumerable<object[]> Broken()
    {
        string effect = Effect(5);
        yield return [MainSequence(Level(3, "0", effect)), 5u];
        yield return [MainSequence(effect), 5u];
        yield return [MainSequence(Level(3, "0", Level(4, "0", Level(8, "0", effect)))), 8u];
        yield return [MainSequence(Level(3, "0", Level(4, "0", effect + "<p:set><p:cBhvr><p:cTn id=\"9\"/><p:tgtEl><p:sldTgt/></p:tgtEl></p:cBhvr></p:set>"))), 9u];
        yield return [MainSequence("<p:excl><p:cTn id=\"3\"/></p:excl>"), 3u];
        yield return ["<p:par><p:cTn id=\"2\" nodeType=\"mainSeq\"/></p:par>", 2u];
        yield return [MainSequence(Level(3, "0", Level(4, "0", effect))) + Interactive + "<p:seq><p:cTn id=\"61\"/></p:seq></p:childTnLst></p:cTn></p:seq>", 61u];
    }

    [TestMethod]
    [DynamicData(nameof(Broken))]
    public void AnotherStructure_NamesItsFirstNode(string content, uint node)
    {
        (SlideTiming timing, string codes) = Read(content);
        CanonicalReport report = timing.GetCanonicalReport();

        Assert.AreEqual("PS2010", codes);
        Assert.IsFalse(timing.IsCanonical);
        Assert.AreEqual(node, report.Node!.Timing.Id);
        Assert.IsNotNull(report.Reason);
        AssertWritten(content);
    }

    [TestMethod]
    [Requirement("FR-ANI-262")]
    public void TheGroupsAfterAnEffect_MoveWhenItGoes()
    {
        // 500 ms, then 1000 ms, then the last group, which starts at 1500.
        string group = Level(4, "0", Effect(5)) + Level(9, "500", Effect(10, "afterEffect").Replace("dur=\"500\"", "dur=\"1000\"", StringComparison.Ordinal)) + Level(20, "1500", Effect(21, "afterEffect"));
        using Presentation presentation = TargetDeck.Create(Timing(MainSequence(Level(3, "indefinite", group))));
        SlideTiming timing = presentation.Slides[0].Timing!;
        Assert.AreEqual(1000, EffectNodes.EndOf(timing.FindNode(9)!));

        EffectNodes.Remove(timing, timing.FindNode(10)!);

        Assert.AreEqual(500, EffectNodes.DelayOf(timing.FindNode(20)!));
        Assert.IsTrue(timing.IsCanonical);
    }
}
