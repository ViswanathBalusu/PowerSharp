// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Embedding;

/// <summary>Reads what a font allows from its bytes alone (FR-LYT-399).</summary>
public static class EmbeddingPermissionsReader
{
    /// <summary>Reads the embedding permissions (<c>OS/2</c> <c>fsType</c>) of font data.</summary>
    /// <param name="fontData">The font: TTF, OTF, a collection, WOFF, WOFF 2.0 or EOT.</param>
    /// <param name="permissions">The permissions of the first face, or of the face that <paramref name="faceIndex"/> names.</param>
    /// <param name="faceIndex">The index of the face in a collection.</param>
    /// <returns><see langword="false"/> when the data is no font that can be read or has no such face.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="faceIndex"/> is negative.</exception>
    public static bool TryRead(ReadOnlyMemory<byte> fontData, [NotNullWhen(true)] out FontEmbeddingPermissions? permissions, int faceIndex = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(faceIndex);
        IReadOnlyList<FontFace> faces = FontFace.Load(fontData, new FontLoadOptions { FaceIndex = faceIndex });
        permissions = faces.Count > 0 ? faces[0].EmbeddingPermissions : null;
        return faces.Count > 0;
    }
}
