// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Processing;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>Step <c>imaging-kernels</c> (T14.12.05, NFR-IMG-015): conversions and resampling give the bytes of every other runtime.</summary>
internal static class ImagingStep
{
    internal static SmokeStep Create()
    {
        return new SmokeStep("imaging-kernels", static _ =>
        {
            string actual = ImagingKernels.Hash(
                static (image, width, height, filter) => Resampler.Resample(image, width, height, filter),
                static (image, format) => PixelConverter.Convert(image, format));
            SmokeFailureException.ThrowUnless(actual == ImagingKernels.Expected, $"The hash of the imaging kernels is {actual}, expected {ImagingKernels.Expected}.");
        });
    }
}
