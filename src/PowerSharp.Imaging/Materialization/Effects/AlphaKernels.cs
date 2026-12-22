// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Images.Effects;

namespace PowerSharp.Imaging;

/// <summary>The kernels that change alpha and the bi-level kernel, with the formulas of spec 10 section 6.14 (spec 14 T14.15.03, FR-IMG-633).</summary>
internal static class AlphaKernels
{
    /// <summary>Gets the kernel of an effect of this group, or <see langword="null"/> for another effect.</summary>
    internal static Func<EffectPixel, EffectPixel>? Get(ImageEffect effect)
    {
        switch (effect)
        {
            case AlphaBiLevelEffect level:
                return pixel => pixel with { A = pixel.A >= level.Threshold ? 1 : 0 };
            case AlphaCeilingEffect:
                return static pixel => pixel with { A = pixel.A > 0 ? 1 : 0 };
            case AlphaFloorEffect:
                return static pixel => pixel with { A = pixel.A < 1 ? 0 : 1 };
            case AlphaInverseEffect { Color: { } color }:
                return pixel => new EffectPixel(color.R, color.G, color.B, 1 - pixel.A);
            case AlphaInverseEffect:
                return static pixel => pixel with { A = 1 - pixel.A };
            case AlphaModulateFixedEffect modulate:
                return pixel => pixel with { A = pixel.A * modulate.Amount };
            case AlphaReplaceEffect replace:
                return pixel => pixel with { A = replace.Alpha };
            case BiLevelEffect level:
                return pixel => EffectPixel.Gray(pixel.Luma >= level.Threshold ? 1 : 0, pixel.A);
            default:
                return null;
        }
    }
}
