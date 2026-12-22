// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Themes;

/// <content>The style matrix (spec 08 section 6.4, FR-THM-141 to FR-THM-145).</content>
public sealed partial class EffectiveTheme
{
    private const int NoFillIndex = 1000;

    /// <summary>Gets the fill that an <c>a:fillRef</c> selects: none for 0 and 1000, a fill style for 1 to 999, a background fill style from 1001.</summary>
    /// <param name="index">The index of the reference.</param>
    /// <param name="placeholderColor">The color of the reference, which <c>phClr</c> takes, or <see langword="null"/>.</param>
    /// <returns>The entry. An index past the end of its list gives the last entry and reports <c>PS0804</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative.</exception>
    public StyleMatrixEntry GetFillStyle(int index, ColorSpec? placeholderColor)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        PreservedPayload? style = null;
        if (index == NoFillIndex)
        {
            ReportStyleIndex("fill", index);
        }
        else if (index > NoFillIndex)
        {
            style = Entry(_formats.BackgroundFillStyles, index - NoFillIndex - 1, "fill", index);
        }
        else if (index > 0)
        {
            style = Entry(_formats.FillStyles, index - 1, "fill", index);
        }

        return new StyleMatrixEntry(style, WithPlaceholderColor(placeholderColor));
    }

    /// <summary>Gets the background that a <c>p:bgRef</c> selects, by the rule of <see cref="GetFillStyle"/> (FR-THM-145).</summary>
    /// <param name="index">The index of the reference.</param>
    /// <param name="placeholderColor">The color of the reference, or <see langword="null"/>.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative.</exception>
    public StyleMatrixEntry GetBackgroundStyle(int index, ColorSpec? placeholderColor)
    {
        return GetFillStyle(index, placeholderColor);
    }

    /// <summary>Gets the line that an <c>a:lnRef</c> selects: none for 0, else the entry <paramref name="index"/> - 1 of the line styles.</summary>
    /// <param name="index">The index of the reference.</param>
    /// <param name="placeholderColor">The color of the reference, or <see langword="null"/>.</param>
    /// <returns>The entry. An index past the end of the list gives the last entry and reports <c>PS0804</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative.</exception>
    public StyleMatrixEntry GetLineStyle(int index, ColorSpec? placeholderColor)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        PreservedPayload? style = index == 0 ? null : Entry(_formats.LineStyles, index - 1, "line", index);
        return new StyleMatrixEntry(style, WithPlaceholderColor(placeholderColor));
    }

    /// <summary>Gets the effects that an <c>a:effectRef</c> selects: none for 0, else the entry <paramref name="index"/> - 1 of the effect styles.</summary>
    /// <param name="index">The index of the reference.</param>
    /// <param name="placeholderColor">The color of the reference, or <see langword="null"/>.</param>
    /// <returns>The entry. An index past the end of the list gives the last entry and reports <c>PS0804</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is negative.</exception>
    public StyleMatrixEntry GetEffectStyle(int index, ColorSpec? placeholderColor)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        PreservedPayload? style = index == 0 ? null : Entry(_formats.EffectStyles, index - 1, "effect", index);
        return new StyleMatrixEntry(style, WithPlaceholderColor(placeholderColor));
    }

    // The shape-style level of the text chain of a shape (FR-THM-144, FR-TXT-136): null for a shape without a style.
    internal static ShapeFontDefaults? GetFontDefaults(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        var style = ShapeStyleReference.Of(shape);
        if (style is null)
        {
            return null;
        }

        FontReference font = style.Font;
        return font.Collection switch
        {
            ThemeFontCollectionIndex.Major => new ShapeFontDefaults(ThemeFontRef.MajorLatin, ThemeFontRef.MajorEastAsian, ThemeFontRef.MajorComplexScript, font.Color),
            ThemeFontCollectionIndex.Minor => new ShapeFontDefaults(ThemeFontRef.MinorLatin, ThemeFontRef.MinorEastAsian, ThemeFontRef.MinorComplexScript, font.Color),
            _ => new ShapeFontDefaults(null, null, null, font.Color),
        };
    }

    // A list shorter than the index gives its last entry; an empty one, which only a damaged file has, gives nothing.
    private PreservedPayload? Entry(IReadOnlyList<PreservedPayload> list, int position, string listName, int index)
    {
        if (position < list.Count)
        {
            return list[position];
        }

        ReportStyleIndex(listName, index);
        return list.Count == 0 ? null : list[^1];
    }

    private void ReportStyleIndex(string listName, int index)
    {
        Reporter?.Report(
            DiagnosticDescriptors.StyleIndexOutOfRange,
            deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"PS0804 {listName} {index}"));
    }
}

// The theme fonts and the color that a shape style gives the text of its shape; no fonts for the collection "none".
internal readonly record struct ShapeFontDefaults(ThemeFontRef? Latin, ThemeFontRef? EastAsian, ThemeFontRef? ComplexScript, ColorSpec? Color);
