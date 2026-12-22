// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using PowerSharp.Imaging;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// One fixed run of the vector kernels of PowerSharp.Imaging and the hash of its bytes (T14.12.05, NFR-IMG-015). The smoke hosts run it with
/// the kernels of their runtime, which is <c>PackedSimd</c> or scalar code in a browser; <c>WasmPathTests</c> compiles this file too and
/// runs it on x64 and Arm64 at every forced level.
/// </summary>
internal static class ImagingKernels
{
    /// <summary>The SHA-256 of the bytes, the same on every runtime.</summary>
    internal const string Expected = "53416d951b0a648c1c034425bd5550981aa6082518a9a92ae940ab79ec55c98f";

    /// <summary>Runs the kernels.</summary>
    /// <param name="resample">Resamples an image to a size with a filter.</param>
    /// <param name="convert">Converts an image to a pixel format.</param>
    /// <returns>The hash in lowercase hexadecimal.</returns>
    internal static string Hash(Func<RasterImage, int, int, ResampleFilter, RasterImage> resample, Func<RasterImage, PixelFormat, RasterImage> convert)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using RasterImage source = CreateSource();
        foreach (PixelFormat format in new[] { PixelFormat.Rgba32Premultiplied, PixelFormat.Bgra32Premultiplied, PixelFormat.Rgb24, PixelFormat.Gray8, PixelFormat.GrayAlpha16 })
        {
            using RasterImage converted = convert(source, format);
            Append(hash, converted);
            using RasterImage back = convert(converted, PixelFormat.Rgba32);
            Append(hash, back);
        }

        foreach (ResampleFilter filter in Enum.GetValues<ResampleFilter>())
        {
            using RasterImage smaller = resample(source, 41, 23, filter);
            Append(hash, smaller);
            using RasterImage larger = resample(source, 131, 97, filter);
            Append(hash, larger);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    // A width that leaves a rest after every vector width, and an alpha that takes every value.
    private static RasterImage CreateSource()
    {
        var image = RasterImage.Create(97, 61, PixelFormat.Rgba32);
        uint state = 20261222u;
        for (int y = 0; y < image.Height; y++)
        {
            foreach (ref byte value in image.GetRowSpan(y))
            {
                state = (state * 1103515245u) + 12345u;
                value = (byte)(state >> 16);
            }
        }

        return image;
    }

    private static void Append(IncrementalHash hash, RasterImage image)
    {
        for (int y = 0; y < image.Height; y++)
        {
            hash.AppendData(image.GetRowSpan(y));
        }
    }
}
