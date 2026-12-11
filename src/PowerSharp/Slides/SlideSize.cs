// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp;

/// <summary>
/// The size of the slides of a presentation (<c>p:sldSz</c>, spec 07 sections 3.4 and 6.4, FR-DOM-080): a width, a height
/// and the preset it was chosen from. The orientation is derived from the width and height.
/// </summary>
/// <remarks>
/// <para>
/// The value holds what it is given, like a size read from a file; <c>Presentation.SetSlideSize</c> checks that each side is
/// in <c>ST_SlideSizeCoordinate</c>, 914,400 to 51,206,400 EMU (1 to 56 inches, FR-DOM-081). <see cref="FromPreset"/>
/// returns the dimensions of a preset. Equality compares the width, the height and the preset.
/// </para>
/// <para>The default value is a 0 × 0 <see cref="SlideSizePreset.Custom"/> size, which no presentation has.</para>
/// </remarks>
/// <param name="Width">The width of a slide.</param>
/// <param name="Height">The height of a slide.</param>
/// <param name="Preset">The preset the size was chosen from, or <see cref="SlideSizePreset.Custom"/>.</param>
public readonly record struct SlideSize(Length Width, Length Height, SlideSizePreset Preset = SlideSizePreset.Custom)
{
    /// <summary>The smallest side of a slide, 914,400 EMU (1 inch, <c>ST_SlideSizeCoordinate</c>).</summary>
    internal const long MinExtentEmu = 914_400;

    /// <summary>The largest side of a slide or a notes page, 51,206,400 EMU (56 inches, <c>ST_SlideSizeCoordinate</c>).</summary>
    internal const long MaxExtentEmu = 51_206_400;

    /// <summary>The size of the slides of a new presentation: <see cref="SlideSizePreset.Widescreen"/>, 12,192,000 × 6,858,000 EMU (FR-DOM-320).</summary>
    internal static readonly SlideSize Default = new(new Length(12_192_000), new Length(6_858_000), SlideSizePreset.Widescreen);

    /// <summary>
    /// Gets the orientation: <see cref="SlideOrientation.Portrait"/> when <see cref="Height"/> exceeds <see cref="Width"/>,
    /// otherwise <see cref="SlideOrientation.Landscape"/>, a square size included (FR-DOM-080).
    /// </summary>
    public SlideOrientation Orientation => Height > Width ? SlideOrientation.Portrait : SlideOrientation.Landscape;

    /// <summary>
    /// Returns the size of <paramref name="preset"/> in <paramref name="orientation"/>: the landscape dimensions of spec 07
    /// section 6.4, with the width and height swapped for <see cref="SlideOrientation.Portrait"/> (FR-DOM-082). The result
    /// carries the preset.
    /// </summary>
    /// <param name="preset">A preset other than <see cref="SlideSizePreset.Custom"/>.</param>
    /// <param name="orientation">The orientation; landscape unless given.</param>
    /// <returns>The size.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="preset"/> or <paramref name="orientation"/> is not a defined value.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="preset"/> is <see cref="SlideSizePreset.Custom"/>, which has no dimensions.</exception>
    /// <exception cref="NotSupportedException">
    /// <paramref name="preset"/> is <see cref="SlideSizePreset.Ledger"/>, <see cref="SlideSizePreset.A3"/>,
    /// <see cref="SlideSizePreset.B4Iso"/>, <see cref="SlideSizePreset.B5Iso"/>, <see cref="SlideSizePreset.B4Jis"/>,
    /// <see cref="SlideSizePreset.B5Jis"/> or <see cref="SlideSizePreset.HagakiCard"/>, whose dimensions are measured from
    /// reference files before they are supported (spec 07 TR-DOM-013).
    /// </exception>
    public static SlideSize FromPreset(SlideSizePreset preset, SlideOrientation orientation = SlideOrientation.Landscape)
    {
        if (orientation is not (SlideOrientation.Landscape or SlideOrientation.Portrait))
        {
            throw new ArgumentOutOfRangeException(nameof(orientation), orientation, "The orientation is not a defined SlideOrientation value.");
        }

        (long width, long height) = preset switch
        {
            SlideSizePreset.Screen4x3 => (9_144_000L, 6_858_000L),
            SlideSizePreset.Letter => (9_144_000L, 6_858_000L),
            SlideSizePreset.A4 => (9_906_000L, 6_858_000L),
            SlideSizePreset.Slide35mm => (10_287_000L, 6_858_000L),
            SlideSizePreset.Overhead => (9_144_000L, 6_858_000L),
            SlideSizePreset.Banner => (7_315_200L, 914_400L),
            SlideSizePreset.Screen16x9 => (9_144_000L, 5_143_500L),
            SlideSizePreset.Screen16x10 => (9_144_000L, 5_715_000L),
            SlideSizePreset.Widescreen => (12_192_000L, 6_858_000L),
            SlideSizePreset.Custom => throw new ArgumentException(
                "The Custom preset has no dimensions; construct a SlideSize from a width and a height instead.", nameof(preset)),
            SlideSizePreset.Ledger or SlideSizePreset.A3 or SlideSizePreset.B4Iso or SlideSizePreset.B5Iso
                or SlideSizePreset.B4Jis or SlideSizePreset.B5Jis or SlideSizePreset.HagakiCard => throw new NotSupportedException(
                    "The dimensions of the " + preset.ToString() + " preset are not confirmed yet: they are measured from PowerPoint "
                    + "reference files (spec 07 section 6.4, TR-DOM-013). Construct a SlideSize from a width and a height instead."),
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "The preset is not a defined SlideSizePreset value."),
        };

        return orientation == SlideOrientation.Portrait
            ? new SlideSize(new Length(height), new Length(width), preset)
            : new SlideSize(new Length(width), new Length(height), preset);
    }

    /// <summary>Returns whether <paramref name="extent"/> is a valid side of a slide: 914,400 to 51,206,400 EMU (<c>ST_SlideSizeCoordinate</c>).</summary>
    /// <param name="extent">The width or height.</param>
    /// <returns><see langword="true"/> when the extent is in range.</returns>
    internal static bool IsSlideExtent(Length extent)
    {
        return extent.Emu is >= MinExtentEmu and <= MaxExtentEmu;
    }
}
