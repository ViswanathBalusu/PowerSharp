// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Scene;

/// <summary>The effects that change pictures as <see cref="BlackWhiteColorMapper"/> changes colors (FR-SCN-343).</summary>
/// <remarks>The effects weigh the channels as the picture effects of DrawingML do, Rec. 601, so saturated colors differ a little from the gray of a fill of that color.</remarks>
internal static class BlackWhiteImageEffects
{
    private static readonly GrayscaleEffect s_gray = new();
    private static readonly DuotoneEffect s_light = Between(0.5f, 1);
    private static readonly DuotoneEffect s_inverse = Between(1, 0);
    private static readonly DuotoneEffect s_medium = Between(160f / 255f, 160f / 255f);
    private static readonly DuotoneEffect s_black = Between(0, 0);
    private static readonly DuotoneEffect s_white = Between(1, 1);

    /// <summary>Gets the effect of a tone, which comes after those of the picture, or <see langword="null"/> when the colors stay.</summary>
    internal static ImageEffect? Get(ColorTone tone)
    {
        return tone switch
        {
            ColorTone.Color => null,
            ColorTone.Gray => s_gray,
            ColorTone.Light => s_light,
            ColorTone.Inverse => s_inverse,
            ColorTone.MediumGray => s_medium,
            ColorTone.Black => s_black,
            _ => s_white,
        };
    }

    private static DuotoneEffect Between(float dark, float light)
    {
        return new DuotoneEffect(new ColorF(dark, dark, dark, 1), new ColorF(light, light, light, 1));
    }
}
