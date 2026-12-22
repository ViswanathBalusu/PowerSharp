// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

[TestClass]
[Requirement("FR-SMA-183")]
public sealed class CustomPlacementTests
{
    public static IEnumerable<object[]> Placements => ObservedCases.Names("units/placement");

    // Scales, fixed sizes, offsets, angles, mirrored shapes and moves along a circle, in every kind of container.
    [TestMethod]
    [DynamicData(nameof(Placements))]
    public void CustomPlacement_MovesTheShapesAsInPowerPoint(string name)
    {
        ObservedCases.Check("units/placement", name);
    }
}
