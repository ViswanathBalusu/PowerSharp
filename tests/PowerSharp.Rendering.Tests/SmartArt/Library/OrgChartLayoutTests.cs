// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>Organization Chart with its branch styles and assistants (T18.13.03).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
public sealed class OrgChartLayoutTests
{
    public static IEnumerable<object[]> OrganizationChartCases => LayoutOracle.Cases("orgchart", nameof(SmartArtLayout.OrganizationChart));

    [TestMethod]
    [DynamicData(nameof(OrganizationChartCases))]
    public void OrganizationChart_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("orgchart", SmartArtLayout.OrganizationChart, name);
        LayoutOracle.AssertPositions("orgchart", SmartArtLayout.OrganizationChart, name);
    }
}
