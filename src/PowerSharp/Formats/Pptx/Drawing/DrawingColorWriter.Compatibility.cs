// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Pptx.Drawing;

/// <summary>
/// What a color write does differently for the first edition of ECMA-376 (2006): the preset color tokens (spec 04 section 5.1, SR-CORE-071, FR-CORE-143).
/// </summary>
/// <remarks>
/// <para>
/// <b>Percentages.</b> Nothing is done here for them: the <see cref="PptxXmlWriter"/> of a first-edition write formats every percentage in the integer form, which is the only
/// form of that edition (SR-CORE-002, FR-CORE-275), and Strict gets the percent string from the same writer.
/// </para>
/// <para>
/// <b>Preset tokens.</b> <c>ST_PresetColorVal</c> of the first edition has the plain names and the <c>dk</c>, <c>lt</c> and <c>med</c> abbreviations; the <c>dark</c>, <c>light</c>
/// and <c>medium</c> spellings and the <c>grey</c> spellings came with later editions. In a first-edition write, a preset color that <see cref="PresetColors.IsFirstEditionToken"/>
/// rejects is written as the token of the first edition that has the same RGB value (SR-CORE-071): the abbreviation of the same color when there is one (<c>darkBlue</c> as
/// <c>dkBlue</c>, <c>lightGrey</c> as <c>ltGray</c>), and otherwise the first member of the enumeration, in member order, whose value is the same. The choice does not depend on
/// culture or on anything but the tables. A color that has no first-edition token with its value keeps its own token; no member of the table is in that case. The model keeps the
/// member that was read: only the text that is written changes, and Transitional and Strict write the token of the member as it is (open question 4 of spec 04 for the choice of
/// token of a color created through the API).
/// </para>
/// </remarks>
internal static partial class DrawingColorWriter
{
    // For each member of PresetColor, the member whose token a first-edition write uses: itself when its token is in the first edition.
    private static readonly PresetColor[] s_firstEditionPresets = CreateFirstEditionPresets();

    /// <summary>
    /// Gets the token that a write of the given conformance class gives a preset color: the token of the member, or in a first-edition write the token of the first edition with
    /// the same RGB value when the member's own token is a later one (SR-CORE-071).
    /// </summary>
    /// <param name="conformance">The conformance class of the write.</param>
    /// <param name="preset">A defined preset color; not <see cref="PresetColor.Unknown"/>.</param>
    /// <returns>The schema token.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is <see cref="PresetColor.Unknown"/> or not a defined member.</exception>
    public static string GetPresetToken(OoxmlConformance conformance, PresetColor preset)
    {
        PresetColor member = conformance == OoxmlConformance.Ecma376First ? GetFirstEditionPreset(preset) : preset;
        return PresetColors.GetToken(member);
    }

    /// <summary>
    /// Gets the member of <see cref="PresetColor"/> whose token the first edition of ECMA-376 has for a color: the color itself when its token is in the first edition, otherwise the
    /// member of the first edition with the same RGB value (SR-CORE-071).
    /// </summary>
    /// <param name="preset">A defined preset color; not <see cref="PresetColor.Unknown"/>.</param>
    /// <returns>The member to write.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset"/> is <see cref="PresetColor.Unknown"/> or not a defined member.</exception>
    public static PresetColor GetFirstEditionPreset(PresetColor preset)
    {
        if ((uint)preset >= (uint)s_firstEditionPresets.Length)
        {
            // The same exception as the table raises for a member that has no token.
            _ = PresetColors.GetToken(preset);
        }

        return s_firstEditionPresets[(int)preset];
    }

    private static PresetColor[] CreateFirstEditionPresets()
    {
        var table = new PresetColor[PresetColors.Count];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = FindFirstEditionPreset((PresetColor)i);
        }

        return table;
    }

    private static PresetColor FindFirstEditionPreset(PresetColor preset)
    {
        if (PresetColors.IsFirstEditionToken(preset))
        {
            return preset;
        }

        // The abbreviation or plain name of the same color comes first, then any member of the first edition with the same value.
        PresetColor canonical = PresetColors.GetCanonical(preset);
        for (int i = 0; i < PresetColors.Count; i++)
        {
            var candidate = (PresetColor)i;
            if (PresetColors.IsFirstEditionToken(candidate) && PresetColors.GetCanonical(candidate) == canonical)
            {
                return candidate;
            }
        }

        Rgb24 value = PresetColors.GetRgb(preset);
        for (int i = 0; i < PresetColors.Count; i++)
        {
            var candidate = (PresetColor)i;
            if (PresetColors.IsFirstEditionToken(candidate) && PresetColors.GetRgb(candidate) == value)
            {
                return candidate;
            }
        }

        return preset;
    }
}
