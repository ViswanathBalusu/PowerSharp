// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Paint;

/// <summary>The attributes of a transparency group (ISO 32000-2 table 145).</summary>
/// <param name="ColorSpace">The entry <c>/CS</c>, or <see langword="null"/>. Groups are blended in sRGB whatever it says; it is the space of the backdrop of a soft mask.</param>
/// <param name="IsIsolated">Whether the group is blended without what is behind it.</param>
/// <param name="IsKnockout">Whether each element of the group replaces the ones before it.</param>
internal sealed record PdfTransparencyGroup(PdfObject? ColorSpace, bool IsIsolated, bool IsKnockout);

/// <summary>
/// A form XObject (ISO 32000-2 section 8.10, spec 31 FR-IMP-245). A reference XObject (<c>/Ref</c>) is a form too, and its own content is the proxy that is shown.
/// </summary>
/// <param name="Stream">The stream.</param>
/// <param name="Matrix">The matrix from the space of the form to that of the content that paints it.</param>
/// <param name="Box">The box that clips the form, or <see langword="null"/> when there is no valid one.</param>
/// <param name="Resources">Its resources, or those of the content that paints it when it has none.</param>
/// <param name="Group">The transparency group that it is, or <see langword="null"/>.</param>
internal sealed record PdfFormXObject(PdfStream Stream, PdfMatrix Matrix, PdfRectangle? Box, PdfDictionary Resources, PdfTransparencyGroup? Group)
{
    /// <summary>Reads a form.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="parent">The resources of the content that paints it.</param>
    /// <param name="store">The store of the document.</param>
    /// <returns>The form.</returns>
    public static PdfFormXObject Read(PdfStream stream, PdfDictionary parent, PdfObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(store);
        PdfDictionary dictionary = stream.Dictionary;
        return new PdfFormXObject(
            stream, PdfMatrix.Read(dictionary.Get("Matrix"u8), store.Resolve) ?? PdfMatrix.Identity, PdfRectangle.Read(dictionary.Get("BBox"u8), store.Resolve),
            store.Resolve(dictionary.Get("Resources"u8)).AsDictionary() ?? parent, ReadGroup(store.Resolve(dictionary.Get("Group"u8)).AsDictionary(), store));
    }

    private static PdfTransparencyGroup? ReadGroup(PdfDictionary? group, PdfObjectStore store)
    {
        // Transparency is the only subtype that the standard knows (section 8.10.3).
        return group is null || store.Resolve(group.Get("S"u8)).AsName()?.Equals("Transparency"u8) != true
            ? null
            : new PdfTransparencyGroup(
                group.Get("CS"u8), store.Resolve(group.Get("I"u8)).AsBoolean() == true, store.Resolve(group.Get("K"u8)).AsBoolean() == true);
    }
}
