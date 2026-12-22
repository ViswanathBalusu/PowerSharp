// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.RichText;

// The comparison that lets inserted text join a run beside it (spec 11 section 6.6.2).
public sealed partial class RunProperties
{
    /// <summary>
    /// Tells whether text with these properties and text with <paramref name="other"/> can be one run: every declared value and the preserved
    /// content are equal (spec 11 section 6.7). Hyperlinks are compared by target and action (FR-TXT-193). The proofing marks <c>dirty</c> and
    /// <c>err</c> do not count, because an edit removes them (FR-TXT-212).
    /// </summary>
    /// <param name="other">The other properties.</param>
    /// <param name="ignoreBookmark"><see langword="true"/> to leave out <see cref="Bookmark"/>, which stays on one of the runs.</param>
    /// <returns><see langword="true"/> when they are equal.</returns>
    internal bool DeclaresSameAs(RunProperties other, bool ignoreBookmark = false)
    {
        ArgumentNullException.ThrowIfNull(other);
        return _size == other._size
            && _bold == other._bold
            && _italic == other._italic
            && _underline == other._underline
            && string.Equals(_underlineRawToken, other._underlineRawToken, StringComparison.Ordinal)
            && _strike == other._strike
            && string.Equals(_strikeRawToken, other._strikeRawToken, StringComparison.Ordinal)
            && _caps == other._caps
            && string.Equals(_capsRawToken, other._capsRawToken, StringComparison.Ordinal)
            && _spacing == other._spacing
            && _kerningMinSize == other._kerningMinSize
            && _baseline == other._baseline
            && string.Equals(_language, other._language, StringComparison.Ordinal)
            && string.Equals(_alternateLanguage, other._alternateLanguage, StringComparison.Ordinal)
            && _kumimoji == other._kumimoji
            && _normalizeHeight == other._normalizeHeight
            && _noProof == other._noProof
            && _smartTagClean == other._smartTagClean
            && _smartTagId == other._smartTagId
            && (ignoreBookmark || string.Equals(_bookmark, other._bookmark, StringComparison.Ordinal))
            && Same(_latin, other._latin)
            && Same(_eastAsian, other._eastAsian)
            && Same(_complexScript, other._complexScript)
            && Same(_symbol, other._symbol)
            && Same(_highlight, other._highlight)
            && Same(_clickHyperlink, other._clickHyperlink)
            && Same(_hoverHyperlink, other._hoverHyperlink)
            && _rightToLeft == other._rightToLeft
            && SamePreserved(PreservedOrNull, other.PreservedOrNull);
    }

    private static bool Same<T>(T? left, T? right)
    {
        return EqualityComparer<T?>.Default.Equals(left, right);
    }

    private static bool SamePreserved(PreservedContent? left, PreservedContent? right)
    {
        int count = left?.Count ?? 0;
        if (count != (right?.Count ?? 0))
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            PreservedPayload a = left![i];
            PreservedPayload b = right![i];
            if (a.Anchor != b.Anchor)
            {
                return false;
            }

            if (a.IsSameEntryAs(b))
            {
                continue;
            }

            if (a.Format != b.Format
                || a.Kind != b.Kind
                || !string.Equals(a.NamespaceUri, b.NamespaceUri, StringComparison.Ordinal)
                || !string.Equals(a.LocalName, b.LocalName, StringComparison.Ordinal)
                || !string.Equals(a.Text, b.Text, StringComparison.Ordinal)
                || !a.Data.Span.SequenceEqual(b.Data.Span))
            {
                return false;
            }
        }

        return true;
    }
}
