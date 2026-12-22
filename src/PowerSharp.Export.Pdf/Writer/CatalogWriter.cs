// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>How a viewer shows the document when it opens (<c>/PageMode</c>, ISO 32000-2 section 7.7.2).</summary>
internal enum CatalogPageMode
{
    /// <summary>The key is left out and the viewer decides.</summary>
    Unspecified = 0,

    /// <summary><c>/UseNone</c>: neither the outline nor thumbnails are shown.</summary>
    UseNone,

    /// <summary><c>/UseOutlines</c>: the document outline is shown.</summary>
    UseOutlines,

    /// <summary><c>/FullScreen</c>: full-screen mode, with no menu bar and no controls.</summary>
    FullScreen,
}

/// <summary>
/// What the catalog refers to (spec 27 FR-PDF-041, SR-PDF-001). Every part is optional and is written only when it is set; the catalog's
/// own <c>/Type</c> and <c>/Pages</c> are always written. Object numbers are the numbers of objects that the caller writes itself.
/// </summary>
internal sealed record PdfCatalogEntries
{
    /// <summary>Gets the object number of the outline root, or 0 for none.</summary>
    public int Outlines { get; init; }

    /// <summary>Gets the object number of the page that <c>/OpenAction</c> shows whole, or 0 for none.</summary>
    public int OpenAction { get; init; }

    /// <summary>Gets whether <c>/PageLayout /SinglePage</c> is written.</summary>
    public bool SinglePage { get; init; }

    /// <summary>Gets the page mode; <see cref="CatalogPageMode.Unspecified"/> leaves the key out.</summary>
    public CatalogPageMode PageMode { get; init; }

    /// <summary>Gets the object number of the page-label number tree, or 0 for none.</summary>
    public int PageLabels { get; init; }

    /// <summary>Gets the object number of the destinations name tree for <c>/Names /Dests</c>, or 0 for none.</summary>
    public int NamedDestinations { get; init; }

    /// <summary>Gets the object number of the embedded-files name tree for <c>/Names /EmbeddedFiles</c>, or 0 for none.</summary>
    public int EmbeddedFiles { get; init; }

    /// <summary>Gets the object number of the XMP metadata stream, or 0 for none.</summary>
    public int Metadata { get; init; }

    /// <summary>Gets the object numbers of the output intents for <c>/OutputIntents</c>, or empty for none.</summary>
    public ReadOnlyMemory<int> OutputIntents { get; init; }

    /// <summary>Gets the object number of the structure tree root, or 0 for none.</summary>
    public int StructTreeRoot { get; init; }

    /// <summary>Gets a value that tells whether to write <c>/MarkInfo &lt;&lt; /Marked true &gt;&gt;</c>.</summary>
    public bool Marked { get; init; }

    /// <summary>Gets the document language as a BCP 47 tag for <c>/Lang</c>, or <see langword="null"/> or empty for none.</summary>
    public string? Language { get; init; }

    /// <summary>Gets a value that tells whether to write <c>/ViewerPreferences &lt;&lt; /DisplayDocTitle true &gt;&gt;</c>.</summary>
    public bool DisplayDocTitle { get; init; }

    /// <summary>Gets the object numbers of the document-level associated files for <c>/AF</c>, or empty for none.</summary>
    public ReadOnlyMemory<int> AssociatedFiles { get; init; }

    /// <summary>Gets the object number of the interactive form with the signature field, or 0 for none.</summary>
    public int AcroForm { get; init; }

    /// <summary>
    /// Gets the Adobe extension level for <c>/Extensions &lt;&lt; /ADBE &lt;&lt; /BaseVersion /1.7 /ExtensionLevel n &gt;&gt; &gt;&gt;</c>, which AES-256 with
    /// PDF 1.7 needs (8, or 3 for the superseded revision 5), or 0 for none.
    /// </summary>
    public int AdobeExtensionLevel { get; init; }

    /// <summary>Gets the object number of the document security store for PAdES B-LT, or 0 for none.</summary>
    public int DocumentSecurityStore { get; init; }
}

/// <summary>
/// Writes the document catalog as object 1 (spec 27 FR-PDF-041, SR-PDF-001): <c>/Type /Catalog</c> and <c>/Pages 2 0 R</c>, then
/// <c>/Outlines</c>, <c>/PageMode</c>, <c>/PageLabels</c>, <c>/Names</c>, <c>/Metadata</c>, <c>/OutputIntents</c>, <c>/StructTreeRoot</c>,
/// <c>/MarkInfo</c>, <c>/Lang</c>, <c>/ViewerPreferences</c>, <c>/AF</c>, <c>/AcroForm</c>, <c>/Extensions</c> and <c>/DSS</c>, each only when used.
/// </summary>
/// <remarks>
/// The catalog is written last of the deferred objects (FR-PDF-040), once everything it refers to has an object number. <c>/Names</c> is a
/// direct dictionary with the trees that exist. No <c>/Version</c> key is written: the header carries the version (FR-PDF-020). The catalog
/// is not a stream, so in a file with object streams it goes through the <see cref="ObjectStreamPacker"/> (FR-PDF-027).
/// </remarks>
internal static class CatalogWriter
{
    /// <summary>Writes object 1.</summary>
    /// <param name="objects">The object layer; object 1 must not be written yet and no object may be open.</param>
    /// <param name="catalog">What the catalog refers to.</param>
    /// <param name="packer">The packer over the same object layer through which the catalog is written, or <see langword="null"/> to write it as a top-level object.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> or <paramref name="catalog"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfCatalogEntries.PageMode"/> is not a defined value, or an object number or the extension level is negative.</exception>
    public static void Write(PdfObjectWriter objects, PdfCatalogEntries catalog, ObjectStreamPacker? packer = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(catalog);
        Validate(catalog);

        PdfValueWriter values = packer is null
            ? objects.BeginObject(PdfObjectWriter.CatalogObjectNumber)
            : packer.BeginObject(PdfObjectWriter.CatalogObjectNumber);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Catalog"u8);
        values.WriteName("Pages"u8);
        values.WriteReference(PdfObjectWriter.PageTreeRootObjectNumber);

        WriteReferenceEntry(values, "Outlines"u8, catalog.Outlines);

        string? pageMode = catalog.PageMode switch
        {
            CatalogPageMode.UseNone => "UseNone",
            CatalogPageMode.UseOutlines => "UseOutlines",
            CatalogPageMode.FullScreen => "FullScreen",
            _ => null,
        };
        if (pageMode is not null)
        {
            values.WriteName("PageMode"u8);
            values.WriteName(pageMode);
        }

        if (catalog.SinglePage)
        {
            values.WriteName("PageLayout"u8);
            values.WriteName("SinglePage"u8);
        }

        if (catalog.OpenAction != 0)
        {
            values.WriteName("OpenAction"u8);
            values.BeginArray();
            values.WriteReference(catalog.OpenAction);
            values.WriteName("Fit"u8);
            values.EndArray();
        }

        WriteReferenceEntry(values, "PageLabels"u8, catalog.PageLabels);

        if (catalog.NamedDestinations != 0 || catalog.EmbeddedFiles != 0)
        {
            values.WriteName("Names"u8);
            values.BeginDictionary();
            WriteReferenceEntry(values, "Dests"u8, catalog.NamedDestinations);
            WriteReferenceEntry(values, "EmbeddedFiles"u8, catalog.EmbeddedFiles);
            values.EndDictionary();
        }

        WriteReferenceEntry(values, "Metadata"u8, catalog.Metadata);
        WriteReferenceArrayEntry(values, "OutputIntents"u8, catalog.OutputIntents.Span);
        WriteReferenceEntry(values, "StructTreeRoot"u8, catalog.StructTreeRoot);

        if (catalog.Marked)
        {
            values.WriteName("MarkInfo"u8);
            values.BeginDictionary();
            values.WriteName("Marked"u8);
            values.WriteBoolean(true);
            values.EndDictionary();
        }

        if (!string.IsNullOrEmpty(catalog.Language))
        {
            values.WriteName("Lang"u8);
            values.WriteTextString(catalog.Language);
        }

        if (catalog.DisplayDocTitle)
        {
            values.WriteName("ViewerPreferences"u8);
            values.BeginDictionary();
            values.WriteName("DisplayDocTitle"u8);
            values.WriteBoolean(true);
            values.EndDictionary();
        }

        WriteReferenceArrayEntry(values, "AF"u8, catalog.AssociatedFiles.Span);
        WriteReferenceEntry(values, "AcroForm"u8, catalog.AcroForm);

        if (catalog.AdobeExtensionLevel != 0)
        {
            values.WriteName("Extensions"u8);
            values.BeginDictionary();
            values.WriteName("ADBE"u8);
            values.BeginDictionary();
            values.WriteName("BaseVersion"u8);
            values.WriteName("1.7"u8);
            values.WriteName("ExtensionLevel"u8);
            values.WriteInteger(catalog.AdobeExtensionLevel);
            values.EndDictionary();
            values.EndDictionary();
        }

        WriteReferenceEntry(values, "DSS"u8, catalog.DocumentSecurityStore);

        values.EndDictionary();
        if (packer is null)
        {
            objects.EndObject();
        }
        else
        {
            packer.EndObject();
        }
    }

    private static void WriteReferenceEntry(PdfValueWriter values, ReadOnlySpan<byte> key, int objectNumber)
    {
        if (objectNumber == 0)
        {
            return;
        }

        values.WriteName(key);
        values.WriteReference(objectNumber);
    }

    private static void WriteReferenceArrayEntry(PdfValueWriter values, ReadOnlySpan<byte> key, ReadOnlySpan<int> objectNumbers)
    {
        if (objectNumbers.IsEmpty)
        {
            return;
        }

        values.WriteName(key);
        values.BeginArray();
        foreach (int objectNumber in objectNumbers)
        {
            values.WriteReference(objectNumber);
        }

        values.EndArray();
    }

    private static void Validate(PdfCatalogEntries catalog)
    {
        if (!Enum.IsDefined(catalog.PageMode))
        {
            throw new ArgumentOutOfRangeException(nameof(catalog), catalog.PageMode, "The page mode is not defined.");
        }

        if (catalog.Outlines < 0 || catalog.OpenAction < 0 || catalog.PageLabels < 0 || catalog.NamedDestinations < 0 || catalog.EmbeddedFiles < 0 || catalog.Metadata < 0
            || catalog.StructTreeRoot < 0 || catalog.AcroForm < 0 || catalog.DocumentSecurityStore < 0 || catalog.AdobeExtensionLevel < 0
            || HasNumberBelowOne(catalog.OutputIntents.Span) || HasNumberBelowOne(catalog.AssociatedFiles.Span))
        {
            throw new ArgumentOutOfRangeException(nameof(catalog), "An object number or the extension level of the catalog is negative.");
        }
    }

    private static bool HasNumberBelowOne(ReadOnlySpan<int> numbers)
    {
        foreach (int number in numbers)
        {
            if (number < 1)
            {
                return true;
            }
        }

        return false;
    }
}
