// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>
/// The named ways to recolor a picture (FR-FMT-171): gray, sepia, washout, black and white at three thresholds, and a dark and a light variant of each accent
/// color. Each preset is a list of image effects for <see cref="Blip.WithEffects"/>.
/// </summary>
/// <remarks>
/// The effects of <c>grayscale</c>, <c>washout</c> and <c>blackAndWhite50</c> are those that PowerPoint writes for these settings. The colors of <c>sepia</c> and of the
/// accent variants are team-authored: a dark variant goes from black to the accent color, a light one from the accent color at half its luminance to white.
/// </remarks>
public static class RecolorPresets
{
    // Method (T10.12.01): PowerPoint 16.0 build 20625 set PictureFormat.ColorType of a picture to grayscale, black and white and watermark, and the saved file was read.
    private static readonly (string Name, IReadOnlyList<ImageEffect> Effects)[] s_presets = Create();

    private static readonly FrozenDictionary<string, IReadOnlyList<ImageEffect>> s_lookup = s_presets.ToFrozenDictionary(static preset => preset.Name, static preset => preset.Effects, StringComparer.Ordinal);

    /// <summary>Gets the names, in a fixed order.</summary>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public static IReadOnlyList<string> Names { get; } = [.. s_presets.Select(static preset => preset.Name)];

    /// <summary>Gets the image effects of a preset.</summary>
    /// <param name="name">A name of <see cref="Names"/>.</param>
    /// <param name="effects">The effects, or <see langword="null"/> when there is no such preset.</param>
    /// <returns><see langword="true"/> when there is such a preset.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of the image effects of <c>a:blip</c> (ECMA-376 Part 1).</remarks>
    public static bool TryGet(string name, [NotNullWhen(true)] out IReadOnlyList<ImageEffect>? effects)
    {
        ArgumentNullException.ThrowIfNull(name);
        return s_lookup.TryGetValue(name, out effects);
    }

    private static (string Name, IReadOnlyList<ImageEffect> Effects)[] Create()
    {
        var black = ColorSpec.FromSrgb(0, 0, 0);
        var white = ColorSpec.FromSrgb(255, 255, 255);
        var presets = new List<(string Name, IReadOnlyList<ImageEffect> Effects)>(18)
        {
            ("grayscale", One(new GrayscaleEffect())),
            ("sepia", One(new DuotoneEffect(ColorSpec.FromSrgb(0x2B, 0x1B, 0x0E), ColorSpec.FromSrgb(0xFF, 0xF0, 0xD8)))),
            ("washout", One(new LuminanceEffect(Ratio.FromPercent(70), Ratio.FromPercent(-70)))),
            ("blackAndWhite25", One(new BiLevelEffect(Ratio.FromPercent(25)))),
            ("blackAndWhite50", One(new BiLevelEffect(Ratio.FromPercent(50)))),
            ("blackAndWhite75", One(new BiLevelEffect(Ratio.FromPercent(75)))),
        };
        for (int accent = 1; accent <= 6; accent++)
        {
            var color = ColorSpec.FromScheme(SchemeColor.Accent1 + (accent - 1));
            presets.Add((FormattableString.Invariant($"accent{accent}Dark"), One(new DuotoneEffect(black, color))));
            presets.Add((FormattableString.Invariant($"accent{accent}Light"), One(new DuotoneEffect(color.Darker(Ratio.FromPercent(50)), white))));
        }

        return [.. presets];
    }

    private static ReadOnlyCollection<ImageEffect> One(ImageEffect effect)
    {
        return Array.AsReadOnly([effect]);
    }
}
