// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt.Library;

/// <summary>Basic Process and Basic Chevron Process (T18.12.04).</summary>
[TestClass]
[Requirement("FR-SMA-094")]
public sealed class ProcessLayoutTests
{
    public static IEnumerable<object[]> BasicProcessCases => LayoutOracle.Cases("process", nameof(SmartArtLayout.BasicProcess));

    [TestMethod]
    [DynamicData(nameof(BasicProcessCases))]
    public void BasicProcess_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("process", SmartArtLayout.BasicProcess, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicProcessCases))]
    public void BasicProcess_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("process", SmartArtLayout.BasicProcess, name);
    }

    public static IEnumerable<object[]> BasicChevronProcessCases => LayoutOracle.Cases("process", nameof(SmartArtLayout.BasicChevronProcess));

    [TestMethod]
    [DynamicData(nameof(BasicChevronProcessCases))]
    public void BasicChevronProcess_HasTheShapesOfPowerPoint(string name)
    {
        LayoutOracle.Check("process", SmartArtLayout.BasicChevronProcess, name);
    }

    [TestMethod]
    [Requirement("TR-SMA-005")]
    [DynamicData(nameof(BasicChevronProcessCases))]
    public void BasicChevronProcess_HasThePlacesOfPowerPoint(string name)
    {
        LayoutOracle.AssertPositions("process", SmartArtLayout.BasicChevronProcess, name);
    }
}
