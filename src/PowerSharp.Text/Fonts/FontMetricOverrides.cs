// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// The metrics a caller supplies for a font program whose own metrics are missing or untrustworthy, such as a subset font embedded in a
/// PDF file whose widths, ascent, descent and name come from the font descriptor and the width array of the PDF (chapter 12 section 3.3,
/// FR-LYT-032). Set it as <see cref="FontLoadOptions.Metrics"/>; every value that is not set leaves the metric the font gives.
/// </summary>
/// <remarks>
/// <para>
/// All lengths are in font units of the face (<see cref="FontFace.UnitsPerEm"/> to the em), the same unit as <see cref="FontMetrics"/> and
/// <see cref="GlyphMetrics"/>. A caller that holds PDF glyph-space values (1000 units to the em) scales them to the face first.
/// </para>
/// <para>
/// <see cref="Advances"/> replaces the horizontal advance of <see cref="FontFace.GetGlyphMetrics"/> (and so of the display-list advance of
/// the face) for the glyph IDs it lists; the side bearing, the bounds and the vertical metrics stay as the font gives them.
/// <see cref="Ascent"/> replaces <see cref="FontMetrics.Ascender"/>, <see cref="FontMetrics.TypoAscender"/> and
/// <see cref="FontMetrics.WinAscent"/>; <see cref="Descent"/> replaces <see cref="FontMetrics.Descender"/>,
/// <see cref="FontMetrics.TypoDescender"/> and <see cref="FontMetrics.WinDescent"/> (which is the distance of the descent below the
/// baseline). <see cref="FamilyName"/> replaces <see cref="FontFace.FamilyName"/> and, with the subfamily name, <see cref="FontFace.FullName"/>;
/// the name records of the font stay as they are. The object is immutable and thread-safe.
/// </para>
/// </remarks>
public sealed class FontMetricOverrides
{
    private readonly FrozenDictionary<ushort, int>? _advances;
    private readonly string? _familyName;

    /// <summary>
    /// Gets the horizontal advance in font units by glyph ID, or <see langword="null"/> (the default) to keep the advances of the font. The
    /// dictionary is copied when it is set; later changes to the caller's dictionary have no effect.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">An advance is negative.</exception>
    public IReadOnlyDictionary<ushort, int>? Advances
    {
        get => _advances;
        init => _advances = Copy(value);
    }

    /// <summary>
    /// Gets the ascent in font units, positive above the baseline, or <see langword="null"/> (the default) to keep the ascent of the font.
    /// </summary>
    public int? Ascent { get; init; }

    /// <summary>
    /// Gets the descent in font units, negative below the baseline as <see cref="FontMetrics.Descender"/> is (a PDF font descriptor states
    /// it the same way), or <see langword="null"/> (the default) to keep the descent of the font.
    /// </summary>
    public int? Descent { get; init; }

    /// <summary>Gets the family name that replaces the one of the font, or <see langword="null"/> (the default) to keep it.</summary>
    /// <exception cref="ArgumentException">The name is empty or white space.</exception>
    public string? FamilyName
    {
        get => _familyName;
        init
        {
            if (value is not null && string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("A family name is not empty.", nameof(value));
            }

            _familyName = value;
        }
    }

    /// <summary>Gets a value indicating whether the object overrides nothing.</summary>
    public bool IsEmpty => _advances is null && Ascent is null && Descent is null && _familyName is null;

    /// <summary>Finds the overriding advance of a glyph.</summary>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="advance">The advance in font units; 0 when the glyph has no override.</param>
    /// <returns><see langword="true"/> when <see cref="Advances"/> lists the glyph.</returns>
    internal bool TryGetAdvance(ushort glyphId, out int advance)
    {
        if (_advances is not null && _advances.TryGetValue(glyphId, out advance))
        {
            return true;
        }

        advance = 0;
        return false;
    }

    private static FrozenDictionary<ushort, int>? Copy(IReadOnlyDictionary<ushort, int>? advances)
    {
        if (advances is null)
        {
            return null;
        }

        var copy = new Dictionary<ushort, int>(advances.Count);
        foreach (KeyValuePair<ushort, int> pair in advances)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(pair.Value, nameof(advances));
            copy[pair.Key] = pair.Value;
        }

        return copy.ToFrozenDictionary();
    }
}
