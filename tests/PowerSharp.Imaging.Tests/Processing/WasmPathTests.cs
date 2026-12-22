// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Processing.Simd;
using PowerSharp.Smoke.Scenarios.Steps;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing;

/// <summary>
/// The kernels of the browser path (T14.12.05, NFR-IMG-015). There is no test host for browser-wasm: the smoke app of
/// <c>tests/PowerSharp.Smoke.Browser</c> runs the same recipe in a browser and compares its hash with the one that this test fixes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-IMG-015")]
public sealed class WasmPathTests
{
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void EveryLevel_GivesTheHashThatTheBrowserChecks(int level)
    {
        var forced = (SimdLevel)level;
        string actual = ImagingKernels.Hash(
            (image, width, height, filter) => Resampler.Resample(image, width, height, filter, default, forced),
            (image, format) => PixelConverter.ConvertImage(image, format, default, null, null, forced));
        Assert.AreEqual(ImagingKernels.Expected, actual, forced.ToString());
    }
}
