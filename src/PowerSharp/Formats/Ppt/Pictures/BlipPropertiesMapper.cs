// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Ppt.Pictures;

/// <summary>Maps the crop, the color settings and the recoloring of a picture (FR-PPT-178, spec 22 section 6.5, T22.11.04).</summary>
internal static class BlipPropertiesMapper
{
    private const int NoColor = -1;
    private const int RecolorHeaderSize = 12;
    private const int RecolorEntrySize = 44;

    /// <summary>Maps the picture of a shape.</summary>
    /// <param name="context">The shape.</param>
    /// <param name="recolor">The body of the <c>RecolorInfoAtom</c>, or an empty span.</param>
    /// <returns>The picture with its crop and effects.</returns>
    internal static PictureFill Map(ShapeFormatContext context, ReadOnlySpan<byte> recolor = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        Blip blip = LinkedPictureMapper.Map(context, PropertyIds.Picture, PropertyIds.PictureName, PropertyIds.PictureFlags);
        blip = ApplyEffects(context, blip, recolor);
        return new PictureFill(blip, GetCrop(context.Properties), new StretchMode(null));
    }

    /// <summary>Gets the part of the picture that shows.</summary>
    /// <param name="properties">The property tables.</param>
    /// <returns>The crop; <see langword="null"/> when nothing is cut off.</returns>
    internal static RelativeRect? GetCrop(OfficeArtProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var crop = new RelativeRect(
            FillMapper.ToRatio(properties.GetInt32(PropertyIds.CropFromLeft, 0)),
            FillMapper.ToRatio(properties.GetInt32(PropertyIds.CropFromTop, 0)),
            FillMapper.ToRatio(properties.GetInt32(PropertyIds.CropFromRight, 0)),
            FillMapper.ToRatio(properties.GetInt32(PropertyIds.CropFromBottom, 0)));
        return crop == default ? null : crop;
    }

    /// <summary>Reads the colors that a <c>RecolorInfoAtom</c> puts in the picture ([MS-PPT] 2.7.9).</summary>
    /// <param name="body">The body of the atom.</param>
    /// <param name="properties">The property tables, for scheme colors.</param>
    /// <returns>The effect; <see langword="null"/> when the atom recolors nothing.</returns>
    internal static ImageEffect? MapRecolor(ReadOnlySpan<byte> body, OfficeArtProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        if (body.Length < RecolorHeaderSize)
        {
            return null;
        }

        int flags = BinaryPrimitives.ReadUInt16LittleEndian(body);
        if ((flags & 0x01) == 0)
        {
            return null;
        }

        if ((flags & 0x10) != 0)
        {
            return new ColorReplaceEffect(ReadWideColor(body[6..]));
        }

        // The entries: the colors that are replaced and the color of each. Two targets make a duotone; more have no counterpart but the first.
        int count = Math.Min(BinaryPrimitives.ReadUInt16LittleEndian(body[2..]) + BinaryPrimitives.ReadUInt16LittleEndian(body[4..]), (body.Length - RecolorHeaderSize) / RecolorEntrySize);
        var targets = new List<ColorSpec>(2);
        for (int i = 0; i < count && targets.Count < 3; i++)
        {
            ReadOnlySpan<byte> entry = body.Slice(RecolorHeaderSize + (i * RecolorEntrySize), RecolorEntrySize);
            if ((BinaryPrimitives.ReadUInt16LittleEndian(entry) & 1) == 0)
            {
                continue;
            }

            int index = BinaryPrimitives.ReadUInt16LittleEndian(entry[8..]);
            ColorSpec color = ColorSchemeMap.TryGetSchemeColor(index, out SchemeColor scheme) ? ColorSpec.FromScheme(scheme) : ReadWideColor(entry[2..]);
            if (!targets.Contains(color))
            {
                targets.Add(color);
            }
        }

        return targets.Count switch
        {
            0 => null,
            2 => new DuotoneEffect(targets[0], targets[1]),
            _ => new ColorReplaceEffect(targets[0]),
        };
    }

    private static Blip ApplyEffects(ShapeFormatContext context, Blip blip, ReadOnlySpan<byte> recolor)
    {
        OfficeArtProperties properties = context.Properties;
        int transparent = properties.GetInt32(PropertyIds.PictureTransparent, NoColor);
        if (transparent != NoColor)
        {
            ColorSpec color = ColorRefMapper.Map(properties, (uint)transparent, context.Reporter);
            blip = blip.WithEffect(new ColorChangeEffect(color, color.AddTransform(ColorTransform.Alpha(Ratio.Zero))));
        }

        if (MapRecolor(recolor, properties) is { } effect)
        {
            blip = blip.WithEffect(effect);
        }

        int brightness = Math.Clamp(properties.GetInt32(PropertyIds.PictureBrightness, 0), -0x8000, 0x8000);
        Ratio contrast = ContrastCurve.ToModel(properties.GetInt32(PropertyIds.PictureContrast, 0x10000));
        if (brightness != 0 || contrast != Ratio.Zero)
        {
            var bright = new Ratio((int)Math.Round(brightness * (double)Ratio.UnitsPerWhole / 0x8000, MidpointRounding.AwayFromZero));
            blip = blip.WithEffect(new LuminanceEffect(bright, contrast));
        }

        if (properties.GetBoolean(PropertyIds.BlipBooleans, 2) == true)
        {
            blip = blip.WithEffect(new GrayscaleEffect());
        }

        if (properties.GetBoolean(PropertyIds.BlipBooleans, 1) == true)
        {
            blip = blip.WithEffect(new BiLevelEffect(new Ratio(50_000)));
        }

        return blip;
    }

    // WideColorStruct ([MS-PPT] 2.12.6): three values of 16 bits.
    private static ColorSpec ReadWideColor(ReadOnlySpan<byte> bytes)
    {
        return ColorSpec.FromSrgb(bytes[1], bytes[3], bytes[5]);
    }
}
