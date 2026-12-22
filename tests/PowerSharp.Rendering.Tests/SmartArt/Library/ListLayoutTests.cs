// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>Basic Block List and Vertical Bullet List (T18.12.01).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
public sealed class ListLayoutTests
{
    public static IEnumerable<object[]> BasicBlockListCases => LayoutOracle.Cases("list", nameof(SmartArtLayout.BasicBlockList));

    [TestMethod]
    [DynamicData(nameof(BasicBlockListCases))]
    public void BasicBlockList_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("list", SmartArtLayout.BasicBlockList, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicBlockListCases))]
    public void BasicBlockList_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("list", SmartArtLayout.BasicBlockList, name);
    }

    public static IEnumerable<object[]> VerticalBulletListCases => LayoutOracle.Cases("list", nameof(SmartArtLayout.VerticalBulletList));

    [TestMethod]
    [DynamicData(nameof(VerticalBulletListCases))]
    public void VerticalBulletList_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("list", SmartArtLayout.VerticalBulletList, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(VerticalBulletListCases))]
    public void VerticalBulletList_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("list", SmartArtLayout.VerticalBulletList, name);
    }
}
