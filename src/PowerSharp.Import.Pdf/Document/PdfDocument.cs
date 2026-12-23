// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>An open PDF document with the parts of its structure that an import uses, each read when it is first asked for (ISO 32000-2 section 7.7).</summary>
internal sealed class PdfDocument : IDisposable
{
    private PageTree? _pages;
    private OptionalContent? _optionalContent;
    private Destinations? _destinations;
    private StructureTree? _structure;

    /// <summary>Initializes a document.</summary>
    /// <param name="open">The opened file; the document disposes it.</param>
    /// <param name="external">The reader of external streams, or <see langword="null"/> when there is no resolver.</param>
    public PdfDocument(DocumentOpenResult open, ExternalStreams? external = null)
    {
        ArgumentNullException.ThrowIfNull(open);
        Open = open;
        Streams = new PdfStreamDecoder(open.Store, external);
    }

    /// <summary>Gets the opened file.</summary>
    public DocumentOpenResult Open { get; }

    /// <summary>Gets the objects.</summary>
    public PdfObjectStore Store => Open.Store;

    /// <summary>Gets the decoder of the streams.</summary>
    public PdfStreamDecoder Streams { get; }

    /// <summary>Gets the pages.</summary>
    public PageTree Pages => _pages ??= PageTree.Read(Store, Open.Catalog);

    /// <summary>Gets the optional content.</summary>
    public OptionalContent OptionalContent => _optionalContent ??= OptionalContent.Read(Store, Open.Catalog);

    /// <summary>Gets the destinations.</summary>
    public Destinations Destinations => _destinations ??= new Destinations(Store, Open.Catalog, Pages);

    /// <summary>Gets the language of the document (<c>/Lang</c>), or <see langword="null"/>.</summary>
    public string? Language =>
        Store.Resolve(Open.Catalog.Get("Lang"u8)).AsString() is { } text && PdfTextString.Decode(text).Text.Trim() is { Length: > 0 } language ? language : null;

    /// <summary>Gets a value that tells whether the document says that it is tagged (<c>/MarkInfo</c>) and has a structure tree.</summary>
    public bool IsTagged =>
        Store.Resolve(Open.Catalog.Get("MarkInfo"u8)).AsDictionary() is { } mark && Store.Resolve(mark.Get("Marked"u8)).AsBoolean() == true
        && Store.Resolve(Open.Catalog.Get("StructTreeRoot"u8)).AsDictionary() is not null;

    /// <summary>Gets the logical structure of a tagged document, or <see langword="null"/>.</summary>
    public StructureTree? Structure => _structure ??= IsTagged ? StructureTree.Read(Store, Open.Catalog) : null;

    /// <summary>Reads the version: that of the catalog when it is later than that of the header (FR-IMP-032).</summary>
    /// <returns>The version, for example <c>1.7</c>; empty when the file states none.</returns>
    public string ReadVersion()
    {
        PdfVersion? version = PdfHeader.ResolveVersion(Open.Header?.Version, Store.Resolve(Open.Catalog.Get("Version"u8)), Store.Guard.Aggregator);
        return version is { } value ? string.Create(CultureInfo.InvariantCulture, $"{value.Major}.{value.Minor}") : string.Empty;
    }

    /// <summary>Clears the file key of an encrypted document.</summary>
    public void Dispose()
    {
        Open.Dispose();
    }
}
