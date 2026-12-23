// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>The property tables of a shape with what the mappers of fills, lines and effects need besides them.</summary>
/// <param name="Properties">The property tables of the shape.</param>
/// <param name="ShapeType">The value of <c>MSOSPT</c>.</param>
/// <param name="IsPlaceholder">Whether what the shape does not state comes from a placeholder (FR-PPT-140).</param>
/// <param name="Blips">The BLIP store.</param>
/// <param name="Reporter">The reporter of the load operation.</param>
internal sealed record ShapeFormatContext(OfficeArtProperties Properties, ushort ShapeType, bool IsPlaceholder, BlipStoreReader Blips, DiagnosticsReporter Reporter);

/// <summary>A fill of the binary format in the model.</summary>
/// <param name="Fill">The fill; <see langword="null"/> when the shape declares none.</param>
/// <param name="UsesBackground">Whether the shape shows the background of the slide (<c>msofillBackground</c>).</param>
internal readonly record struct MappedFill(Fill? Fill, bool UsesBackground = false);

/// <summary>Maps the Fill Style properties to fills by the algorithm of spec 22 section 6.3 (FR-PPT-141, T22.09.02).</summary>
internal static class FillMapper
{
    private const double FixedOne = 0x10000;
    private const int ShadeColorSize = 8;

    /// <summary>Maps the fill of a shape.</summary>
    /// <param name="context">The shape.</param>
    /// <returns>The fill.</returns>
    internal static MappedFill Map(ShapeFormatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        OfficeArtProperties properties = context.Properties;
        bool? isFilled = properties.GetBoolean(PropertyIds.FillBooleans, 4);
        if (isFilled == false)
        {
            return new MappedFill(Fill.None);
        }

        if (context.IsPlaceholder)
        {
            // Without its own switch or its own color the placeholder shows the fill of its master.
            if (isFilled is null || !(properties.Has(PropertyIds.FillType) || properties.Has(PropertyIds.FillColor)))
            {
                return default;
            }
        }
        else if (isFilled is null && !DrawingDefaults.IsFilled(context.ShapeType))
        {
            return default;
        }

        return MapType(context);
    }

    /// <summary>Maps a fill that is on whatever the shape says, for the background shape.</summary>
    /// <param name="context">The shape.</param>
    /// <returns>The fill.</returns>
    internal static MappedFill MapType(ShapeFormatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        OfficeArtProperties properties = context.Properties;
        uint type = properties.GetUInt32(PropertyIds.FillType, 0);
        return type switch
        {
            1 => new MappedFill(MapPattern(context)),
            2 => new MappedFill(MapPicture(context, true)),
            3 => new MappedFill(MapPicture(context, false)),
            >= 4 and <= 8 => new MappedFill(MapShade(context, type)),
            9 => new MappedFill(null, true),
            _ => new MappedFill(Fill.Solid(Fore(context, PropertyIds.FillColor, PropertyIds.FillOpacity))),
        };
    }

    /// <summary>Maps the bitmap of a pattern to a preset, or to a picture when no preset has its cells (SR-PPT-051).</summary>
    /// <param name="context">The shape.</param>
    /// <param name="blip">The property with the index of the bitmap.</param>
    /// <param name="foreground">The color of the pattern.</param>
    /// <param name="background">The color behind the pattern.</param>
    /// <returns>The fill.</returns>
    internal static Fill MapPattern(ShapeFormatContext context, ushort blip, ColorSpec foreground, ColorSpec background)
    {
        ArgumentNullException.ThrowIfNull(context);
        uint index = context.Properties.GetUInt32(blip, 0);
        if (index == 0)
        {
            return Fill.Solid(foreground);
        }

        if (context.Blips.TryGetPattern(index, out ulong mask) && PatternMaskTable.TryGetPattern(mask, out PresetPattern pattern))
        {
            return Fill.Pattern(pattern, foreground, background);
        }

        // Without a stated resolution a picture has 96 pixels to the inch, so 8 × 8 pixels cover the cell of a preset.
        return new PictureFill(new Blip(context.Blips.GetImage(index)), null, TileMode.Default, null, RotatesWithShape(context));
    }

    private static Fill MapPattern(ShapeFormatContext context)
    {
        return MapPattern(
            context,
            PropertyIds.FillBlip,
            Fore(context, PropertyIds.FillColor, PropertyIds.FillOpacity),
            Fore(context, PropertyIds.FillBackColor, PropertyIds.FillBackOpacity));
    }

    private static ColorSpec Fore(ShapeFormatContext context, ushort color, ushort opacity)
    {
        OfficeArtProperties properties = context.Properties;
        return ColorRefMapper.WithOpacity(ColorRefMapper.Map(properties, color, ColorRefMapper.White, context.Reporter), properties.GetInt32(opacity, 0x10000));
    }

    private static bool RotatesWithShape(ShapeFormatContext context)
    {
        return context.Properties.GetBoolean(PropertyIds.FillBooleans, 5) ?? false;
    }

    // PowerPoint tiles a texture in its natural size from the top left corner whatever the origin properties say.
    private static PictureFill MapPicture(ShapeFormatContext context, bool isTiled)
    {
        OfficeArtProperties properties = context.Properties;
        Blip blip = LinkedPictureMapper.Map(context, PropertyIds.FillBlip, PropertyIds.FillBlipName, PropertyIds.FillBlipFlags);
        int opacity = properties.GetInt32(PropertyIds.FillOpacity, 0x10000);
        if (opacity < 0x10000)
        {
            blip = blip.WithEffect(new AlphaModulateFixedEffect(ToRatio(Math.Max(opacity, 0))));
        }

        PictureFillMode mode = isTiled ? TileMode.Default : new StretchMode(null);
        return new PictureFill(blip, null, mode, null, RotatesWithShape(context));
    }

    private static GradientFill MapShade(ShapeFormatContext context, uint type)
    {
        OfficeArtProperties properties = context.Properties;

        // The binary angle counts from the vertical axis, the other way round. PowerPoint keeps the angle of the model within a half turn
        // and turns the colors instead.
        double angle = 90 - (properties.GetInt32(PropertyIds.FillAngle, 0) / FixedOne);
        angle = ((angle % 360) + 540) % 360 - 180;
        bool isTurned = angle is > 90 or < -90;
        if (isTurned)
        {
            angle += angle > 0 ? -180 : 180;
        }

        GradientShading shading = type switch
        {
            5 or 8 => new PathShading(PathShadeKind.Rectangle, FocusRectangle(properties)),
            6 => new PathShading(PathShadeKind.Shape, FocusRectangle(properties)),
            7 => new LinearShading(Angle.FromDegrees(angle).Normalize(), true),
            _ => new LinearShading(Angle.FromDegrees(angle).Normalize(), null),
        };
        return new GradientFill(Focus(ReadStops(context), properties.GetInt32(PropertyIds.FillFocus, 0), isTurned), shading, null, TileFlip.None, RotatesWithShape(context));
    }

    private static RelativeRect FocusRectangle(OfficeArtProperties properties)
    {
        return new RelativeRect(
            ToRatio(properties.GetInt32(PropertyIds.FillToLeft, 0)),
            ToRatio(properties.GetInt32(PropertyIds.FillToTop, 0)),
            Ratio.One - ToRatio(properties.GetInt32(PropertyIds.FillToRight, 0)),
            Ratio.One - ToRatio(properties.GetInt32(PropertyIds.FillToBottom, 0)));
    }

    private static List<(double Position, ColorSpec Color)> ReadStops(ShapeFormatContext context)
    {
        OfficeArtProperties properties = context.Properties;
        double foreOpacity = properties.GetInt32(PropertyIds.FillOpacity, 0x10000);
        double backOpacity = properties.GetInt32(PropertyIds.FillBackOpacity, 0x10000);
        var stops = new List<(double Position, ColorSpec Color)>();
        if (properties.TryGetArray(PropertyIds.FillShadeColors, ShadeColorSize, out OfficeArtArray colors) && colors.Count > 0)
        {
            double last = 0;
            for (int i = 0; i < colors.Count; i++)
            {
                ReadOnlySpan<byte> entry = colors[i];
                last = Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(entry[4..]) / FixedOne, last, 1);
                ColorSpec color = ColorRefMapper.Map(properties, BinaryPrimitives.ReadUInt32LittleEndian(entry), context.Reporter);
                stops.Add((last, ColorRefMapper.WithOpacity(color, foreOpacity + ((backOpacity - foreOpacity) * last))));
            }

            if (stops.Count > 1)
            {
                return stops;
            }

            stops.Clear();
        }

        stops.Add((0, Fore(context, PropertyIds.FillColor, PropertyIds.FillOpacity)));
        stops.Add((1, Fore(context, PropertyIds.FillBackColor, PropertyIds.FillBackOpacity)));
        return stops;
    }

    // The colors run from the start to the focus and back. The focus is a percentage; a negative one counts from the end and swaps the halves.
    private static GradientStop[] Focus(List<(double Position, ColorSpec Color)> stops, int percent, bool isTurned)
    {
        double focus = Math.Clamp(percent, -100, 100) / 100d;
        double split = focus < 0 ? 1 + focus : focus;
        bool isForwardFirst = focus >= 0;
        if (isTurned && split is > 0 and < 1)
        {
            isForwardFirst = !isForwardFirst;
        }

        var result = new List<GradientStop>(stops.Count * 2);
        if (split > 0)
        {
            AddStops(result, stops, 0, split, isForwardFirst);
        }

        if (split < 1)
        {
            AddStops(result, stops, split, 1, !isForwardFirst);
        }

        return [.. result];
    }

    private static void AddStops(List<GradientStop> result, List<(double Position, ColorSpec Color)> stops, double from, double to, bool isForward)
    {
        for (int i = 0; i < stops.Count; i++)
        {
            (double position, ColorSpec color) = isForward ? stops[i] : stops[stops.Count - 1 - i];
            double place = from + ((isForward ? position : 1 - position) * (to - from));
            var stop = new GradientStop(new Ratio((int)Math.Round(place * Ratio.UnitsPerWhole, MidpointRounding.AwayFromZero)), color);

            // Both halves have the stop at the focus.
            if (result.Count == 0 || result[^1] != stop)
            {
                result.Add(stop);
            }
        }
    }

    /// <summary>Converts a 16.16 fraction (SR-PPT-006).</summary>
    /// <param name="value">The fraction.</param>
    /// <returns>The ratio.</returns>
    internal static Ratio ToRatio(int value)
    {
        return new Ratio((int)Math.Round(value * (double)Ratio.UnitsPerWhole / FixedOne, MidpointRounding.AwayFromZero));
    }
}
