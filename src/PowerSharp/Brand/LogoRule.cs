// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp;

/// <summary>Where a logo may stand on the slides of a layout and how large it may be (spec 40 FR-ENH-100).</summary>
/// <param name="LayoutName">The layout name, or <see langword="null"/> for every layout that has no placement of its own.</param>
/// <param name="Area">The area of the slide that the whole logo lies in.</param>
/// <param name="MinSize">The smallest width and height.</param>
/// <param name="MaxSize">The largest width and height.</param>
/// <exception cref="ArgumentException">The name is blank, a length is negative or the smallest size exceeds the largest.</exception>
public sealed record LogoPlacement(string? LayoutName, Rect2D Area, Size2D MinSize, Size2D MaxSize)
{
    /// <summary>Gets the layout name.</summary>
    public string? LayoutName { get; } = LayoutName is null ? null : BrandValues.NotBlank(LayoutName, nameof(LayoutName));

    /// <summary>Gets the area.</summary>
    public Rect2D Area { get; } = Area.Width.Emu >= 0 && Area.Height.Emu >= 0
        ? Area
        : throw new ArgumentException("The area has no negative width or height.", nameof(Area));

    /// <summary>Gets the smallest size.</summary>
    public Size2D MinSize { get; } = MinSize.Width.Emu >= 0 && MinSize.Height.Emu >= 0
        ? MinSize
        : throw new ArgumentException("The smallest size is not negative.", nameof(MinSize));

    /// <summary>Gets the largest size.</summary>
    public Size2D MaxSize { get; } = MaxSize.Width.Emu >= MinSize.Width.Emu && MaxSize.Height.Emu >= MinSize.Height.Emu
        ? MaxSize
        : throw new ArgumentException("The largest size is at least the smallest size.", nameof(MaxSize));
}

/// <summary>A logo of the brand (spec 40 FR-ENH-100), told by the hash of its image data.</summary>
/// <param name="ImageSha256">The SHA-256 of the image data as 64 hexadecimal digits; kept in lower case.</param>
/// <param name="Placements">The allowed places, at most one per layout name.</param>
/// <exception cref="ArgumentException">The hash is not 64 hexadecimal digits, or two placements are for the same layout.</exception>
public sealed record LogoRule(string ImageSha256, IReadOnlyList<LogoPlacement> Placements)
{
    private const int HashLength = 64;

    /// <summary>Gets the hash of the image.</summary>
    public string ImageSha256 { get; } = CheckHash(ImageSha256);

    /// <summary>Gets the allowed places.</summary>
    public IReadOnlyList<LogoPlacement> Placements { get; } =
        BrandValues.Unique(Placements, static placement => placement.LayoutName ?? string.Empty, nameof(Placements));

    /// <summary>Gets whether a slide of a layout with a placement must show the logo.</summary>
    public bool IsRequired { get; init; } = true;

    private static string CheckHash(string hash)
    {
        ArgumentNullException.ThrowIfNull(hash, nameof(ImageSha256));
        bool valid = hash.Length == HashLength;
        foreach (char c in hash)
        {
            valid &= char.IsAsciiHexDigit(c);
        }

        return valid ? hash.ToLowerInvariant() : throw new ArgumentException("A SHA-256 hash is 64 hexadecimal digits.", nameof(hash));
    }
}
