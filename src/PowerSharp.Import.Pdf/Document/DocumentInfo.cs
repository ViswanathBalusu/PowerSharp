// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>Reads the information about a document from <c>/Info</c> and from its XMP metadata, which wins for each property that it has (spec 31 FR-IMP-107).</summary>
internal static class DocumentInfo
{
    /// <summary>Reads the information.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The information; empty when the document has none.</returns>
    public static PdfDocumentInfo Read(PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        PdfDocumentInfo info = ReadDictionary(document);
        PdfObjectStore store = document.Store;
        if (store.Resolve(document.Open.Catalog.Get("Metadata"u8)) is not PdfStream stream)
        {
            return info;
        }

        ReadOnlyMemory<byte> packet = document.Streams.Decode(stream).Data;
        if (packet.IsEmpty || !XmpReader.TryRead(packet, store.Guard.CancellationToken, out PdfDocumentInfo xmp))
        {
            store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            return info;
        }

        return new PdfDocumentInfo(
            xmp.Title ?? info.Title,
            xmp.Author ?? info.Author,
            xmp.Subject ?? info.Subject,
            xmp.Keywords ?? info.Keywords,
            xmp.Creator ?? info.Creator,
            xmp.Producer ?? info.Producer,
            xmp.Created ?? info.Created,
            xmp.Modified ?? info.Modified);
    }

    private static PdfDocumentInfo ReadDictionary(PdfDocument document)
    {
        PdfObjectStore store = document.Store;
        if (store.Resolve(document.Open.Info).AsDictionary() is not { } dictionary)
        {
            return PdfDocumentInfo.Empty;
        }

        return new PdfDocumentInfo(
            Text("Title"u8),
            Text("Author"u8),
            Text("Subject"u8),
            Text("Keywords"u8),
            Text("Creator"u8),
            Text("Producer"u8),
            Date("CreationDate"u8),
            Date("ModDate"u8));

        string? Text(ReadOnlySpan<byte> key)
        {
            return store.Resolve(dictionary.Get(key)).AsString() is { } value && PdfTextString.Decode(value, store.Guard.Aggregator).Text.Trim() is { Length: > 0 } text
                ? text
                : null;
        }

        DateTimeOffset? Date(ReadOnlySpan<byte> key)
        {
            return store.Resolve(dictionary.Get(key)).AsString() is { } value ? PdfDate.Parse(value, store.Guard.Aggregator)?.Value : null;
        }
    }
}
