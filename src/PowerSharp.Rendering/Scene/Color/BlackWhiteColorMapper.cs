// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Building;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>How a color is changed for a page without colors.</summary>
internal enum ColorTone
{
    /// <summary>Not at all.</summary>
    Color,

    /// <summary>To the gray of the same lightness.</summary>
    Gray,

    /// <summary>To a gray half way to white.</summary>
    Light,

    /// <summary>To the opposite gray.</summary>
    Inverse,

    /// <summary>To one gray for all colors.</summary>
    MediumGray,

    /// <summary>To black.</summary>
    Black,

    /// <summary>To white.</summary>
    White,
}

/// <summary>Changes colors for grayscale and black-and-white pages (FR-SCN-340, FR-SCN-343). The table is spec 24 section 6.15, measured in PowerPoint.</summary>
internal static class BlackWhiteColorMapper
{
    // Lines and text of GrayWhite, whatever their color: 160 of 255.
    private const float MediumGray = 160f / 255f;

    /// <summary>Gets how a use of a color changes.</summary>
    /// <param name="mode">The mode of the shape.</param>
    /// <param name="output">The colors of the page.</param>
    /// <param name="role">The use.</param>
    internal static ColorTone GetTone(BlackWhiteMode mode, OutputColorMode output, PaintRole role)
    {
        if (output == OutputColorMode.Color)
        {
            return ColorTone.Color;
        }

        bool isBlackAndWhite = output == OutputColorMode.BlackAndWhite;
        return mode switch
        {
            BlackWhiteMode.Color => ColorTone.Color,
            BlackWhiteMode.Gray => ColorTone.Gray,
            BlackWhiteMode.LightGray => ColorTone.Light,
            BlackWhiteMode.InverseGray => ColorTone.Inverse,
            BlackWhiteMode.GrayWhite => Of(ColorTone.White, ColorTone.MediumGray, ColorTone.White),
            BlackWhiteMode.BlackGray => Of(ColorTone.Gray, ColorTone.Black, ColorTone.Gray),
            BlackWhiteMode.BlackWhite => Of(ColorTone.White, ColorTone.Black, ColorTone.White),
            BlackWhiteMode.Black => ColorTone.Black,
            BlackWhiteMode.White or BlackWhiteMode.Hidden => ColorTone.White,
            _ => Of(isBlackAndWhite ? ColorTone.White : ColorTone.Gray, ColorTone.Black, ColorTone.Gray),
        };

        ColorTone Of(ColorTone fill, ColorTone line, ColorTone picture)
        {
            return role switch
            {
                PaintRole.Line or PaintRole.Text => line,
                PaintRole.Picture => picture,
                _ => fill,
            };
        }
    }

    /// <summary>Changes a color, whose transparency stays.</summary>
    internal static ColorF Map(ColorF color, ColorTone tone)
    {
        if (tone == ColorTone.Color)
        {
            return color;
        }

        // The weights of Rec. 709 on the values as they are stored.
        float luma = Math.Clamp((0.2126f * color.R) + (0.7152f * color.G) + (0.0722f * color.B), 0, 1);
        float gray = tone switch
        {
            ColorTone.Gray => luma,
            ColorTone.Light => 0.5f + (luma / 2),
            ColorTone.Inverse => 1 - luma,
            ColorTone.MediumGray => MediumGray,
            ColorTone.Black => 0,
            _ => 1,
        };
        return new ColorF(gray, gray, gray, color.A);
    }
}
