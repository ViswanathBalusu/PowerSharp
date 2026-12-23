// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Import.Pdf.Content;

namespace PowerSharp.Import.Pdf.Text;

/// <summary>
/// Replaces the text of glyphs by the <c>/ActualText</c> of the marked-content sequence around them (ISO 32000-2 section 14.9.4, spec 31 FR-IMP-224). The first visible
/// glyph of a sequence takes the whole text and the others have none, also when they belong to other marks.
/// </summary>
internal sealed class MarkedText
{
    private readonly HashSet<MarkedContentScope> _taken = [];

    /// <summary>Forgets the sequences of the last page.</summary>
    public void Clear()
    {
        _taken.Clear();
    }

    /// <summary>Gets the text that replaces that of the next glyph.</summary>
    /// <param name="scope">The marked-content sequence of the glyph, or <see langword="null"/>.</param>
    /// <returns>The text, empty after the first glyph of the sequence; or <see langword="null"/> when nothing is replaced.</returns>
    public string? Take(MarkedContentScope? scope)
    {
        // The outermost text replaces everything inside, texts of inner sequences too.
        MarkedContentScope? owner = null;
        for (; scope is not null; scope = scope.Parent)
        {
            owner = scope.ActualText is null ? owner : scope;
        }

        return owner is null ? null : _taken.Add(owner) ? owner.ActualText : string.Empty;
    }
}
