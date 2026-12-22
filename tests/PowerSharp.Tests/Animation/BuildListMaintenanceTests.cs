// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>The build list in step with the effects (T20.06.07).</summary>
[TestClass]
[Requirement("FR-ANI-125")]
[Requirement("FR-ANI-126")]
public sealed class BuildListMaintenanceTests
{
    [TestMethod]
    public void AnEntry_IsUsedAgain_OrGoesInItsPlace()
    {
        using Presentation presentation = TargetDeck.Create();
        SlideTiming timing = presentation.Slides[0].GetOrCreateTiming();
        BuildEntry last = BuildListMaintenance.GetOrAdd(timing, 7, 0, static (shape, group) => new ParagraphBuild(shape, group));
        _ = BuildListMaintenance.GetOrAdd(timing, 2, 1, static (shape, group) => new ParagraphBuild(shape, group));
        _ = BuildListMaintenance.GetOrAdd(timing, 2, 0, static (shape, group) => new ParagraphBuild(shape, group));
        _ = BuildListMaintenance.GetOrAdd(timing, 4, 0, static (shape, group) => new GraphicBuild(shape, group));

        CollectionAssert.AreEqual(new[] { (2u, 0u), (2u, 1u), (4u, 0u), (7u, 0u) }, timing.Builds.Select(static build => (build.ShapeId, build.GroupId)).ToArray());
        Assert.AreSame(last, BuildListMaintenance.GetOrAdd(timing, 7, 0, static (_, _) => throw new InvalidOperationException()));
    }

    [TestMethod]
    public void AnEntry_StaysWhileAnEffectOfItsGroupDoes()
    {
        using Presentation presentation = WithGroups();
        SlideTiming timing = presentation.Slides[0].Timing!;

        Assert.IsFalse(BuildListMaintenance.RemoveUnused(timing, 2, 0));
        List<TimeNode> effects = EffectNodes.Of(timing);
        EffectNodes.Remove(timing, effects[0]);
        Assert.IsNotNull(timing.Builds.Find(2, 0), "Another effect has the group.");
        EffectNodes.Remove(timing, effects[1]);
        Assert.IsNull(timing.Builds.Find(2, 0));
        Assert.IsNotNull(timing.Builds.Find(2, 2));
        Assert.IsFalse(BuildListMaintenance.RemoveUnused(timing, 2, 0));
    }

    [TestMethod]
    public void ANewGroup_HasTheIdAfterTheHighest()
    {
        using Presentation presentation = WithGroups();
        SlideTiming timing = presentation.Slides[0].Timing!;

        Assert.AreEqual(3u, BuildListMaintenance.NextGroupId(timing, 2), "PowerPoint does not use a number again that an effect had: it numbers on from 2.");
        timing.Builds.Add(new ParagraphBuild(2, 7));
        Assert.AreEqual(8u, BuildListMaintenance.NextGroupId(timing, 2));
        timing.Builds.Add(new ParagraphBuild(2, uint.MaxValue));
        Assert.AreEqual(1u, BuildListMaintenance.NextGroupId(timing, 2), "After the highest number there is, a free one.");
        Assert.AreEqual(1u, BuildListMaintenance.NextGroupId(timing, 4), "An effect without an entry has the group 0.");
        Assert.AreEqual(0u, BuildListMaintenance.NextGroupId(timing, 6));
    }

    // Two effects of the shape 2 in the group 0, one in the group 2, and one of the shape 4.
    private static Presentation WithGroups()
    {
        string effects = TimingFixtures.Effect(10) + TimingFixtures.Effect(20, "withEffect") + TimingFixtures.Effect(30, "withEffect", more: " grpId=\"2\"") + TimingFixtures.Effect(40, "withEffect", 4);
        string main = TimingFixtures.MainSequence(TimingFixtures.Level(3, "indefinite", TimingFixtures.Level(4, "0", effects)));
        return TargetDeck.Create(TimingFixtures.Timing(main, "<p:bldLst><p:bldP spid=\"2\" grpId=\"0\"/><p:bldP spid=\"2\" grpId=\"2\"/></p:bldLst>"));
    }
}
