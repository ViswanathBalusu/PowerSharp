// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>The entries of the build list (T20.06.06).</summary>
[TestClass]
[Requirement("FR-ANI-120")]
[Requirement("FR-ANI-121")]
[Requirement("FR-ANI-122")]
[Requirement("FR-ANI-123")]
[Requirement("FR-ANI-124")]
public sealed class BuildListTests
{
    [TestMethod]
    public void AnEntry_IsFoundByShapeAndGroup()
    {
        using Presentation presentation = AnimationDeck.Create();
        BuildList builds = presentation.Slides[0].GetOrCreateTiming().Builds;
        var first = new ParagraphBuild(2);
        var second = new ParagraphBuild(2, 1);
        var chart = new GraphicBuild(3);
        builds.Add(first);
        builds.Add(second);
        builds.Add(chart);

        Assert.AreSame(first, builds.Find(2, 0));
        Assert.AreSame(second, builds.Find(2, 1));
        Assert.AreSame(chart, builds.Find(3, 0));
        Assert.IsNull(builds.Find(3, 1));
        _ = builds.Remove(first);
        Assert.IsNull(builds.Find(2, 0));
    }

    [TestMethod]
    public void AParagraphBuild_CountsEveryChangeOnce()
    {
        using Presentation presentation = AnimationDeck.Create();
        BuildList builds = presentation.Slides[0].GetOrCreateTiming().Builds;
        var build = new ParagraphBuild(2);
        builds.Add(build);
        long version = presentation.Version;

        build.Build = ParagraphBuildKind.Paragraph;
        build.Build = ParagraphBuildKind.Paragraph;
        build.Level = 2;
        build.AnimateBackground = true;
        build.AutoUpdateBackground = false;
        build.Reverse = true;
        build.AutoAdvance = TimeValue.FromMilliseconds(100);
        build.UiExpand = true;
        build.Templates.Add(new ParagraphBuildTemplate(new ParallelTimeNode(), 1));

        Assert.AreEqual(version + 8, presentation.Version);
        Assert.AreEqual((ParagraphBuildKind.Paragraph, 2u, true, false, true, 100u, true), (build.Build, build.Level, build.AnimateBackground, build.AutoUpdateBackground, build.Reverse, build.AutoAdvance!.Value.Milliseconds, build.UiExpand));
        Assert.AreEqual(1u, build.Templates.Single().Level);
    }

    [TestMethod]
    public void AGraphicBuild_IsOneThingAtATime()
    {
        var build = new GraphicBuild(3);
        Assert.AreEqual(GraphicBuildMode.AsOne, build.Mode);

        build.Chart = new ChartBuildProperties(ChartBuildKind.Category, true);
        Assert.AreEqual((GraphicBuildMode.Sub, new ChartBuildProperties(ChartBuildKind.Category, true)), (build.Mode, build.Chart));
        build.Diagram = new DiagramBuildProperties(DiagramBuildKind.LevelOne);
        Assert.AreEqual((GraphicBuildMode.Sub, null), (build.Mode, build.Chart));
        build.Diagram = null;
        Assert.AreEqual(GraphicBuildMode.AsOne, build.Mode);
    }

    [TestMethod]
    public void TheOlderBuilds_KeepTheirValues()
    {
        var chart = new OleChartBuild(4, 2) { Build = OleChartBuildKind.SeriesElement, AnimateBackground = false };
        var diagram = new LegacyDiagramBuild(5) { Build = LegacyDiagramBuildKind.OutByRing };

        Assert.AreEqual((4u, 2u, OleChartBuildKind.SeriesElement, false), (chart.ShapeId, chart.GroupId, chart.Build, chart.AnimateBackground));
        Assert.AreEqual((5u, 0u, LegacyDiagramBuildKind.OutByRing), (diagram.ShapeId, diagram.GroupId, diagram.Build));
    }
}
