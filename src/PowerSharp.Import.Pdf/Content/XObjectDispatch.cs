// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>What <c>Do</c> paints.</summary>
internal enum PdfXObjectKind : byte
{
    /// <summary>Nothing that can be imported: a missing resource, or a PostScript XObject.</summary>
    None = 0,

    /// <summary>An image.</summary>
    Image,

    /// <summary>A form.</summary>
    Form,
}

/// <summary>Looks up named resources (ISO 32000-2 section 7.8.3) and tells the kinds of XObjects apart (section 8.8, spec 31 FR-IMP-130, FR-IMP-131).</summary>
internal static class XObjectDispatch
{
    /// <summary>Looks up a resource.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="category">The category, for example <c>XObject</c>.</param>
    /// <param name="name">The name.</param>
    /// <returns>The resource as the dictionary has it, usually a reference, or <see langword="null"/> when it is missing or null.</returns>
    public static PdfObject? FindResource(PdfObjectStore store, PdfDictionary resources, ReadOnlySpan<byte> category, PdfName name)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(name);
        PdfObject? value = store.Resolve(resources.Get(category)).AsDictionary()?.Get(name);
        return store.Resolve(value).IsNull ? null : value;
    }

    /// <summary>Finds an XObject.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="name">The name.</param>
    /// <param name="stream">The XObject.</param>
    /// <returns>Its kind. A stream without a subtype that has a bounding box is a form.</returns>
    public static PdfXObjectKind Find(PdfObjectStore store, PdfDictionary resources, PdfName name, out PdfStream? stream)
    {
        ArgumentNullException.ThrowIfNull(store);
        stream = store.Resolve(FindResource(store, resources, "XObject"u8, name)).AsStream();
        if (stream is null)
        {
            return PdfXObjectKind.None;
        }

        return store.Resolve(stream.Dictionary.Get("Subtype"u8)).AsName()?.Text switch
        {
            "Image" => PdfXObjectKind.Image,
            "Form" => PdfXObjectKind.Form,
            null when stream.Dictionary.ContainsKey("BBox"u8) => PdfXObjectKind.Form,
            _ => PdfXObjectKind.None,
        };
    }
}
