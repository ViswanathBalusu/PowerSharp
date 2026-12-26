// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Odf.Media;

/// <summary>
/// Registers the fonts that a document carries (FR-ODP-258, T23.10.05): the faces of one family become one embedded font with up to four styles. The data is
/// not decoded here; the font engine does that when a text uses the font.
/// </summary>
internal static class OdfFontReader
{
    private const int BoldWeight = 600;

    /// <summary>Registers the embedded fonts of a document.</summary>
    /// <param name="document">The context of the document, after both font declarations are in its index.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public static void Read(OdfReadContext document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Content is not { } content)
        {
            return;
        }

        var families = new List<(OdfFontFace Face, IBlobSource?[] Styles)>();
        foreach (OdfFontFace face in document.Index.FontFaces.Faces)
        {
            foreach (OdfFontFaceSource source in face.Sources)
            {
                if (string.IsNullOrWhiteSpace(source.Href))
                {
                    continue;
                }

                string href = source.Href.Trim();
                if (!content.TryGetFile(href, out BlobId id, out _))
                {
                    // A font outside the document is not fetched; the text falls back like for any font that is not there.
                    if (OdfDocumentContent.GetExternalTarget(content, href) is null)
                    {
                        document.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, deduplicationKey: "odf.font:" + href);
                    }

                    continue;
                }

                int index = families.FindIndex(family => string.Equals(family.Face.Typeface, face.Typeface, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    index = families.Count;
                    families.Add((face, new IBlobSource?[4]));
                }

                families[index].Styles[StyleOf(face)] ??= document.Presentation.Blobs.Get(id);
                break;
            }
        }

        foreach ((OdfFontFace face, IBlobSource?[] styles) in families)
        {
            document.Presentation.Fonts.LoadEmbeddedFont(new EmbeddedFont(face.ToTypeface().ToTextFont(), styles[0], styles[1], styles[2], styles[3]));
        }
    }

    // 0 regular, 1 bold, 2 italic, 3 bold italic.
    private static int StyleOf(OdfFontFace face)
    {
        bool bold = face.Weight is { } weight && (weight is "bold" or "bolder" || (OdfNumber.TryParseInt32(weight, out int value) && value >= BoldWeight));
        bool italic = face.FontStyle is "italic" or "oblique";
        return (bold ? 1 : 0) + (italic ? 2 : 0);
    }
}
