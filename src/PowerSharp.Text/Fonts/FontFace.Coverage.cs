// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Fonts;

/// <summary>The parts of a face that the font index reads (chapter 12 section 4.2, FR-LYT-044).</summary>
public sealed partial class FontFace
{
    /// <summary>
    /// Gets the zero-based index of the face in its font data, the value of <see cref="FontFaceId.FaceIndex"/> without computing
    /// <see cref="Id"/>, which hashes the whole font data.
    /// </summary>
    internal int FaceIndex => _directory.FaceIndex;

    /// <summary>Adds every code point that <see cref="TryGetGlyph(int, out ushort)"/> maps to a glyph to a set, without looking up each code point.</summary>
    /// <param name="builder">The set.</param>
    internal void AddCoverage(CodePointSetBuilder builder)
    {
        _cmap.AddCoverage(builder);
    }
}
