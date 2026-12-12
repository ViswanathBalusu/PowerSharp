// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// Reads the text form of a display list (docs/formats/psdl-text.md, FR-DLS-092) and builds the list through the display-list builder, so
/// every rule of the builder applies to the text: finite values, balanced scopes, valid IDs, stop normalization and interning. The reader
/// accepts a superset of the canonical text that <see cref="DisplayListTextWriter"/> writes; for a list that the writer can write,
/// <c>Read(ToText(list))</c> written again gives the same text.
/// </summary>
/// <remarks>
/// The text is a debugging, test and diagnostic format. The reader is for trusted and for damaged text alike: it reads the text by index
/// only, checks the length of the text against the input limit before it allocates anything for it, and reports the first problem with the
/// line and the column of its token as a <see cref="DisplayListTextException"/>. The reader does no I/O and starts no process.
/// </remarks>
public static class DisplayListTextReader
{
    /// <summary>Reads a display list from its text form.</summary>
    /// <param name="text">The text, starting with the line <c>psdl-text 1</c>. A leading byte order mark is ignored.</param>
    /// <param name="faceResolver">
    /// Supplies the font face of every <c>Face</c> definition by its identity. It may be <see langword="null"/> for a text without glyph runs;
    /// a text with a <c>Face</c> definition and no resolver is an error.
    /// </param>
    /// <param name="blobLookup">
    /// Maps the name of a blob reference <c>@name</c> (without the <c>@</c>) to the identity of the blob, or returns <see langword="null"/>
    /// for an unknown name. It may be <see langword="null"/> for a text that refers to blobs by digest only.
    /// </param>
    /// <param name="diagnostics">The reporter that the builder reports to, or <see langword="null"/> for none.</param>
    /// <param name="limits">The resource limits that the builder keeps, or <see langword="null"/> for <see cref="ResourceLimits.Server"/>.</param>
    /// <param name="contentLookup">
    /// Supplies the bytes of the associated content of a structure tag by their SHA-256: the canonical text lists an item by its media type, its
    /// length and its digest only (<c>content "application/mathml+xml" length 214 sha256:...</c>), so a text in canonical form needs the lookup.
    /// It returns <see langword="null"/> for an unknown digest; the bytes it returns must have the stated length and digest. It may be
    /// <see langword="null"/> for a text whose items carry their bytes (<c>text "..."</c> or <c>hex:...</c>, which hand-written scenes use).
    /// </param>
    /// <returns>The display list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="DisplayListTextException">
    /// The text is not valid: a syntax error, a name that is not defined, a font face, blob or associated content that the caller does not know, or a value that
    /// the builder or a resource type rejects. The exception names the line and the column.
    /// </exception>
    /// <exception cref="DiagnosticAbortedException">The <paramref name="diagnostics"/> reporter aborted the read.</exception>
    public static DisplayList Read(
        string text,
        IFontFaceResolver? faceResolver = null,
        Func<string, BlobId?>? blobLookup = null,
        DiagnosticsReporter? diagnostics = null,
        ResourceLimits? limits = null,
        Func<BlobId, ReadOnlyMemory<byte>?>? contentLookup = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new PsdlTextInterpreter(text, faceResolver, blobLookup, diagnostics, limits, contentLookup).Read();
    }
}
