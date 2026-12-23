// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>Maps the Geometry Text properties to a text shape with a text warp (FR-PPT-146, T22.10.05).</summary>
/// <remarks>
/// The letters of WordArt carry the fill, the line and the shadow of the shape, as in the PPTX files that PowerPoint makes of it, and the shape
/// itself has none. The sizes and spacings follow its conversion.
/// </remarks>
internal static class WordArtMapper
{
    private const double PointsPerFixed = 1 / 65536d;
    private const int DefaultSize = 36 << 16;

    // PowerPoint writes a kerning limit of a tenth of a point for text with kerning.
    private const int KerningLimit = 1270;

    /// <summary>Tells whether a shape is WordArt.</summary>
    /// <param name="shapeType">The value of <c>MSOSPT</c>.</param>
    /// <param name="properties">The property tables.</param>
    /// <returns><see langword="true"/> when its type is one of WordArt, or it has geometry text that is turned on.</returns>
    internal static bool IsWordArt(ushort shapeType, OfficeArtProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        bool? isOn = properties.GetBoolean(PropertyIds.GeometryTextBooleans, 14);
        return MsosptMap.Get(shapeType).Kind == MsosptKind.WordArt
            ? isOn != false
            : isOn == true && !string.IsNullOrEmpty(properties.GetString(PropertyIds.GeometryText));
    }

    /// <summary>Puts the text into a shape.</summary>
    /// <param name="context">The shape.</param>
    /// <param name="target">The text of the shape.</param>
    /// <param name="fill">The fill of the letters.</param>
    /// <param name="line">The line of the letters.</param>
    /// <param name="effects">The effects of the letters.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    internal static void Apply(ShapeFormatContext context, TextBody target, Fill? fill, LineProperties? line, EffectList? effects, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(target);
        OfficeArtProperties properties = context.Properties;
        ApplyFrame(context, target.Properties, width, height);
        string text = properties.GetString(PropertyIds.GeometryText) ?? string.Empty;
        TextAlignment? alignment = properties.GetUInt32(PropertyIds.GeometryTextAlign, 1) switch
        {
            2 => null,
            3 => TextAlignment.Right,
            4 or 5 => TextAlignment.Distributed,
            _ => TextAlignment.Center,
        };

        // A carriage return ends a paragraph, also the last one.
        string[] paragraphs = text.Replace("\r\n", "\r", StringComparison.Ordinal).Replace('\n', '\r').TrimEnd('\0').Split('\r');
        int count = paragraphs.Length > 1 && paragraphs[^1].Length == 0 ? paragraphs.Length - 1 : paragraphs.Length;
        for (int i = 0; i < count; i++)
        {
            // New text has one empty paragraph.
            Paragraph paragraph = i == 0 ? target.Paragraphs[0] : target.AddParagraph();
            if (alignment is not null)
            {
                paragraph.Properties.Alignment = alignment;
            }

            string[] lines = paragraphs[i].Split(TextValidation.LineTabulation, TextValidation.LineSeparator);
            for (int j = 0; j < lines.Length; j++)
            {
                if (j > 0)
                {
                    _ = paragraph.AppendLineBreak(CreateRunProperties(properties, fill, line, effects));
                }

                if (lines[j].Length > 0)
                {
                    _ = paragraph.AppendRun(TextBodyFiller.ToRunText(lines[j]), CreateRunProperties(properties, fill, line, effects));
                }
            }
        }
    }

    /// <summary>Converts <c>gtextSpacing</c>, a factor of the letter widths, to the spacing between letters.</summary>
    /// <param name="factor">The factor in 16.16.</param>
    /// <param name="size">The size of the letters in points.</param>
    /// <returns>The spacing in points: the factor less 1 times the size, and half of that when the letters move together.</returns>
    internal static double ToSpacing(int factor, double size)
    {
        double excess = (factor * PointsPerFixed) - 1;
        return excess * size * (excess < 0 ? 0.5 : 1);
    }

    private static void ApplyFrame(ShapeFormatContext context, TextBodyProperties target, double width, double height)
    {
        OfficeArtProperties properties = context.Properties;
        target.Wrap = TextWrapping.None;
        target.FromWordArt = true;
        if (properties.GetBoolean(PropertyIds.GeometryTextBooleans, 13) == true)
        {
            target.VerticalType = VerticalTextKind.WordArtVertical;
        }

        if (MsosptMap.Get(context.ShapeType).Warp is TextWarpPreset warp)
        {
            long[] values = AdjustValueMap.Convert(context.ShapeType, number => properties.TryGet((ushort)(PropertyIds.AdjustValue + number - 1), out uint value) ? (int)value : null, width, height);
            target.Warp = new TextWarp(warp, AdjustValueMap.ToGuides(context.ShapeType, values));
        }
    }

    private static RunProperties CreateRunProperties(OfficeArtProperties properties, Fill? fill, LineProperties? line, EffectList? effects)
    {
        double size = Math.Clamp(Math.Round(properties.GetInt32(PropertyIds.GeometryTextSize, DefaultSize) * PointsPerFixed * 100) / 100, 1, 4000);
        var run = new RunProperties
        {
            Size = Length.FromPoints(size),
            Bold = Flag(properties, 5),
            Italic = Flag(properties, 4),
            Underline = Flag(properties, 3) is true ? TextUnderline.Single : null,
            Strike = Flag(properties, 0) is true ? TextStrike.Single : null,
            Caps = Flag(properties, 1) is true ? TextCaps.Small : null,
            NormalizeHeight = Flag(properties, 7),
            KerningMinSize = Flag(properties, 12) is true ? new Length(KerningLimit) : null,
            Fill = fill,
            Outline = line,
            Effects = effects,
        };
        double spacing = Math.Round(ToSpacing(properties.GetInt32(PropertyIds.GeometryTextSpacing, 0x10000), size) * 100) / 100;
        if (spacing != 0)
        {
            run.Spacing = Length.FromPoints(Math.Clamp(spacing, -4000, 4000));
        }

        if (properties.GetString(PropertyIds.GeometryTextFont)?.TrimEnd('\0') is { Length: > 0 } font)
        {
            run.Latin = new TextFont(font);
        }

        return run;
    }

    private static bool? Flag(OfficeArtProperties properties, int bit)
    {
        return properties.GetBoolean(PropertyIds.GeometryTextBooleans, bit) == true ? true : null;
    }
}
