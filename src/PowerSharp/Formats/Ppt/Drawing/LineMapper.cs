// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>Maps the Line Style properties to lines through table 5.5 of spec chapter 22 (FR-PPT-142, SR-PPT-052, T22.09.03).</summary>
internal static class LineMapper
{
    private static readonly PresetLineDash[] s_dashes =
    [
        PresetLineDash.Solid,
        PresetLineDash.SystemDash,
        PresetLineDash.SystemDot,
        PresetLineDash.SystemDashDot,
        PresetLineDash.SystemDashDotDot,
        PresetLineDash.Dot,
        PresetLineDash.Dash,
        PresetLineDash.LargeDash,
        PresetLineDash.DashDot,
        PresetLineDash.LargeDashDot,
        PresetLineDash.LargeDashDotDot,
    ];

    private static readonly CompoundLine[] s_compounds = [CompoundLine.Single, CompoundLine.Double, CompoundLine.ThickThin, CompoundLine.ThinThick, CompoundLine.Triple];

    private static readonly LineCap[] s_caps = [LineCap.Round, LineCap.Square, LineCap.Flat];

    private static readonly LineEndType[] s_ends =
        [LineEndType.None, LineEndType.Triangle, LineEndType.Stealth, LineEndType.Diamond, LineEndType.Oval, LineEndType.Arrow];

    private static readonly LineEndSize[] s_sizes = [LineEndSize.Small, LineEndSize.Medium, LineEndSize.Large];

    /// <summary>Gives the number of a dash preset, for the writer.</summary>
    /// <param name="value">The preset.</param>
    /// <returns>The <c>MSOLINEDASHING</c>.</returns>
    internal static int FromDash(PresetLineDash value)
    {
        return Math.Max(Array.IndexOf(s_dashes, value), 0);
    }

    /// <summary>Gives the number of a compound line, for the writer.</summary>
    /// <param name="value">The compound line.</param>
    /// <returns>The <c>MSOLINESTYLE</c>.</returns>
    internal static int FromCompound(CompoundLine value)
    {
        return Math.Max(Array.IndexOf(s_compounds, value), 0);
    }

    /// <summary>Gives the number of a line cap, for the writer.</summary>
    /// <param name="value">The cap.</param>
    /// <returns>The <c>MSOLINECAP</c>.</returns>
    internal static int FromCap(LineCap value)
    {
        return Math.Max(Array.IndexOf(s_caps, value), 0);
    }

    /// <summary>Gives the number of an arrowhead, for the writer.</summary>
    /// <param name="value">The arrowhead.</param>
    /// <returns>The <c>MSOLINEEND</c>.</returns>
    internal static int FromEnd(LineEndType value)
    {
        return Math.Max(Array.IndexOf(s_ends, value), 0);
    }

    /// <summary>Gives the number of the width or length of an arrowhead, for the writer.</summary>
    /// <param name="value">The size.</param>
    /// <returns>The <c>MSOLINEENDWIDTH</c> or <c>MSOLINEENDLENGTH</c>.</returns>
    internal static int FromSize(LineEndSize value)
    {
        return Array.IndexOf(s_sizes, value) is >= 0 and int index ? index : 1;
    }

    /// <summary>Maps the line of a shape.</summary>
    /// <param name="context">The shape.</param>
    /// <returns>The line; <see langword="null"/> when the shape declares none.</returns>
    internal static LineProperties? Map(ShapeFormatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        OfficeArtProperties properties = context.Properties;
        bool? isOn = properties.GetBoolean(PropertyIds.LineBooleans, 3);
        if (isOn == false)
        {
            return new LineProperties(fill: Fill.None);
        }

        if (context.IsPlaceholder ? isOn is null : isOn is null && !DrawingDefaults.HasLine(context.ShapeType))
        {
            return null;
        }

        // A placeholder declares what its own table has; every other shape has the defaults of the format too.
        bool isComplete = !context.IsPlaceholder;
        Length? width = isComplete || properties.Has(PropertyIds.LineWidth)
            ? new Length(Math.Clamp(properties.GetInt32(PropertyIds.LineWidth, DrawingDefaults.LineWidth), 0, LineProperties.MaxWidth.Emu))
            : null;
        Fill? fill = isComplete || properties.Has(PropertyIds.LineColor) || properties.Has(PropertyIds.LineType) ? MapFill(context) : null;
        LineJoin? join = properties.TryGet(PropertyIds.LineJoinStyle, out uint style)
            ? MapJoin(properties, style)
            : isComplete ? DrawingDefaults.GetJoin(context.ShapeType) : null;
        if (properties.GetBoolean(PropertyIds.ThreeDObjectBooleans, 3) == true
            && (properties.GetBoolean(PropertyIds.FillBooleans, 4) ?? DrawingDefaults.IsFilled(context.ShapeType)))
        {
            // The faces of an extruded shape have no outline; PowerPoint keeps the other line settings and leaves the fill of the line out.
            fill = null;
        }

        return new LineProperties(
            width,
            Find(properties, PropertyIds.LineEndCapStyle, s_caps),
            Find(properties, PropertyIds.LineStyle, s_compounds),
            null,
            fill,
            Find(properties, PropertyIds.LineDashing, s_dashes) is PresetLineDash dash ? LineDash.Preset(dash) : null,
            join,
            MapEnd(properties, PropertyIds.LineStartArrowhead, PropertyIds.LineStartArrowWidth, PropertyIds.LineStartArrowLength),
            MapEnd(properties, PropertyIds.LineEndArrowhead, PropertyIds.LineEndArrowWidth, PropertyIds.LineEndArrowLength));
    }

    private static T? Find<T>(OfficeArtProperties properties, ushort property, T[] values)
        where T : struct
    {
        return properties.TryGet(property, out uint value) && value < (uint)values.Length ? values[value] : null;
    }

    private static Fill MapFill(ShapeFormatContext context)
    {
        OfficeArtProperties properties = context.Properties;
        ColorSpec color = ColorRefMapper.WithOpacity(ColorRefMapper.Map(properties, PropertyIds.LineColor, 0, context.Reporter), properties.GetInt32(PropertyIds.LineOpacity, 0x10000));
        if (properties.GetUInt32(PropertyIds.LineType, 0) != 1)
        {
            return Fill.Solid(color);
        }

        // A line of the model has no picture, so a bitmap that is no preset pattern gives the color.
        ColorSpec back = ColorRefMapper.Map(properties, PropertyIds.LineBackColor, ColorRefMapper.White, context.Reporter);
        return FillMapper.MapPattern(context, PropertyIds.LineFillBlip, color, back) is PatternFill pattern ? pattern : Fill.Solid(color);
    }

    private static LineJoin MapJoin(OfficeArtProperties properties, uint style)
    {
        return style switch
        {
            0 => LineJoin.Bevel,
            1 => LineJoin.Miter(new Ratio((int)Math.Clamp(Math.Round(Math.Max(properties.GetInt32(PropertyIds.LineMiterLimit, 8 << 16), 0) * (double)Ratio.UnitsPerWhole / 0x10000), 0, int.MaxValue))),
            _ => LineJoin.Round,
        };
    }

    // An arrowhead that the table does not know is none, as PowerPoint reads it.
    private static LineEnd? MapEnd(OfficeArtProperties properties, ushort type, ushort width, ushort length)
    {
        if (!properties.TryGet(type, out uint value))
        {
            return null;
        }

        LineEndType end = value < (uint)s_ends.Length ? s_ends[value] : LineEndType.None;
        return end == LineEndType.None
            ? new LineEnd(end)
            : new LineEnd(end, Find(properties, width, s_sizes) ?? LineEndSize.Medium, Find(properties, length, s_sizes) ?? LineEndSize.Medium);
    }
}
