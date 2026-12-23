// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Graphics.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Native.Tests.Parity;

/// <summary>
/// Compares a page of the native core with that of the managed rasterizer (T26.05.07, RR-NAT-002, RR-NAT-003). A difference names the first pixel and leaves both pictures as
/// PNG files, which the test result links.
/// </summary>
internal static class ParityAssert
{
    /// <summary>The difference per channel that at least 99.9% of the pixels keep.</summary>
    public const int SmallDifference = 2;

    /// <summary>The largest difference of a channel.</summary>
    public const int LargestDifference = 16;

    /// <summary>Describes how a picture breaks a tolerance.</summary>
    /// <param name="expected">The managed picture.</param>
    /// <param name="actual">The native picture.</param>
    /// <param name="tolerance">The tolerance of the scene.</param>
    /// <returns>The difference; <see langword="null"/> when the tolerance is kept.</returns>
    public static string? Difference(RgbaImage expected, RgbaImage actual, ConformanceTolerance tolerance)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        if (expected.Width != actual.Width || expected.Height != actual.Height)
        {
            return $"{actual.Width} x {actual.Height} pixels and not {expected.Width} x {expected.Height}";
        }

        (int X, int Y)? first = null;
        int different = 0;
        int above = 0;
        int largest = 0;
        for (int y = 0; y < expected.Height; y++)
        {
            for (int x = 0; x < expected.Width; x++)
            {
                int offset = ((y * expected.Width) + x) * 4;
                int difference = 0;
                for (int channel = 0; channel < 4; channel++)
                {
                    difference = Math.Max(difference, Math.Abs(expected.Pixels[offset + channel] - actual.Pixels[offset + channel]));
                }

                if (difference == 0)
                {
                    continue;
                }

                first ??= (x, y);
                different++;
                above += difference > SmallDifference ? 1 : 0;
                largest = Math.Max(largest, difference);
            }
        }

        if (first is not { } pixel
            || (tolerance == ConformanceTolerance.Parity && above * 1000L <= (long)expected.Width * expected.Height && largest <= LargestDifference))
        {
            return null;
        }

        return $"first at ({pixel.X}, {pixel.Y}): {actual[pixel.X, pixel.Y]} and not {expected[pixel.X, pixel.Y]}; {different} pixels differ, {above} by more than {SmallDifference}, the largest difference is {largest}";
    }

    /// <summary>Compares two pictures and writes both when they break a tolerance.</summary>
    /// <param name="context">The test, which links the files.</param>
    /// <param name="name">The name of the files.</param>
    /// <param name="expected">The managed picture.</param>
    /// <param name="actual">The native picture.</param>
    /// <param name="tolerance">The tolerance of the scene.</param>
    /// <returns>The difference; <see langword="null"/> when the tolerance is kept.</returns>
    public static string? Compare(TestContext context, string name, RgbaImage expected, RgbaImage actual, ConformanceTolerance tolerance)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Difference(expected, actual, tolerance) is not { } difference)
        {
            return null;
        }

        string folder = Path.Combine(context.TestRunResultsDirectory ?? Path.GetTempPath(), "native-parity");
        Directory.CreateDirectory(folder);
        foreach ((string kind, RgbaImage image) in new[] { ("managed", expected), ("native", actual) })
        {
            string file = Path.Combine(folder, $"{name}-{kind}.png");
            File.WriteAllBytes(file, TestPng.Write(image));
            context.AddResultFile(file);
        }

        return $"{name}: {difference}";
    }
}
