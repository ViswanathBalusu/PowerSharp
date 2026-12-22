// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ContextOptionsTests
{
    [TestMethod]
    [Requirement("FR-NAT-072")]
    public void Create_CustomLimits_ReachTheirFields()
    {
        ResourceLimits limits = ResourceLimits.Server with
        {
            MaxRenderPixels = 1,
            MaxRasterLayerDepth = 2,
            MaxRasterLayerPixels = 3,
            MaxRasterIslandPixels = 4,
            MemoryBudgetBytes = 5,
            MaxDisplayListCommands = 6,
            MaxDisplayListPathPoints = 7,
            MaxDisplayListResourcesPerKind = 8,
            MaxSubListDepth = 9,
        };

        PsContextOptions options = ContextOptions.Create(limits, new NativeBackendOptions(MaxThreads: 10), 11.5f);

        Assert.AreEqual(1UL, options.MaxPixels);
        Assert.AreEqual(2U, options.MaxLayerDepth);
        Assert.AreEqual(3UL, options.MaxLayerPixels);
        Assert.AreEqual(4UL, options.MaxIslandPixels);
        Assert.AreEqual(5UL, options.MemoryBudgetBytes);
        Assert.AreEqual(6U, options.MaxDisplayListCommands);
        Assert.AreEqual(7U, options.MaxDisplayListPathPoints);
        Assert.AreEqual(8U, options.MaxDisplayListResourcesPerKind);
        Assert.AreEqual(9U, options.MaxSubListDepth);
        Assert.AreEqual(10U, options.MaxThreads);
        Assert.AreEqual(11.5f, options.MaxEffectRadiusPx);
    }

    [TestMethod]
    [Requirement("FR-NAT-072")]
    public void Create_ZeroHugeAndOverriddenValues_StayWithinTheFields()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxDisplayListCommands = 0, MaxDisplayListPathPoints = long.MaxValue };

        PsContextOptions options = ContextOptions.Create(limits, new NativeBackendOptions(MemoryBudgetBytes: 12), 0);

        Assert.AreEqual(1U, options.MaxDisplayListCommands);
        Assert.AreEqual(uint.MaxValue, options.MaxDisplayListPathPoints);
        Assert.AreEqual(12UL, options.MemoryBudgetBytes);
        Assert.IsTrue(options.MaxThreads is >= 1 and <= 4);
    }
}
