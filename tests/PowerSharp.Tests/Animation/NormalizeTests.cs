// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>Timings that are not in the structure of PowerPoint (T20.11.07).</summary>
[TestClass]
[Requirement("FR-ANI-153")]
[Requirement("FR-ANI-154")]
[Requirement("FR-ANI-155")]
public sealed class NormalizeTests
{
    private static readonly string s_canonical = Click(3, Group(4, "0", Effect(5)));

    [TestMethod]
    public void AnEditOfAnotherStructure_NamesTheNode_AndTheTreeCanStillBeChanged()
    {
        using Presentation presentation = Create(Click(3, Group(4, "0", Group(44, "0", Effect(5)))));
        Slide slide = presentation.Slides[0];
        SlideTiming timing = slide.Timing!;
        MainSequence sequence = timing.MainSequence;
        AnimationEffect effect = sequence.Effects.Single();
        long version = presentation.Version;
        Action[] edits =
        [
            () => sequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick), () => sequence.RemoveEffect(effect), sequence.Clear,
            () => sequence.MoveEffect(effect, 0), () => effect.Trigger = EffectTrigger.WithPrevious, () => effect.Timing.Delay = TimeSpan.FromSeconds(1),
            () => timing.AddInteractiveSequence(slide.Shapes.FindById(4)!),
        ];
        foreach (Action edit in edits)
        {
            FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(edit);
            Assert.AreEqual("PS2010", exception.Code.ToString());
            StringAssert.Contains(exception.Message, "The time node 44 is the first that differs");
        }

        Assert.AreEqual(version, presentation.Version);
        effect.Node.Timing.Duration = TimeValue.FromMilliseconds(3);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void ContainersThatOnlyDelay_AreTakenOut()
    {
        AssertNormalized(
            Click(3, Group(4, "0", Group(44, "200", Group(45, "50", Effect(5), Effect(10, "withEffect"))))),
            Click(3, Group(4, "250", Effect(5), Effect(10, "withEffect"))));
    }

    [TestMethod]
    public void AGroupThatHoldsEffectsAndGroups_IsSplit()
    {
        AssertNormalized(
            Click(3, Group(4, "0", Effect(5), Effect(10, "withEffect"), Group(44, "500", Effect(20, "withEffect")), Group(45, "900", Effect(30, "withEffect")))),
            Click(3, Group(4, "0", Effect(5), Effect(10, "withEffect")), Group(44, "500", Effect(20, "afterEffect")), Group(45, "900", Effect(30, "afterEffect"))));
    }

    [TestMethod]
    public void GroupsThatStartTogether_BecomeOne()
    {
        AssertNormalized(
            Click(3, Group(4, "0", Group(44, "100", Effect(5)), Group(45, "100", Effect(10, "withEffect")))),
            Click(3, Group(4, "100", Effect(5), Effect(10, "withEffect"))));
    }

    [TestMethod]
    public void AnEffectWithoutGroups_GetsThem()
    {
        // The effect waits for the click itself; afterwards its click group does.
        AssertNormalized(
            s_canonical + Effect(10).Replace("<p:cond delay=\"0\"/>", "<p:cond delay=\"indefinite\"/>", StringComparison.Ordinal),
            s_canonical + Click(8, Group(9, "0", Effect(10))));

        AssertNormalized(Click(3, Effect(5)), s_canonical);
    }

    [TestMethod]
    public void WhatEveryBehaviorDoes_TheEffectDoes()
    {
        const string Repeat = " repeatCount=\"3000\" autoRev=\"1\"";
        AssertNormalized(Click(3, Group(4, "0", Behaviors("", Repeat, Repeat))), Click(3, Group(4, "0", Behaviors(Repeat, "", ""))));

        // They do not do the same, so that the effect cannot do it for them.
        string different = Click(3, Group(4, "0", Behaviors("", Repeat, "")));
        AssertNormalized(different, different);
    }

    [TestMethod]
    [DataRow("sequence in a group", "<p:seq><p:cTn id=\"44\" fill=\"hold\"><p:childTnLst>EFFECT</p:childTnLst></p:cTn></p:seq>")]
    [DataRow("exclusive container", "<p:excl><p:cTn id=\"44\" fill=\"hold\"><p:childTnLst>EFFECT</p:childTnLst></p:cTn></p:excl>")]
    [DataRow("container that repeats", "<p:par><p:cTn id=\"44\" fill=\"hold\" repeatCount=\"2000\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>EFFECT</p:childTnLst></p:cTn></p:par>")]
    [DataRow("container with a duration", "<p:par><p:cTn id=\"44\" fill=\"hold\" dur=\"100\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>EFFECT</p:childTnLst></p:cTn></p:par>")]
    [DataRow("container that lets go", "<p:par><p:cTn id=\"44\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>EFFECT</p:childTnLst></p:cTn></p:par>")]
    [DataRow("container that waits", "<p:par><p:cTn id=\"44\" fill=\"hold\"><p:stCondLst><p:cond delay=\"indefinite\"/></p:stCondLst><p:childTnLst>EFFECT</p:childTnLst></p:cTn></p:par>")]
    [DataRow("container that an event starts", "<p:par><p:cTn id=\"44\" fill=\"hold\"><p:stCondLst><p:cond evt=\"onClick\" delay=\"0\"><p:tgtEl><p:spTgt spid=\"4\"/></p:tgtEl></p:cond></p:stCondLst><p:childTnLst>EFFECT</p:childTnLst></p:cTn></p:par>")]
    [DataRow("behavior without an effect", "<p:set><p:cBhvr><p:cTn id=\"44\" dur=\"1\"/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl></p:cBhvr></p:set>")]
    public void AnotherStructure_StaysAsItIs(string name, string node)
    {
        using Presentation presentation = Create(Click(3, Group(4, "0", node.Replace("EFFECT", Effect(5), StringComparison.Ordinal))));
        SlideTiming timing = presentation.Slides[0].Timing!;
        long version = presentation.Version;

        Assert.IsFalse(timing.Normalize(), name);
        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(timing.IsCanonical);
    }

    // The groups would have to start in another order than they have, which PowerPoint does not write.
    [TestMethod]
    public void GroupsOutOfOrder_StayAsTheyAre()
    {
        using Presentation presentation = Create(Click(3, Group(4, "0", Group(44, "500", Effect(5)), Group(45, "100", Effect(10, "withEffect")))));
        Assert.IsFalse(presentation.Slides[0].Timing!.Normalize());
    }

    [TestMethod]
    public void ACanonicalTiming_StaysAsItIs_AndAfterwardsEditsWork()
    {
        using Presentation presentation = Create(s_canonical);
        long version = presentation.Version;
        Assert.IsTrue(presentation.Slides[0].Timing!.Normalize());
        Assert.AreEqual(version, presentation.Version);

        using Presentation other = Create(Click(3, Group(4, "0", Group(44, "0", Effect(5)))));
        SlideTiming timing = other.Slides[0].Timing!;
        Assert.IsTrue(timing.Normalize());
        timing.MainSequence.Effects[0].Trigger = EffectTrigger.WithPrevious;
        Assert.AreEqual(EffectTrigger.WithPrevious, timing.MainSequence.Effects.Single().Trigger);
    }

    private static void AssertNormalized(string source, string expected)
    {
        using Presentation presentation = Create(source);
        using Presentation wanted = Create(expected);
        SlideTiming timing = presentation.Slides[0].Timing!;

        Assert.IsTrue(timing.Normalize());
        Assert.IsTrue(timing.IsCanonical);
        Assert.AreEqual(string.Empty, EditDeck.Difference(wanted.Slides[0].Timing, timing));
        long version = presentation.Version;
        Assert.IsTrue(timing.Normalize());
        Assert.AreEqual(version, presentation.Version, "A second time changes nothing.");
    }

    private static Presentation Create(string content)
    {
        return TargetDeck.Create(TimingFixtures.Timing(TimingFixtures.MainSequence(content)));
    }

    private static string Click(int id, params string[] groups)
    {
        return TimingFixtures.Level(id, "indefinite", string.Concat(groups));
    }

    private static string Group(int id, string delay, params string[] effects)
    {
        return TimingFixtures.Level(id, delay, string.Concat(effects));
    }

    private static string Effect(int id, string type = "clickEffect")
    {
        return TimingFixtures.Effect(id, type);
    }

    private static string Behaviors(string effect, string first, string second)
    {
        string behaviors = string.Concat(new (string Attributes, int Id)[] { (first, 6), (second, 7) }.Select(static item => string.Create(
            CultureInfo.InvariantCulture,
            $"<p:animRot by=\"60000\"><p:cBhvr><p:cTn id=\"{item.Id}\" dur=\"500\"{item.Attributes}/><p:tgtEl><p:spTgt spid=\"2\"/></p:tgtEl><p:attrNameLst><p:attrName>r</p:attrName></p:attrNameLst></p:cBhvr></p:animRot>")));
        return TimingFixtures.Par("id=\"5\" presetID=\"0\" presetClass=\"emph\" fill=\"hold\" nodeType=\"clickEffect\"" + effect, "<p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>" + behaviors + "</p:childTnLst>");
    }
}
