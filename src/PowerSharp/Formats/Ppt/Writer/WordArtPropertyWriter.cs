// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>Turns the text of WordArt into the geometry text of a shape: the inverse of <see cref="WordArtMapper"/> (FR-PPT-323).</summary>
/// <remarks>The format has one formatting for all letters, the one of the first run here.</remarks>
internal static class WordArtPropertyWriter
{
    private const double FixedOne = 65536;
    private const double DefaultPoints = 36;

    /// <summary>Writes the text, its formatting and the fill, line and shadow of the letters.</summary>
    /// <param name="target">The properties of the shape.</param>
    /// <param name="body">The text.</param>
    /// <param name="properties">Its properties.</param>
    /// <param name="format">Writes the formatting.</param>
    /// <param name="type">The shape type.</param>
    /// <returns><see langword="false"/> when the text is empty or has fields, so that the shape stays a text box; nothing was written then.</returns>
    internal static bool TryWrite(OfficeArtPropertyWriter target, TextBody body, EffectiveTextBodyProperties properties, FormatPropertyWriter format, ushort type)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(format);
        var text = new StringBuilder();
        Run? first = null;
        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            if (i > 0)
            {
                _ = text.Append('\r');
            }

            foreach (InlineItem item in body.Paragraphs[i].Items)
            {
                switch (item)
                {
                    case Run run:
                        first ??= run;
                        _ = text.Append(run.Text);
                        break;
                    case LineBreak:
                        _ = text.Append(TextValidation.LineTabulation);
                        break;
                    default:
                        return false;
                }
            }
        }

        if (first is null || body.Paragraphs[^1].Items.Count == 0)
        {
            return false;
        }

        EffectiveRunProperties letters = first.GetEffective();
        target.SetString(PropertyIds.GeometryText, text.ToString());
        target.Set(PropertyIds.GeometryTextAlign, ToAlignment(body.Paragraphs[0].GetEffective().Alignment), 1);
        double points = letters.Size.Emu / (double)Length.EmuPerPoint;
        target.Set(PropertyIds.GeometryTextSize, ToFixed(points), ToFixed(DefaultPoints));
        double spacing = points <= 0 ? 0 : letters.Spacing.Emu / (double)Length.EmuPerPoint / points;
        target.Set(PropertyIds.GeometryTextSpacing, ToFixed(1 + (spacing < 0 ? 2 * spacing : spacing)), ToFixed(1));
        if (letters.Latin.Typeface.Length > 0)
        {
            target.SetString(PropertyIds.GeometryTextFont, letters.Latin.Typeface);
        }

        target.SetBoolean(PropertyIds.GeometryTextBooleans, 14, true);
        SetFlag(target, 13, properties.VerticalType is VerticalTextKind.WordArtVertical or VerticalTextKind.WordArtVerticalRtl);
        SetFlag(target, 12, letters.KerningMinSize.Emu > 0);
        SetFlag(target, 7, letters.NormalizeHeight);
        SetFlag(target, 5, letters.Bold);
        SetFlag(target, 4, letters.Italic);
        SetFlag(target, 3, letters.Underline is not TextUnderline.None);
        SetFlag(target, 1, letters.Caps == TextCaps.Small);
        SetFlag(target, 0, letters.Strike is not TextStrike.None);
        format.WriteFill(target, letters.Fill);
        format.WriteLine(target, WrittenLine.From(letters.Outline), type);
        if (letters.Effects is { } effects)
        {
            _ = format.WriteShadow(target, effects);
        }

        return true;
    }

    private static void SetFlag(OfficeArtPropertyWriter target, int bit, bool value)
    {
        if (value)
        {
            target.SetBoolean(PropertyIds.GeometryTextBooleans, bit, true);
        }
    }

    private static int ToAlignment(TextAlignment alignment)
    {
        return alignment switch
        {
            TextAlignment.Center => 1,
            TextAlignment.Right => 3,
            TextAlignment.Left => 2,
            _ => 4,
        };
    }

    private static int ToFixed(double value)
    {
        return (int)Math.Clamp(Math.Round(value * FixedOne, MidpointRounding.AwayFromZero), 0, int.MaxValue);
    }
}
