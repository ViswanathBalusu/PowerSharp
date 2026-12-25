// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Signing;

/// <summary>
/// Appends the document time-stamp of level B-LTA (spec 27 FR-PDF-466; ISO 32000-2 section 12.8.5): a <c>/DocTimeStamp</c> dictionary with placeholders like those of
/// the signature, as the value of the field that waits for it. The time-stamp covers the file with the security store.
/// </summary>
internal static class DocumentTimestampUpdate
{
    /// <summary>Appends the update.</summary>
    /// <param name="file">The signed file.</param>
    /// <param name="previous">The file up to here.</param>
    /// <param name="fields">The writer of the fields of the document.</param>
    /// <param name="revisionId">16 bytes that identify the revision.</param>
    /// <returns>The file with the update, and the places to fill in.</returns>
    public static (PdfRevision Revision, SignaturePlaceholder Places) Append(Stream file, PdfRevision previous, SignatureFieldWriter fields, ReadOnlySpan<byte> revisionId)
    {
        ArgumentNullException.ThrowIfNull(fields);
        using var update = new IncrementalUpdate(file, previous);
        PdfObjectWriter objects = update.Objects;
        int dictionary = objects.AllocateObjectNumber();
        PdfValueWriter values = objects.BeginObject(dictionary);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("DocTimeStamp"u8);
        SignaturePlaceholder places = SignatureFieldWriter.WritePlaceholders(objects, "ETSI.RFC3161"u8, fields.ReservedBytes);
        values.EndDictionary();
        objects.EndObject();
        fields.WriteTimestampField(objects, dictionary);
        return (update.Finish(revisionId), places);
    }
}
