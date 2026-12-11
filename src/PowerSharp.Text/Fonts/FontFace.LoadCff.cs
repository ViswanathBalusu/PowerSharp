// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Cff;

namespace PowerSharp.Text.Fonts;

public sealed partial class FontFace
{
    /// <summary>
    /// Loads a bare CFF font program, as a PDF embeds it without an sfnt wrapper (<c>FontFile3</c> subtype <c>Type1C</c> for a name-keyed
    /// font, <c>CIDFontType0C</c> for a CID-keyed one; FR-LYT-030). Outlines come from the Type 2 charstrings and advances from their
    /// widths (<c>defaultWidthX</c> and <c>nominalWidthX</c>; <see cref="GetGlyphMetrics"/> rounds them to whole font units), the units
    /// per em from <c>FontMatrix</c>, the ascender and descender from <c>FontBBox</c> (0.8 and -0.2 em, reported with PS1202, when it is
    /// missing). Glyphs are found by <see cref="TryGetGlyphByName"/> (name-keyed fonts), <see cref="TryGetGlyphByCid"/> (the charset of a
    /// CID-keyed font; the glyph ID itself for a name-keyed one) and <see cref="TryGetGlyphByCode"/> (the CFF encoding of a name-keyed
    /// font); the face has no <c>cmap</c> subtable, so <see cref="TryGetGlyph(int, out ushort)"/> finds nothing (FR-LYT-032).
    /// </summary>
    /// <remarks>
    /// The program is wrapped in an OpenType font made of the CFF data and the small tables the CFF data implies (<c>head</c>,
    /// <c>maxp</c>, <c>hhea</c>, <c>OS/2</c>, <c>name</c> and an empty <c>cmap</c>), so <see cref="GetFontProgram"/> returns that font and
    /// <see cref="Id"/> hashes it. Faults of the CFF data are reported with PS1202 when the face is returned, and the program is left as it is.
    /// </remarks>
    /// <param name="cff">The CFF data. It is used in place and must not change while the face lives.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="FontLoadOptions.Default"/>; <see cref="FontLoadOptions.FaceIndex"/> is ignored.</param>
    /// <returns>The face.</returns>
    /// <exception cref="CorruptDocumentException">The data is not a usable CFF font program: a broken header or INDEX, no CharStrings, charstrings of a type other than 2, or a glyph that needs more than <c>Font.MaxCharstringOperations</c> operations (PS1201, reported first).</exception>
    /// <exception cref="DiagnosticAbortedException">The sink of <see cref="FontLoadOptions.Diagnostics"/> aborted the load.</exception>
    public static FontFace LoadCff(ReadOnlyMemory<byte> cff, FontLoadOptions? options = null)
    {
        options ??= FontLoadOptions.Default;
        var reporter = new DiagnosticsReporter(options.Diagnostics ?? DiagnosticsSinks.Null);
        byte[] font = BareCffFace.BuildSfnt(cff, reporter, options.SourceName);
        var source = TableSource.FromMemory(font, reporter, options.SourceName);
        IReadOnlyList<FontFace> faces = Load(source, 0, reporter, options with { Tolerance = FontTolerance.Tolerant });
        if (faces.Count == 0)
        {
            // The wrapper was refused and PS1201 says why; the caller gets the exception a bare program has instead of an empty list.
            FontFaults.ThrowUnusable(reporter, options.SourceName, null, "The CFF font program could not be made into a face.");
        }

        FontFace face = faces[0];
        face.ReadCffTable();
        return face;
    }

    // Reads the CFF table now, so that the faults of the program are reported when the face is made and not on its first glyph.
    private void ReadCffTable()
    {
        _ = _cff.Value;
    }
}
