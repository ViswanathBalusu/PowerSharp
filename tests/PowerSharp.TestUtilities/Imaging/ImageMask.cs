// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Imaging;

/// <summary>A rectangle of a page that a comparison leaves out, with the reason (FR-TST-148).</summary>
/// <param name="X">The left column in pixels.</param>
/// <param name="Y">The top row in pixels.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Reason">Why the region is left out, for example a field with the current date.</param>
public sealed record MaskRegion(int X, int Y, int Width, int Height, string Reason);

/// <summary>The regions of a page that a comparison leaves out.</summary>
public sealed class ImageMask
{
    /// <summary>Initializes a mask.</summary>
    /// <param name="regions">The regions. Each must have a size and a reason.</param>
    /// <exception cref="ArgumentException">A region is empty or has no reason.</exception>
    public ImageMask(IEnumerable<MaskRegion> regions)
    {
        ArgumentNullException.ThrowIfNull(regions);
        Regions = [.. regions];
        foreach (MaskRegion region in Regions)
        {
            if (region.X < 0 || region.Y < 0 || region.Width < 1 || region.Height < 1 || string.IsNullOrWhiteSpace(region.Reason))
            {
                throw new ArgumentException($"A mask region needs a place on the page, a size and a reason: {region}.", nameof(regions));
            }
        }
    }

    /// <summary>Gets the regions.</summary>
    public IReadOnlyList<MaskRegion> Regions { get; }

    /// <summary>Copies the pixels of the baseline into the image inside the regions (spec 36 section 6.3 step 2).</summary>
    /// <param name="expected">The baseline.</param>
    /// <param name="actual">The image, of the same size.</param>
    /// <returns>The changed copy.</returns>
    public RgbaImage Apply(RgbaImage expected, RgbaImage actual)
    {
        ImageComparer.RequireSameSize(expected, actual);
        RgbaImage result = actual.Clone();
        foreach (MaskRegion region in Regions)
        {
            int left = Math.Min(region.X, expected.Width);
            int right = (int)Math.Min((long)region.X + region.Width, expected.Width);
            int bottom = (int)Math.Min((long)region.Y + region.Height, expected.Height);
            for (int y = region.Y; y < bottom; y++)
            {
                int start = ((y * expected.Width) + left) * 4;
                expected.Pixels.AsSpan(start, (right - left) * 4).CopyTo(result.Pixels.AsSpan(start));
            }
        }

        return result;
    }
}
