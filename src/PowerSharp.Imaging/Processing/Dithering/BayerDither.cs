// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Processing.Dithering;

/// <summary>
/// Ordered dithering with the 8 × 8 Bayer matrix (spec 14 FR-IMG-593): the colour of pixel (x, y) is shifted by
/// <c>((2m + 1) ÷ 128 − 0.5) × step</c>, m being the matrix entry, rounded and clamped, before the palette look-up.
/// </summary>
/// <remarks>
/// The step is <c>255 ÷ (L − 1)</c>, L being the levels per channel of the palette: its number of opaque entries when all are grays,
/// else the integer cube root of that number, and at least 2. So the step is 51 for the web palette and 255 for black and white.
/// </remarks>
internal static class BayerDither
{
    /// <summary>Returns the matrix entry of a pixel, from 0 to 63: M(2n) = [[4M, 4M+2], [4M+3, 4M+1]] from M(1) = 0.</summary>
    internal static int Threshold(int x, int y)
    {
        int value = 0;
        for (int bit = 0; bit < 3; bit++)
        {
            int cx = (x >> bit) & 1;
            int cy = (y >> bit) & 1;
            value = (value << 2) | (((cx ^ cy) << 1) | cy);
        }

        return value;
    }

    /// <summary>Returns the levels per channel of a palette of four bytes per entry.</summary>
    internal static int Levels(ReadOnlySpan<byte> palette)
    {
        int count = 0;
        bool gray = true;
        for (int i = 0; i < palette.Length; i += 4)
        {
            if (palette[i + 3] != 0)
            {
                count++;
                gray &= palette[i] == palette[i + 1] && palette[i] == palette[i + 2];
            }
        }

        int levels = count;
        if (!gray)
        {
            for (levels = 1; (levels + 1) * (levels + 1) * (levels + 1) <= count; levels++)
            {
            }
        }

        return Math.Max(levels, 2);
    }

    /// <summary>Shifts the colours of the opaque pixels of one row of straight RGBA8.</summary>
    internal static void Apply(Span<byte> rgba, int y, int levels)
    {
        int denominator = 128 * (levels - 1);
        for (int i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] == 0)
            {
                continue;
            }

            // Half a unit is added so that the truncating division rounds; a negative numerator is clamped to 0 anyway.
            int shift = (((2 * Threshold(i / 4, y)) - 63) * 255) + (denominator / 2);
            for (int c = 0; c < 3; c++)
            {
                rgba[i + c] = (byte)Math.Clamp(((rgba[i + c] * denominator) + shift) / denominator, 0, 255);
            }
        }
    }
}
