// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Text;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// Supplies the font face behind a <see cref="FontFaceIdentity"/> when a display list is read back from its text form (PSDL text,
/// docs/formats/psdl-text.md section 5.7, FR-DLS-092) or from its binary form (FR-DLS-086).
/// </summary>
/// <remarks>
/// <para>
/// The text of a display list names a face by its identity only: family, weight, stretch, style, face index and the SHA-256 of the
/// font program. It holds no outlines and no font bytes, so a reader needs a source of faces. A test passes the box-glyph face of
/// <c>PowerSharp.Graphics.Testing</c> or a table of faces that it built; an application passes its font service.
/// </para>
/// <para>
/// The face that <see cref="Resolve"/> returns should have an <see cref="IFontFaceRef.Identity"/> equal to the one that was asked for:
/// glyph runs intern and compare by identity, so a different face makes the list that is read back a different list. The reader does
/// not check this, which lets a caller substitute a face on purpose. An implementation is called from the thread that reads and
/// should not throw for an unknown identity; it returns <see langword="null"/> and the reader reports the error with the position of
/// the definition.
/// </para>
/// </remarks>
public interface IFontFaceResolver
{
    /// <summary>Finds the face with an identity.</summary>
    /// <param name="identity">The identity that the text of the display list gives.</param>
    /// <returns>The face, or <see langword="null"/> when this resolver does not know the identity.</returns>
    IFontFaceRef? Resolve(FontFaceIdentity identity);
}
