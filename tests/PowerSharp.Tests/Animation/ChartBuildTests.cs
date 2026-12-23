// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class ChartBuildTests
{
    private static readonly EffectPresetKey s_appear = EffectPresets.Resolve(EffectType.Appear);

    // The markup was written by hand after the standard; PowerPoint read it and wrote it back so (corpus/animation/timing/README.md).
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-145")]
    [Requirement("SR-ANI-211")]
    [DataRow(0, ChartBuildKind.Series)]
    [DataRow(1, ChartBuildKind.Category)]
    [DataRow(2, ChartBuildKind.SeriesElement)]
    [DataRow(3, ChartBuildKind.CategoryElement)]
    public void AChartInParts_IsWhatPowerPointReads(int number, ChartBuildKind kind)
    {
        using Presentation presentation = BuildDeck.Load("team-authored/animations-chart-builds");
        Slide slide = presentation.Slides[number];
        XElement expected = EditDeck.Write(slide.Timing)!;
        ChartFrame chart = slide.Shapes.Descendants().OfType<ChartFrame>().Single();
        MainSequence sequence = slide.Timing!.MainSequence;
        EffectPresetKey preset = sequence.Effects[0].Preset;
        TimeSpan?[] durations = [.. sequence.Effects.Select(static effect => effect.Timing.Duration)];
        bool hasBackground = ((ChartElementSubTarget)((ShapeTarget)sequence.Effects[0].Target!).Sub!).Step == ChartBuildStep.GridLegend;
        sequence.Clear();

        IReadOnlyList<AnimationEffect> effects = sequence.AddEffects(chart, kind, preset, EffectTrigger.OnClick, animateBackground: hasBackground);

        // The one who wrote the deck gave the first effect another time.
        Assert.HasCount(durations.Length, effects);
        for (int i = 0; i < durations.Length; i++)
        {
            effects[i].Timing.Duration = durations[i];
        }

        Assert.AreEqual(string.Empty, EditDeck.Difference(expected, slide.Timing));
        Assert.IsTrue(effects.All(effect => ((ShapeTarget)effect.Target!).Resolve(slide).Status == TargetResolutionStatus.Resolved));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-145")]
    public void PartsOfOneKind_ShareABuild()
    {
        using Presentation presentation = BuildDeck.Load("team-authored/animations-chart-builds");
        Slide slide = presentation.Slides[0];
        ChartFrame chart = slide.Shapes.Descendants().OfType<ChartFrame>().Single();
        MainSequence sequence = slide.Timing!.MainSequence;
        sequence.Clear();

        AnimationEffect first = sequence.AddEffect(chart, ChartBuildGrouping.Series, 0, s_appear, EffectTrigger.OnClick);
        AnimationEffect second = sequence.AddEffect(chart, ChartBuildGrouping.Series, 1, s_appear, EffectTrigger.OnClick);
        AnimationEffect again = sequence.AddEffect(chart, ChartBuildGrouping.Series, 1, s_appear, EffectTrigger.OnClick);
        AnimationEffect category = sequence.AddEffect(chart, ChartBuildGrouping.Category, 1, s_appear, EffectTrigger.WithPrevious);
        AnimationEffect point = sequence.AddEffect(chart, ChartElementGrouping.PointInCategory, 1, 0, s_appear, EffectTrigger.OnClick);

        Assert.AreEqual(first.Node.Timing.GroupId, second.Node.Timing.GroupId);
        Assert.HasCount(4, slide.Timing.Builds);
        Assert.AreEqual(4, new[] { first, again, category, point }.Select(static effect => effect.Node.Timing.GroupId).Distinct().Count());
        Assert.AreEqual((ChartBuildKind.Series, (bool?)false), (((GraphicBuild)slide.Timing.Builds[0]).Chart!.Build, ((GraphicBuild)slide.Timing.Builds[0]).Chart!.AnimateBackground));
        var target = (ChartElementSubTarget)((ShapeTarget)point.Target!).Sub!;
        Assert.AreEqual((chart.Chart.Series[1].Index, 0, ChartBuildStep.PointInCategory), (target.SeriesIndex, target.CategoryIndex, target.Step));

        sequence.Clear();
        AnimationEffect whole = sequence.AddEffects(chart, ChartBuildKind.AllAtOnce, s_appear, EffectTrigger.OnClick).Single();
        Assert.IsNull(((ShapeTarget)whole.Target!).Sub);
        Assert.HasCount(chart.Chart.Series.Count, sequence.AddEffects(chart, ChartBuildKind.Series, s_appear, EffectTrigger.OnClick, animateBackground: false));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void PartsThatTheChartDoesNotHave_AreRefused()
    {
        using Presentation presentation = BuildDeck.Load("team-authored/animations-chart-builds");
        Slide slide = presentation.Slides[0];
        ChartFrame chart = slide.Shapes.Descendants().OfType<ChartFrame>().Single();
        MainSequence sequence = slide.Timing!.MainSequence;
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sequence.AddEffect(chart, ChartBuildGrouping.Series, chart.Chart.Series.Count, s_appear, EffectTrigger.OnClick));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sequence.AddEffect(chart, ChartBuildGrouping.Category, -1, s_appear, EffectTrigger.OnClick));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sequence.AddEffect(chart, ChartElementGrouping.PointInSeries, 0, 1000, s_appear, EffectTrigger.OnClick));
        Assert.AreEqual(version, presentation.Version);
    }
}
