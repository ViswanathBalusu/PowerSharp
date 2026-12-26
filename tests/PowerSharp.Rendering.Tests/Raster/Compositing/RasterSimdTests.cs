// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.Intrinsics;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Compositing;

/// <summary>
/// The selection of the compositing kernels (T25.01.06, FR-RAS-046, RR-RAS-012, TR-RAS-011): the forced width of a backend instance, its
/// default from the <c>PowerSharp.Rendering.Raster.ForceSimdWidth</c> AppContext value, the widest kernels of the hardware (T25.17.01) and the
/// validation of the option.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-046")]
[Requirement("RR-RAS-012")]
public sealed class RasterSimdTests
{
    [TestMethod]
    public void Select_WithoutAForcedWidth_FollowsTheHardware()
    {
        var simd = RasterSimd.Select(null);

        SimdKernelSet widest = Vector512.IsHardwareAccelerated ? SimdKernelSet.Vector512
            : Vector256.IsHardwareAccelerated ? SimdKernelSet.Vector256
            : Vector128.IsHardwareAccelerated ? SimdKernelSet.Vector128
            : SimdKernelSet.Scalar;
        Assert.AreEqual(widest, simd.Kernels);
        Assert.AreEqual(-1, simd.RequestedWidth);
        Assert.AreEqual(simd, RasterSimd.Automatic);
    }

    [TestMethod]
    [DataRow(0, 0, 0)]
    [DataRow(128, 1, 128)]
    [DataRow(256, 2, 256)]
    [DataRow(512, 3, 512)]
    public void Select_HonoursAForcedWidth_WhateverTheHardware(int forced, int kernels, int width)
    {
        var simd = RasterSimd.Select(forced);

        // Kernel set 0 is scalar, 1 is Vector128, 2 is Vector256 and 3 is Vector512.
        Assert.AreEqual((SimdKernelSet)kernels, simd.Kernels);
        Assert.AreEqual(width, simd.Width);
        Assert.AreEqual(forced, simd.RequestedWidth);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(1)]
    [DataRow(64)]
    [DataRow(129)]
    [DataRow(1024)]
    public void Select_RefusesAnyOtherWidth(int width)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RasterSimd.Select(width));
        Assert.IsFalse(RasterSimd.IsValidForcedWidth(width));
    }

    [TestMethod]
    public void Equality_ComparesTheKernelsAndTheForcedWidth()
    {
        Assert.AreEqual(RasterSimd.Select(128), RasterSimd.Select(128));
        Assert.IsTrue(RasterSimd.Select(128) == RasterSimd.Select(128));
        Assert.IsTrue(RasterSimd.Select(128) != RasterSimd.Select(256));
        Assert.IsTrue(RasterSimd.Select(0) != RasterSimd.Select(128));
        Assert.AreEqual(RasterSimd.Select(512).GetHashCode(), RasterSimd.Select(512).GetHashCode());
        Assert.IsFalse(RasterSimd.Select(0).Equals((object)"scalar"));
    }

    // The switch is process-wide state, so the test runs alone and restores it. RasterBackendOptions.Default is created once, so the test\n    // makes fresh options, which read the switch each time.
    [TestMethod]
    [DoNotParallelize]
    public void TheAppContextSwitch_GivesTheDefaultOfTheForcedWidth()
    {
        object? original = AppContext.GetData(RasterSimd.ForceWidthSwitch);
        try
        {
            AppContext.SetData(RasterSimd.ForceWidthSwitch, null);
            Assert.IsNull(RasterSimd.ReadForcedWidthSwitch());
            Assert.IsNull(new RasterBackendOptions().ForcedSimdWidth);

            AppContext.SetData(RasterSimd.ForceWidthSwitch, "0");
            Assert.AreEqual(0, RasterSimd.ReadForcedWidthSwitch());
            Assert.AreEqual(SimdKernelSet.Scalar, new ManagedRasterBackend(new RasterBackendOptions()).Simd.Kernels);

            AppContext.SetData(RasterSimd.ForceWidthSwitch, "128");
            Assert.AreEqual(128, RasterSimd.ReadForcedWidthSwitch());
            Assert.AreEqual(128, new RasterBackendOptions().ForcedSimdWidth);
            Assert.AreEqual(SimdKernelSet.Vector128, new ManagedRasterBackend(new RasterBackendOptions()).Simd.Kernels);

            AppContext.SetData(RasterSimd.ForceWidthSwitch, 512);
            Assert.AreEqual(512, RasterSimd.ReadForcedWidthSwitch());

            // A value that is not a valid width counts as not set; an explicit option wins over the switch.
            foreach (object bad in new object[] { "64", "abc", "-128", "", " 128", 7, 1.5 })
            {
                AppContext.SetData(RasterSimd.ForceWidthSwitch, bad);
                Assert.IsNull(RasterSimd.ReadForcedWidthSwitch(), $"value {bad}");
            }

            AppContext.SetData(RasterSimd.ForceWidthSwitch, "128");
            Assert.AreEqual(0, new RasterBackendOptions { ForcedSimdWidth = 0 }.ForcedSimdWidth);
            Assert.AreEqual(SimdKernelSet.Scalar, new ManagedRasterBackend(new RasterBackendOptions { ForcedSimdWidth = 0 }).Simd.Kernels);
            Assert.IsNull(new RasterBackendOptions { ForcedSimdWidth = null }.ForcedSimdWidth);
        }
        finally
        {
            AppContext.SetData(RasterSimd.ForceWidthSwitch, original);
        }
    }

    [TestMethod]
    public void TheBackend_ChoosesItsKernelsFromTheForcedWidthOption()
    {
        Assert.AreEqual(SimdKernelSet.Scalar, new ManagedRasterBackend(new RasterBackendOptions { ForcedSimdWidth = 0 }).Simd.Kernels);
        Assert.AreEqual(SimdKernelSet.Vector128, new ManagedRasterBackend(new RasterBackendOptions { ForcedSimdWidth = 128 }).Simd.Kernels);
        Assert.AreEqual(SimdKernelSet.Vector256, new ManagedRasterBackend(new RasterBackendOptions { ForcedSimdWidth = 256 }).Simd.Kernels);
        Assert.AreEqual(SimdKernelSet.Vector512, new ManagedRasterBackend(new RasterBackendOptions { ForcedSimdWidth = 512 }).Simd.Kernels);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(64)]
    [DataRow(1024)]
    public void Validate_RefusesAForcedWidthThatIsNotZero128256Or512(int width)
    {
        var options = new RasterBackendOptions { ForcedSimdWidth = width };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(options.Validate);

        Assert.AreEqual("ForcedSimdWidth", exception.ParamName);
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ManagedRasterBackend(options));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(128)]
    [DataRow(256)]
    [DataRow(512)]
    public void Validate_AcceptsEveryWidthThatCanBeForced(int width)
    {
        new RasterBackendOptions { ForcedSimdWidth = width }.Validate();
    }
}
