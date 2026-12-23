// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The namespaces that a block with an extended chart requires (T16.14.01). The expected ones are those of [MS-ODRAWXML]; there is no file of PowerPoint to compare with yet.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-011")]
[Requirement("SR-CHM-012")]
public sealed class ChartExRequiresTests
{
    private const string Root = "http://schemas.microsoft.com/office/drawing/";

    [TestMethod]
    [DataRow("treemap", ExtendedChartLayout.Treemap, "cx1", Root + "2015/9/8/chartex")]
    [DataRow("sunburst", ExtendedChartLayout.Sunburst, "cx1", Root + "2015/9/8/chartex")]
    [DataRow("clusteredColumn", ExtendedChartLayout.Histogram, "cx1", Root + "2015/9/8/chartex")]
    [DataRow("boxWhisker", ExtendedChartLayout.BoxWhisker, "cx1", Root + "2015/9/8/chartex")]
    [DataRow("waterfall", ExtendedChartLayout.Waterfall, "cx1", Root + "2015/9/8/chartex")]
    [DataRow("funnel", ExtendedChartLayout.Funnel, "cx2", Root + "2015/10/21/chartex")]
    [DataRow("regionMap", ExtendedChartLayout.RegionMap, "cx4", Root + "2016/5/10/chartex")]
    public void ANewBlock_RequiresTheNamespaceOfItsLayout(string token, ExtendedChartLayout layout, string prefix, string namespaceUri)
    {
        Assert.AreEqual((prefix, namespaceUri), ChartExNamespaces.GetRequired(layout));

        using Presentation presentation = ChartDeck.Extended(token, shapes: ChartDeck.ExtendedFrame()).Load();
        presentation.Slides[0].Name = "edited";
        XElement choice = ChartDeck.Slide(ChartDeck.Save(presentation)).Descendants(XName.Get("Choice", ChartDeck.Mc)).Single();
        Assert.AreEqual(prefix, choice.Attribute("Requires")!.Value);
        Assert.AreEqual(namespaceUri, choice.GetNamespaceOfPrefix(prefix)!.NamespaceName);
    }
}
