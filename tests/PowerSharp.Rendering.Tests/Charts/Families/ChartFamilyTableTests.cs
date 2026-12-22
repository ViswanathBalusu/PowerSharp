// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Families;

[TestClass]
public sealed class ChartFamilyTableTests
{
    [TestMethod]
    public void Find_EveryKind_HasARendererOfItsOwn()
    {
        ChartGroupKind[] kinds = [.. Enum.GetValues<ChartGroupKind>().Where(static kind => kind != ChartGroupKind.Extended)];

        // The renderer of each kind is named after it; contour is the flat view of a surface.
        string[] names = [.. kinds.Select(static kind => ChartFamilyTable.Find(kind)!.GetType().Name)];
        CollectionAssert.AreEqual(kinds.Select(static kind => (kind == ChartGroupKind.Surface ? "Contour" : kind.ToString()) + "FamilyRenderer").ToArray(), names);
        Assert.IsNull(ChartFamilyTable.Find(ChartGroupKind.Extended));
        Assert.IsNull(ChartFamilyTable.Find((ChartGroupKind)99));
    }

    [TestMethod]
    public void Find_EveryLayout_HasARendererOfItsOwn()
    {
        ExtendedChartLayout[] layouts = Enum.GetValues<ExtendedChartLayout>();
        string[] names = [.. layouts.Select(static layout => ChartFamilyTable.Find(layout)!.GetType().Name)];

        CollectionAssert.AreEqual(layouts.Select(static layout => layout + "FamilyRenderer").ToArray(), names);
        Assert.IsNull(ChartFamilyTable.Find((ExtendedChartLayout)99));
    }

    [TestMethod]
    [DataRow("clusteredColumn", ExtendedChartLayout.Histogram)]
    [DataRow("paretoLine", ExtendedChartLayout.Pareto)]
    [DataRow("boxWhisker", ExtendedChartLayout.BoxWhisker)]
    [DataRow("waterfall", ExtendedChartLayout.Waterfall)]
    [DataRow("funnel", ExtendedChartLayout.Funnel)]
    [DataRow("treemap", ExtendedChartLayout.Treemap)]
    [DataRow("sunburst", ExtendedChartLayout.Sunburst)]
    [DataRow("regionMap", ExtendedChartLayout.RegionMap)]
    public void Find_LayoutId_IsThatOfTheLayout(string id, ExtendedChartLayout layout)
    {
        Assert.IsNotNull(ChartFamilyTable.Find(id));
        Assert.AreSame(ChartFamilyTable.Find(layout), ChartFamilyTable.Find(id));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("Treemap")]
    [DataRow("gantt")]
    public void Find_UnknownLayoutId_IsNull(string id)
    {
        Assert.IsNull(ChartFamilyTable.Find(id));
    }
}
