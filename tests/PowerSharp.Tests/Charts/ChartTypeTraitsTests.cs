// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Charts;

/// <summary>What the chart types have and allow (T16.18.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-380")]
[Requirement("FR-CHM-381")]
[Requirement("FR-CHM-382")]
public sealed class ChartTypeTraitsTests
{
    // Written from the table of spec 16 section 6.4: family, group, then 3 for 3D, s stacked, p percent, h horizontal, a axes.
    [TestMethod]
    [DataRow("ClusteredColumn", ChartFamily.Column, ChartGroupKind.Bar, "a")]
    [DataRow("StackedColumn", ChartFamily.Column, ChartGroupKind.Bar, "sa")]
    [DataRow("PercentStackedColumn", ChartFamily.Column, ChartGroupKind.Bar, "spa")]
    [DataRow("ClusteredColumn3D Column3D ClusteredCylinder Cylinder3D ClusteredCone Cone3D ClusteredPyramid Pyramid3D", ChartFamily.Column, ChartGroupKind.Bar3D, "3a")]
    [DataRow("StackedColumn3D StackedCylinder StackedCone StackedPyramid", ChartFamily.Column, ChartGroupKind.Bar3D, "3sa")]
    [DataRow("PercentStackedColumn3D PercentStackedCylinder PercentStackedCone PercentStackedPyramid", ChartFamily.Column, ChartGroupKind.Bar3D, "3spa")]
    [DataRow("ClusteredBar", ChartFamily.Bar, ChartGroupKind.Bar, "ha")]
    [DataRow("StackedBar", ChartFamily.Bar, ChartGroupKind.Bar, "sha")]
    [DataRow("PercentStackedBar", ChartFamily.Bar, ChartGroupKind.Bar, "spha")]
    [DataRow("ClusteredBar3D ClusteredHorizontalCylinder ClusteredHorizontalCone ClusteredHorizontalPyramid", ChartFamily.Bar, ChartGroupKind.Bar3D, "3ha")]
    [DataRow("StackedBar3D StackedHorizontalCylinder StackedHorizontalCone StackedHorizontalPyramid", ChartFamily.Bar, ChartGroupKind.Bar3D, "3sha")]
    [DataRow("PercentStackedBar3D PercentStackedHorizontalCylinder PercentStackedHorizontalCone PercentStackedHorizontalPyramid", ChartFamily.Bar, ChartGroupKind.Bar3D, "3spha")]
    [DataRow("Line LineWithMarkers", ChartFamily.Line, ChartGroupKind.Line, "a")]
    [DataRow("StackedLine StackedLineWithMarkers", ChartFamily.Line, ChartGroupKind.Line, "sa")]
    [DataRow("PercentStackedLine PercentStackedLineWithMarkers", ChartFamily.Line, ChartGroupKind.Line, "spa")]
    [DataRow("Line3D", ChartFamily.Line, ChartGroupKind.Line3D, "3a")]
    [DataRow("Pie ExplodedPie", ChartFamily.Pie, ChartGroupKind.Pie, "")]
    [DataRow("Pie3D ExplodedPie3D", ChartFamily.Pie, ChartGroupKind.Pie3D, "3")]
    [DataRow("PieOfPie BarOfPie", ChartFamily.Pie, ChartGroupKind.OfPie, "")]
    [DataRow("Doughnut ExplodedDoughnut", ChartFamily.Doughnut, ChartGroupKind.Doughnut, "")]
    [DataRow("Area", ChartFamily.Area, ChartGroupKind.Area, "a")]
    [DataRow("StackedArea", ChartFamily.Area, ChartGroupKind.Area, "sa")]
    [DataRow("PercentStackedArea", ChartFamily.Area, ChartGroupKind.Area, "spa")]
    [DataRow("Area3D", ChartFamily.Area, ChartGroupKind.Area3D, "3a")]
    [DataRow("StackedArea3D", ChartFamily.Area, ChartGroupKind.Area3D, "3sa")]
    [DataRow("PercentStackedArea3D", ChartFamily.Area, ChartGroupKind.Area3D, "3spa")]
    [DataRow("ScatterWithMarkers ScatterWithStraightLinesAndMarkers ScatterWithStraightLines ScatterWithSmoothLinesAndMarkers ScatterWithSmoothLines", ChartFamily.Scatter, ChartGroupKind.Scatter, "a")]
    [DataRow("HighLowClose OpenHighLowClose VolumeHighLowClose VolumeOpenHighLowClose", ChartFamily.Stock, ChartGroupKind.Stock, "a")]
    [DataRow("Surface3D WireframeSurface3D", ChartFamily.Surface, ChartGroupKind.Surface3D, "3a")]
    [DataRow("Contour WireframeContour", ChartFamily.Surface, ChartGroupKind.Surface, "a")]
    [DataRow("Bubble BubbleWith3D", ChartFamily.Bubble, ChartGroupKind.Bubble, "a")]
    [DataRow("Radar RadarWithMarkers FilledRadar", ChartFamily.Radar, ChartGroupKind.Radar, "a")]
    [DataRow("Treemap", ChartFamily.Treemap, ChartGroupKind.Extended, "")]
    [DataRow("Sunburst", ChartFamily.Sunburst, ChartGroupKind.Extended, "")]
    [DataRow("Histogram", ChartFamily.Histogram, ChartGroupKind.Extended, "a")]
    [DataRow("Pareto", ChartFamily.Pareto, ChartGroupKind.Extended, "a")]
    [DataRow("BoxAndWhisker", ChartFamily.BoxWhisker, ChartGroupKind.Extended, "a")]
    [DataRow("Waterfall", ChartFamily.Waterfall, ChartGroupKind.Extended, "a")]
    [DataRow("Funnel", ChartFamily.Funnel, ChartGroupKind.Extended, "ha")]
    [DataRow("RegionMap", ChartFamily.RegionMap, ChartGroupKind.Extended, "")]
    public void Traits_AreThoseOfTheTable(string types, ChartFamily family, ChartGroupKind kind, string flags)
    {
        foreach (ChartType type in types.Split(' ').Select(Enum.Parse<ChartType>))
        {
            ChartTypeTraits traits = ChartTypes.GetTraits(type);
            string actual = (traits.Is3D ? "3" : "") + (traits.IsStacked ? "s" : "") + (traits.IsPercentStacked ? "p" : "") + (traits.IsHorizontal ? "h" : "") + (traits.HasAxes ? "a" : "");
            Assert.AreEqual((type, family, kind, flags), (traits.Type, traits.Family, traits.GroupKind, actual));
            Assert.AreEqual(kind == ChartGroupKind.Extended, traits.IsExtended);
            Assert.AreEqual(kind is ChartGroupKind.Scatter or ChartGroupKind.Bubble, traits.UsesXValues && traits.UsesYValues && !traits.UsesCategories);
            Assert.AreEqual(kind == ChartGroupKind.Bubble, traits.UsesBubbleSizes);
        }
    }

    [TestMethod]
    public void All_Has81PresetsAndTwoMore()
    {
        Assert.HasCount(83, ChartTypes.All);
        Assert.AreEqual(81, ChartTypes.All.Count(static type => ChartPresets.Find(type) is not null));
        Assert.AreEqual(ChartFamily.Combination, ChartTypes.GetTraits(ChartType.Combination).Family);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ChartTypes.GetTraits((ChartType)83));
    }

    [TestMethod]
    [DataRow(ChartType.HighLowClose, 3, 3)]
    [DataRow(ChartType.OpenHighLowClose, 4, 4)]
    [DataRow(ChartType.VolumeHighLowClose, 4, 4)]
    [DataRow(ChartType.VolumeOpenHighLowClose, 5, 5)]
    [DataRow(ChartType.Contour, 2, int.MaxValue)]
    [DataRow(ChartType.Pie, 1, 1)]
    [DataRow(ChartType.Doughnut, 1, int.MaxValue)]
    [DataRow(ChartType.Treemap, 1, 1)]
    public void SeriesLimits(ChartType type, int minimum, int maximum)
    {
        Assert.AreEqual((minimum, maximum), (ChartTypes.GetTraits(type).MinSeries, ChartTypes.GetTraits(type).MaxSeries));
    }

    [TestMethod]
    public void Features_AreThoseThatTheModelChecks()
    {
        foreach (ChartTypeTraits traits in ChartTypes.All.Where(static type => type < ChartType.Combination).Select(ChartTypes.GetTraits))
        {
            ChartSeriesFeatures features = ChartKindCapabilities.GetFeatures(traits.GroupKind, traits.IsStacked);
            Assert.AreEqual(
                (features.HasFlag(ChartSeriesFeatures.Trendlines), features.HasFlag(ChartSeriesFeatures.Marker), features.HasFlag(ChartSeriesFeatures.DataTable), features.HasFlag(ChartSeriesFeatures.SecondaryAxis)),
                (traits.SupportsTrendlines, traits.SupportsMarkers, traits.SupportsDataTable, traits.SupportsSecondaryAxis),
                traits.Type.ToString());
            CollectionAssert.AreEqual(ChartKindCapabilities.GetLabelPositions(traits.GroupKind, traits.IsStacked).ToArray(), traits.AllowedLabelPositions.ToArray());
            Assert.AreEqual(traits.AllowedLabelPositions.Count > 0, traits.SupportsDataLabelPositions);
        }

        // Spec 16 section 6.4, matching rule 4.
        CollectionAssert.AreEquivalent(
            new[] { DataLabelPosition.Center, DataLabelPosition.InsideEnd, DataLabelPosition.InsideBase }, ChartTypes.GetTraits(ChartType.StackedBar).AllowedLabelPositions.ToArray());
    }

    [TestMethod]
    public void GetTraits_AllocatesNothing()
    {
        _ = ChartTypes.GetTraits(ChartType.Line);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int round = 0; round < 1000; round++)
        {
            _ = ChartTypes.GetTraits((ChartType)(round % 83));
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
