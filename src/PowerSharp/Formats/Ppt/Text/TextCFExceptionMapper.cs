// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>
/// Maps a <see cref="TextCFException"/> to declared run properties (T22.06.04, FR-PPT-099, FR-PPT-100, SR-PPT-032, SR-PPT-033). Only what the mask
/// names becomes a declared value.
/// </summary>
internal static class TextCFExceptionMapper
{
    /// <summary>The name of the preserved record that carries the <c>emboss</c> flag of a run.</summary>
    internal const string EmbossRecordName = "TextCFException.emboss";

    private const int MaxPoints = 4000;
    private const int MaxPosition = 100;
    private const int UnitsPerPercent = 1000;

    // The shadow that PowerPoint 16.0 build 20625 gives text with the shadow flag when it converts a file (measured): 3 points to the lower right.
    private static readonly EffectList s_shadow = new(OuterShadow: new OuterShadow(
        ColorSpec.FromSrgb(0xC0, 0xC0, 0xC0),
        new Length(38_100),
        new Length(38_100),
        new Angle(2_700_000),
        Ratio.One,
        Ratio.One,
        Angle.Zero,
        Angle.Zero,
        RectAlignment.TopLeft,
        RotateWithShape: true));

    /// <summary>Declares the values.</summary>
    /// <param name="source">The values.</param>
    /// <param name="target">The properties that take them.</param>
    /// <param name="context">The context of the load.</param>
    internal static void Apply(in TextCFException source, RunProperties target, TextMappingContext context)
    {
        if (source.Masks == CFMasks.None)
        {
            return;
        }

        target.Bold = source.GetStyle(CFMasks.Bold) ?? target.Bold;
        target.Italic = source.GetStyle(CFMasks.Italic) ?? target.Italic;
        target.Kumimoji = source.GetStyle(CFMasks.Kumi) ?? target.Kumimoji;
        if (source.GetStyle(CFMasks.Underline) is { } underline)
        {
            target.Underline = underline ? TextUnderline.Single : TextUnderline.None;
        }

        if (source.GetStyle(CFMasks.Shadow) is { } shadow)
        {
            target.Effects = shadow ? s_shadow : EffectList.Empty;
        }

        if (source.GetStyle(CFMasks.Emboss) is { } emboss)
        {
            target.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, EmbossRecordName, [emboss ? (byte)1 : (byte)0]));
            if (emboss)
            {
                context.ReportLater(static (report, target) => report.Emboss(target));
            }
        }

        if (source.Has(CFMasks.Typeface) && context.GetTypeface(source.FontRef) is { } latin)
        {
            target.Latin = latin;
        }

        if (source.Has(CFMasks.OldEastAsianTypeface) && context.GetTypeface(source.OldEastAsianFontRef) is { } eastAsian)
        {
            target.EastAsian = eastAsian;
        }

        if (source.Has(CFMasks.SymbolTypeface) && context.GetTypeface(source.SymbolFontRef) is { } symbol)
        {
            target.Symbol = symbol;
        }

        if (source.Has(CFMasks.Size) && source.FontSize > 0)
        {
            target.Size = new Length(Math.Min((int)source.FontSize, MaxPoints) * Length.EmuPerPoint);
        }

        if (source.Has(CFMasks.Color) && context.MapColor(source.Color) is { } color)
        {
            target.Fill = Fill.Solid(color);
        }

        if (source.Has(CFMasks.Position))
        {
            target.Baseline = new Ratio(Math.Clamp((int)source.Position, -MaxPosition, MaxPosition) * UnitsPerPercent);
        }
    }
}
