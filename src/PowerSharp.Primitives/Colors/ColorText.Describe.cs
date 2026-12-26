// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Primitives.Colors;

/// <summary>Text forms of colors (spec 04 section 3.4).</summary>
public static partial class ColorText
{
    /// <summary>
    /// Writes a spec in the canonical color literal form of spec 04 section 6.13 (FR-CORE-214): <c>#RRGGBB</c>, the schema
    /// token of a theme or preset color, <c>sys:</c> and the system token, <c>hsl(Hdeg S% L%)</c> or <c>scrgb(R% G% B%)</c>,
    /// then the transforms, separated by single spaces: <c>accent1 lumMod(75%) lumOff(10%)</c>.
    /// </summary>
    /// <remarks>
    /// <see cref="TryParse"/> reads the text back into an equal spec when the values are in their schema ranges. The last
    /// color of a system color and opaque content have no string form. An unknown color is written as its raw token.
    /// </remarks>
    /// <param name="spec">The color.</param>
    /// <returns>The text, independent of the current culture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is <see langword="null"/>.</exception>
    public static string Describe(ColorSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var builder = new StringBuilder();
        switch (spec.Kind)
        {
            case ColorKind.Srgb when spec.UnknownToken is null:
                _ = builder.Append('#').Append(spec.Srgb.ToHex());
                break;
            case ColorKind.Scheme when spec.Scheme != SchemeColor.Unknown:
                _ = builder.Append(ColorTokens.GetSchemeToken(spec.Scheme));
                break;
            case ColorKind.Preset when spec.Preset != PresetColor.Unknown:
                _ = builder.Append(PresetColors.GetToken(spec.Preset));
                break;
            case ColorKind.System when spec.System != SystemColor.Unknown:
                _ = builder.Append("sys:").Append(ColorTokens.GetSystemToken(spec.System));
                break;
            case ColorKind.Hsl:
                _ = builder.Append("hsl(").Append(spec.Hsl.Hue.ToString()).Append(' ').Append(spec.Hsl.Saturation.ToString()).Append(' ').Append(spec.Hsl.Luminance.ToString()).Append(')');
                break;
            case ColorKind.ScRgb:
                _ = builder.Append("scrgb(").Append(spec.ScRgb.R.ToString()).Append(' ').Append(spec.ScRgb.G.ToString()).Append(' ').Append(spec.ScRgb.B.ToString()).Append(')');
                break;
            default:
                _ = builder.Append(spec.UnknownToken);
                break;
        }

        foreach (ColorTransform transform in spec.Transforms)
        {
            _ = builder.Append(' ').Append(transform.ElementName).Append('(');
            if (transform.Kind is ColorTransformKind.Hue or ColorTransformKind.HueOffset)
            {
                _ = builder.Append(transform.AngleValue.ToString());
            }
            else if (transform.HasValue)
            {
                _ = builder.Append(transform.RatioValue.ToString());
            }

            _ = builder.Append(')');
        }

        return builder.ToString();
    }
}
