// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Backends;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Backends;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-075")]
public sealed class PlannerOptionsTests
{
    [TestMethod]
    public void Default_UsesThe300DpiIslandResolution()
    {
        Assert.IsNull(PlannerOptions.Default.IslandDpi);
        Assert.AreEqual(300f, PlannerOptions.DefaultIslandDpi);
        Assert.AreEqual(300f, PlannerOptions.Default.EffectiveIslandDpi);
    }

    [TestMethod]
    public void IslandDpi_OverridesTheDefault()
    {
        var options = new PlannerOptions { IslandDpi = 150f };

        Assert.AreEqual(150f, options.IslandDpi);
        Assert.AreEqual(150f, options.EffectiveIslandDpi);
        Assert.AreEqual(options, new PlannerOptions { IslandDpi = 150f });
        Assert.AreNotEqual(options, PlannerOptions.Default);
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(-72f)]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    public void IslandDpi_RejectsAValueThatIsNotAFinitePositiveNumber(float dpi)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PlannerOptions { IslandDpi = dpi });
    }
}
