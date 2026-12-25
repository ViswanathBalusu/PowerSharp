// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>
/// Maps the Shadow Style properties to an outer shadow (FR-PPT-143, T22.09.04). PowerPoint converts the types double, rich, perspective and
/// emboss to one outer shadow too, so they are reported as features that the model does not have.
/// </summary>
internal static class ShadowMapper
{
    private const uint Gray = 0x00808080;

    /// <summary>Maps the shadow of a shape.</summary>
    /// <param name="context">The shape.</param>
    /// <param name="legacyType">The type of a shadow that is only approximated, or <see langword="null"/>.</param>
    /// <returns>The effects; <see langword="null"/> when the shape declares none.</returns>
    internal static EffectList? Map(ShapeFormatContext context, out PptLegacyShadowType? legacyType)
    {
        ArgumentNullException.ThrowIfNull(context);
        legacyType = null;
        OfficeArtProperties properties = context.Properties;
        bool? isOn = properties.GetBoolean(PropertyIds.ShadowBooleans, 1);
        if (isOn != true)
        {
            // No shadow is the default of both formats; only a placeholder has one to turn off.
            return isOn == false && context.IsPlaceholder ? EffectList.Empty : null;
        }

        uint type = properties.GetUInt32(PropertyIds.ShadowType, 0);
        if (type > 5)
        {
            return context.IsPlaceholder ? EffectList.Empty : null;
        }

        legacyType = type switch
        {
            1 => PptLegacyShadowType.Double,
            2 => PptLegacyShadowType.Rich,
            3 or 4 => PptLegacyShadowType.Perspective,
            5 => PptLegacyShadowType.Emboss,
            _ => null,
        };

        double x = properties.GetInt32(PropertyIds.ShadowOffsetX, 25400);
        double y = properties.GetInt32(PropertyIds.ShadowOffsetY, 25400);
        ColorSpec color = ColorRefMapper.WithOpacity(ColorRefMapper.Map(properties, PropertyIds.ShadowColor, Gray, context.Reporter), properties.GetInt32(PropertyIds.ShadowOpacity, 0x10000));
        return new EffectList(OuterShadow: new OuterShadow(
            color,
            new Length(Math.Max(properties.GetInt32(PropertyIds.ShadowSoftness, 0), 0)),
            new Length((long)Math.Round(Math.Sqrt((x * x) + (y * y)))),
            Angle.FromRadians(DeterministicMath.Atan2(y, x)).Normalize(),
            FillMapper.ToRatio(properties.GetInt32(PropertyIds.ShadowScaleXToX, 0x10000)),
            FillMapper.ToRatio(properties.GetInt32(PropertyIds.ShadowScaleYToY, 0x10000)),
            ToSkew(properties.GetInt32(PropertyIds.ShadowScaleYToX, 0), properties.GetInt32(PropertyIds.ShadowScaleXToX, 0x10000)),
            ToSkew(properties.GetInt32(PropertyIds.ShadowScaleXToY, 0), properties.GetInt32(PropertyIds.ShadowScaleYToY, 0x10000)),
            ToAlignment(properties.GetInt32(PropertyIds.ShadowOriginX, 0), properties.GetInt32(PropertyIds.ShadowOriginY, 0)),
            type == 3));
    }

    // The matrix of the file has the product of the scale and the skew.
    private static Angle ToSkew(int factor, int scale)
    {
        return Angle.FromRadians(DeterministicMath.Atan(scale == 0 ? 0 : factor / Math.Abs((double)scale)));
    }

    // The origin is a fraction of the shape from its center; the model has the nine points at the center, the sides and the corners only.
    private static RectAlignment ToAlignment(int x, int y)
    {
        return (x, y) switch
        {
            (-0x8000, -0x8000) => RectAlignment.TopLeft,
            (0, -0x8000) => RectAlignment.Top,
            (0x8000, -0x8000) => RectAlignment.TopRight,
            (-0x8000, 0) => RectAlignment.Left,
            (0x8000, 0) => RectAlignment.Right,
            (-0x8000, 0x8000) => RectAlignment.BottomLeft,
            (0, 0x8000) => RectAlignment.Bottom,
            (0x8000, 0x8000) => RectAlignment.BottomRight,
            _ => RectAlignment.Center,
        };
    }
}
