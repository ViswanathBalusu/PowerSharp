// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Imaging;

/// <summary>Puts images next to each other for a person to compare (FR-TST-143).</summary>
public static class SideBySide
{
    /// <summary>The width of the gray bar between two images.</summary>
    public const int Gap = 8;

    /// <summary>Composes images from left to right, aligned at the top.</summary>
    /// <param name="images">The images; they may differ in size.</param>
    /// <returns>The picture. The space around smaller images is gray.</returns>
    public static RgbaImage Compose(params IReadOnlyList<RgbaImage> images)
    {
        ArgumentNullException.ThrowIfNull(images);
        ArgumentOutOfRangeException.ThrowIfZero(images.Count, nameof(images));
        RgbaImage result = new(images.Sum(static image => image.Width) + (Gap * (images.Count - 1)), images.Max(static image => image.Height));
        for (int i = 0; i < result.Pixels.Length; i++)
        {
            result.Pixels[i] = i % 4 == 3 ? (byte)255 : (byte)128;
        }

        int left = 0;
        foreach (RgbaImage image in images)
        {
            for (int y = 0; y < image.Height; y++)
            {
                image.Pixels.AsSpan(y * image.Width * 4, image.Width * 4).CopyTo(result.Pixels.AsSpan(((y * result.Width) + left) * 4));
            }

            left += image.Width + Gap;
        }

        return result;
    }
}
