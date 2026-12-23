// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Imaging;

/// <summary>The picture of the differences of two images (FR-TST-143, spec 36 section 6.3 step 6).</summary>
public static class Heatmap
{
    /// <summary>Draws the largest channel difference of each pixel: equal black, up to 2 dark blue, up to 16 yellow, up to 64 red, above 64 white.</summary>
    /// <param name="expected">The baseline.</param>
    /// <param name="actual">The image, of the same size.</param>
    /// <param name="mask">Regions that count as equal, or <see langword="null"/>.</param>
    /// <returns>The opaque picture.</returns>
    /// <exception cref="ArgumentException">The sizes differ.</exception>
    public static RgbaImage Draw(RgbaImage expected, RgbaImage actual, ImageMask? mask = null)
    {
        ImageComparer.RequireSameSize(expected, actual);
        RgbaImage masked = mask is null ? actual : mask.Apply(expected, actual);
        RgbaImage result = new(expected.Width, expected.Height);
        for (int i = 0; i < result.Pixels.Length; i += 4)
        {
            int difference = 0;
            for (int c = i; c < i + 4; c++)
            {
                difference = Math.Max(difference, Math.Abs(expected.Pixels[c] - masked.Pixels[c]));
            }

            ReadOnlySpan<byte> color = difference switch
            {
                0 => [0, 0, 0, 255],
                <= 2 => [0, 0, 139, 255],
                <= 16 => [255, 255, 0, 255],
                <= 64 => [255, 0, 0, 255],
                _ => [255, 255, 255, 255],
            };
            color.CopyTo(result.Pixels.AsSpan(i));
        }

        return result;
    }
}
